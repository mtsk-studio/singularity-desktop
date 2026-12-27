using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Singularity.NativeGpuVideo;
using SingularityDesktop;

namespace NativeRegression;

// Explicit local check. Never attach to Explorer, save a profile or sample desktop pixels.
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        int failures = 0;
        void Check(string label, Action run)
        {
            try
            {
                run();
                Console.WriteLine($"PASS {label}");
            }
            catch (Exception e)
            {
                failures++;
                Console.Error.WriteLine($"FAIL {label} {e}");
            }
        }

        if (args.Contains("--audio"))
            Check("WinMM icon effects", TestAudio);
        var adapters = GraphicsAdapters.Enumerate();
        if (adapters.Length == 0)
            throw new InvalidOperationException("No hardware graphics adapter found.");
        foreach (var adapter in adapters)
            Check(adapter.Name, () => TestRenderer(adapter.Key, adapter));
        if (args.Contains("--software"))
            Check("Software renderer", () => TestRenderer("cpu", null));
        return failures == 0 ? 0 : 1;
    }

    static void TestRenderer(string key, GraphicsAdapter? adapter)
    {
        string? error = null;
        using var host = new NativeWallpaperHost(
            "regression",
            new Rectangle(0, 0, 1024, 768),
            Console.WriteLine,
            message => error = message,
            () => false,
            _ => { },
            _ => { },
            detached: true
        );
        void Wait(Func<bool> done, int timeout = 14000)
        {
            var watch = Stopwatch.StartNew();
            while (!done())
            {
                Application.DoEvents();
                if (error != null)
                    throw new InvalidOperationException(error);
                if (watch.ElapsedMilliseconds > timeout)
                    throw new TimeoutException(
                        $"Renderer timed out at frame {host.DecodedFrames}."
                    );
                Thread.Sleep(4);
            }
        }
        void Pump(int ms)
        {
            var clock = Stopwatch.StartNew();
            Wait(() => clock.ElapsedMilliseconds >= ms);
        }
        void Publish(string style, string renderer, int speed, bool pause = false) =>
            host.Publish(
                JsonSerializer.Serialize(
                    new
                    {
                        style,
                        renderer,
                        gpuAdapter = key,
                        edgeSpeed = speed,
                        topSpeed = speed,
                        renderPaused = pause,
                        stars = 0,
                        soundEnabled = false,
                        size = 28,
                    }
                )
            );

        Publish("edge", "video", 100);
        host.StartAsync().GetAwaiter().GetResult();
        Wait(() => host.HasLiveFrame && host.HasDecodedVideo);
        Console.WriteLine("Device " + host.ActiveAdapter);
        if (adapter != null && !adapter.Matches(host.ActiveAdapter))
            throw new InvalidOperationException("Requested GPU was not used.");

        foreach (string style in new[] { "edge", "top" })
        foreach (int speed in new[] { 100, 50, 25 })
        {
            Publish(style, "video", speed);
            long initial = host.DecodedFrames;
            Wait(() => host.DecodedFrames >= initial + 6);
            byte[] first = host.ReadFrame(false);
            long start = host.DecodedFrames;
            Wait(() => host.DecodedFrames >= start + 12);
            AssertMotion(style + " video " + speed, first, host.ReadFrame(false));
            Publish(style, "video", speed, true);
            Pump(240);
            long paused = host.DecodedFrames;
            Pump(320);
            if (host.DecodedFrames != paused)
                throw new InvalidOperationException("Video advanced while paused.");
            Publish(style, "video", speed);
            Wait(() => host.DecodedFrames > paused + 3);
        }
        host.Park();
        long parked = host.DecodedFrames;
        Pump(300);
        if (host.DecodedFrames != parked)
            throw new InvalidOperationException("Parked video continued decoding.");
        host.Resume();
        Wait(() => host.DecodedFrames > parked + 3);
        foreach (string style in new[] { "edge", "top" })
        {
            Publish(style, "static", 100);
            Pump(350);
            var first = host.ReadFrame(false);
            Pump(250);
            if (!first.SequenceEqual(host.ReadFrame(false)))
                throw new InvalidOperationException("Static view changed unexpectedly.");
            if (adapter == null)
                continue;
            Publish(style, "procedural", 100);
            Pump(1600);
            first = host.ReadFrame(false);
            Pump(1200);
            AssertMotion(style + " procedural", first, host.ReadFrame(false));
        }
        Console.WriteLine($"Decoded {host.DecodedFrames} frames, stall pauses {host.StallPauses}");
    }

    static void AssertMotion(string label, byte[] a, byte[] b)
    {
        using var first = new Bitmap(new MemoryStream(a));
        using var last = new Bitmap(new MemoryStream(b));
        int changed = 0;
        for (int y = 0; y < first.Height; y += 4)
        for (int x = 0; x < first.Width; x += 4)
            if (first.GetPixel(x, y) != last.GetPixel(x, y))
                changed++;
        Console.WriteLine($"{label} changed {changed} samples");
        if (changed < 20)
            throw new InvalidOperationException("Insufficient moving pixels.");
    }

    static void TestAudio()
    {
        string assets = Path.Combine(AppContext.BaseDirectory, "WebWallpaper");
        var errors = new ConcurrentQueue<string>();
        using var audio = new NativeIconAudio(assets, errors.Enqueue);
        audio.Configure(true, 8);
        foreach (
            string name in new[]
            {
                "icon-edge-in",
                "icon-edge-out",
                "icon-top-in",
                "icon-top-out",
                "icon-direct-in",
            }
        )
        {
            var samples = NativeIconAudio.ReadWave(Path.Combine(assets, "audio", name + ".wav"));
            if (!samples.Any(sample => sample != 0))
                throw new InvalidDataException(name);
            long before = audio.CompletedBuffers;
            audio.Play(name, name, 0, 0);
            if (
                !SpinWait.SpinUntil(
                    () => audio.CompletedBuffers >= before + 20 || !errors.IsEmpty,
                    4000
                )
            )
                throw new TimeoutException(name);
            if (errors.TryDequeue(out string? error))
                throw new InvalidOperationException(error);
            audio.Stop(name);
            Console.WriteLine($"{name} completed {audio.CompletedBuffers - before} audio buffers");
        }
        audio.Configure(false, 0);
        Thread.Sleep(120);
        long muted = audio.CompletedBuffers;
        audio.Play("mute", "icon-edge-in", 0, 0);
        Thread.Sleep(300);
        if (audio.CompletedBuffers != muted || !errors.IsEmpty)
            throw new InvalidOperationException("Mute check failed.");
    }
}
