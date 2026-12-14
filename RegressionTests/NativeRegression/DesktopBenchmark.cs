using System.Diagnostics;
using System.Runtime.InteropServices;
using SingularityDesktop;

// Run separately from the regression suite so test fixture allocations do not skew the sample.
internal static class DesktopBenchmark
{
    [StructLayout(LayoutKind.Sequential)]
    struct Counters
    {
        public uint Size,
            Faults;
        public nuint PeakWorking,
            Working,
            PeakPaged,
            Paged,
            PeakNonPaged,
            NonPaged,
            Pagefile,
            PeakPagefile,
            Private,
            PrivateWorking;
        public ulong SharedCommit;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool K32GetProcessMemoryInfo(IntPtr handle, ref Counters counters, uint size);

    internal static void Run(string mode, bool powerTest, bool memoryCycles, bool noLoad, bool slowConsumer, bool fullScene)
    {
        bool detailed = mode != "video" || fullScene;
        var cfg = new Config
        {
            Fps = 60,
            BatterySaver = true,
            Renderer = mode == "video" ? "video" : "procedural",
            Style = mode == "top" ? "top" : "edge",
            Stars = detailed ? 10000 : 260,
            Glow = fullScene ? 160 : 100,
            OrbitStars = detailed,
            RealisticSpace = detailed,
            SpaceDebris = detailed,
            Quality = "1080p",
            BlackHoleRecycleIcon = false,
        };
        using var form = new MainForm(audit: true, initial: cfg);
        var bounds = new Rectangle(0, 0, 1920, 1080);
        var scene = new Scene(cfg, bounds.Size);
        string? failure = null;
        using var host = new NativeWallpaperHost(
            Screen.PrimaryScreen!.DeviceName,
            bounds,
            Console.WriteLine,
            message => failure = message,
            () => false,
            _ => { },
            Console.WriteLine,
            detached: true
        );
        using var proc = Process.GetCurrentProcess();
        try
        {
            host.Publish(scene.StateJson());
            host.StartAsync().GetAwaiter().GetResult();
            var clock = Stopwatch.StartNew();
            void Pump(int ms)
            {
                var until = clock.ElapsedMilliseconds + ms;
                while (clock.ElapsedMilliseconds < until)
                {
                    Application.DoEvents();
                    if (failure != null)
                        throw new InvalidOperationException(failure);
                    Thread.Sleep(2);
                }
            }
            while (!host.HasLiveFrame && clock.Elapsed.TotalSeconds < 25)
                Pump(50);
            if (!host.HasLiveFrame)
                throw new TimeoutException("No video frame");
            if (mode != "video" && !host.GpuDetails.Contains("1080 x 1080"))
                throw new InvalidOperationException(
                    "Expected live GPU renderer, got " + host.GpuDetails
                );
            Console.WriteLine($"{mode} {host.GpuDetails}, stars={cfg.Stars}");
            string[] stages = powerTest
                ? ["playing", "paused", "battery", "resumed"]
                : ["playing", "paused", "resumed"];
            if (memoryCycles)
            {
                if (mode != "video")
                    throw new ArgumentException("Memory cycles require the video renderer.");
                // Compare idle and CPU contention in the same host. Keep the synthetic
                // workers allocation-free and leave at least half the cores available.
                var sequence = new List<string> { "playing" };
                for (int i = 0; i < 8; i++)
                    sequence.AddRange(["battery", "resumed"]);
                stages = sequence.ToArray();
                Console.WriteLine("cycle,stage,workers,elapsed_s,resident_mib,commit_mib,managed_mib,allocated_mib,gen2,handles");
            }
            int cycle = 0;
            using var load = new CpuLoad(
                memoryCycles && !noLoad ? Math.Min(4, Environment.ProcessorCount / 2) : 0
            );
            using var monitor = memoryCycles ? new MemoryMonitor(proc.Handle) : null;
            foreach (var stage in stages)
            {
                if (stage == "battery")
                    cycle++;
                int workers = load.SetActive(cycle is >= 2 and <= 6);
                bool paused = stage == "paused",
                    battery = stage == "battery";
                scene.Budget = PerformancePolicy.Determine(cfg, battery, paused, false, false);
                if (
                    scene.Budget.BatteryRestricted != battery
                    || scene.Budget.Paused != paused
                    || scene.Budget.Fps != (battery ? 15 : 60)
                )
                    throw new Exception("Unexpected power policy");
                host.Publish(scene.StateJson());
                Pump(memoryCycles ? 500 : powerTest ? 2300 : 1000);
                if (battery && !host.GpuDetails.Equals("Static image"))
                    throw new Exception("Renderer remained live on battery");
                if (
                    stage == "resumed"
                    && mode != "video"
                    && !host.GpuDetails.Contains("1080 x 1080")
                )
                    throw new Exception("GPU did not recover on returning to AC");
                if (host.TimerInterval != NativeWallpaperHost.FrameTimer(paused || battery, host.ActiveAdapter.Contains("Basic Render Driver")))
                    throw new Exception("Unexpected renderer cadence");
                var from = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var startCpu = proc.TotalProcessorTime;
                var start = clock.Elapsed.TotalSeconds;
                var samples = new List<double>();
                long beforeStall = -1;
                for (int i = 0; i < (memoryCycles ? 20 : powerTest ? 28 : 10); i++)
                {
                    // Reproduce missed presentation deadlines without changing the
                    // selected video, resolution, playback rate or the power policy.
                    if (slowConsumer && memoryCycles && !battery && cycle is >= 2 and <= 6)
                    {
                        // Include a longer scheduling gap (e.g. resume under contention).
                        if (i == 8 && cycle % 2 == 0)
                        {
                            beforeStall = host.DecodedFrames;
                            Thread.Sleep(2500);
                        }
                        else
                            Thread.Sleep(175);
                        Pump(75);
                    }
                    else
                        Pump(memoryCycles ? 250 : 500);
                    var m = new Counters { Size = (uint)Marshal.SizeOf<Counters>() };
                    if (!K32GetProcessMemoryInfo(proc.Handle, ref m, m.Size))
                        throw new System.ComponentModel.Win32Exception();
                    samples.Add(m.PrivateWorking / 1048576d);
                    if (memoryCycles)
                    {
                        proc.Refresh();
                        Console.WriteLine(FormattableString.Invariant(
                            $"{cycle},{stage},{workers},{clock.Elapsed.TotalSeconds:F2},{samples[^1]:F2},{m.Private / 1048576d:F2},{GC.GetTotalMemory(false) / 1048576d:F2},{GC.GetTotalAllocatedBytes() / 1048576d:F2},{GC.CollectionCount(2)},{proc.HandleCount}"
                        ));
                    }
                }
                if (mode == "video" && !paused && !battery && !host.HasDecodedVideo)
                    throw new Exception("Video did not decode a live frame after a transition.");
                if (beforeStall >= 0 && host.DecodedFrames <= beforeStall)
                    throw new Exception("Playback did not advance after a simulated stall.");
                var cpu =
                    (proc.TotalProcessorTime - startCpu).TotalSeconds
                    / (clock.Elapsed.TotalSeconds - start)
                    * 100;
                Console.WriteLine(
                    $"PASS stage={stage} pid={proc.Id} from={from} to={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()} private_peak_mib={samples.Max():F1} paused={paused} timer_ms={host.TimerInterval} private_resident_avg_mib={samples.Average():F1} cpu_one_core_pct={cpu:F1} frames={host.DecodedFrames} stall_pauses={host.StallPauses}"
                );
            }
            monitor?.Finish();
        }
        finally
        {
            form.Close();
        }
    }

    // Independent of the UI pump, including transitions and simulated hangs.
    sealed class MemoryMonitor : IDisposable
    {
        readonly ManualResetEvent done = new(false);
        readonly Thread thread;
        nuint peak, commit, working;
        int count, error;

        public MemoryMonitor(IntPtr process)
        {
            thread = new Thread(() =>
            {
                var m = new Counters { Size = (uint)Marshal.SizeOf<Counters>() };
                do
                {
                    if (!K32GetProcessMemoryInfo(process, ref m, m.Size))
                    {
                        error = Marshal.GetLastWin32Error();
                        return;
                    }
                    peak = nuint.Max(peak, m.PrivateWorking);
                    commit = nuint.Max(commit, m.Private);
                    working = nuint.Max(working, m.Working);
                    count++;
                } while (!done.WaitOne(50));
            }) { IsBackground = true };
            thread.Start();
        }

        public void Finish()
        {
            done.Set();
            thread.Join();
            if (error != 0 || count == 0)
                throw new System.ComponentModel.Win32Exception(error);
            Console.WriteLine(FormattableString.Invariant(
                $"MONITOR samples={count} resident_peak_mib={peak / 1048576d:F2} commit_peak_mib={commit / 1048576d:F2} total_working_peak_mib={working / 1048576d:F2}"
            ));
        }

        public void Dispose()
        {
            done.Set();
            thread.Join();
            done.Dispose();
        }
    }

    sealed class CpuLoad : IDisposable
    {
        readonly Thread[] threads;
        volatile bool done;
        volatile bool active;

        public int SetActive(bool enabled)
        {
            active = enabled;
            return enabled ? threads.Length : 0;
        }

        public CpuLoad(int count)
        {
            threads = new Thread[count];
            for (int i = 0; i < count; i++)
            {
                threads[i] = new Thread(() =>
                {
                    while (!done)
                        if (active)
                            Thread.SpinWait(4096);
                        else
                            Thread.Sleep(50);
                }) { IsBackground = true };
                threads[i].Start();
            }
        }

        public void Dispose()
        {
            done = true;
            foreach (var thread in threads)
                thread.Join();
        }
    }
}
