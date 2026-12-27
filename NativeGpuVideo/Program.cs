using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;
using static Vortice.Direct3D11.D3D11;
using static Vortice.DXGI.DXGI;
using static Vortice.MediaFoundation.MediaFactory;

namespace Singularity.NativeGpuVideo;

// Isolated native media bring-up. No wallpaper takeover or power operations.
internal sealed class VideoWindow : Form
{
    readonly string path;
    readonly bool benchmark;
    readonly string? sceneShaders;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 8 };
    readonly Stopwatch clock = new();
    readonly Process process = Process.GetCurrentProcess();
    ID3D11Device? device;
    ID3D11DeviceContext? context;
    IDXGISwapChain1? chain;
    IDXGISurface? surface;
    SceneCompositor? scene;
    ID3D11RenderTargetView? sceneTarget;
    IMFDXGIDeviceManager? manager;
    IMFMediaEngine? player;
    MFByteStream? stream;
    bool started,
        mf,
        paused,
        first,
        testedPause,
        testedResume,
        disposing;
    volatile bool canPlay,
        mediaError;
    int count,
        prePauseCount,
        lastFrames;
    string? firstImageHash;
    bool verifiedMotion;
    double lastSample,
        pauseAt,
        lastCpu;
    readonly List<double> ram = new(),
        privateRam = new();

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryCounters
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
    static extern bool K32GetProcessMemoryInfo(
        IntPtr process,
        ref MemoryCounters counters,
        uint size
    );

    double PrivateResident()
    {
        uint size = (uint)Marshal.SizeOf<MemoryCounters>();
        var c = new MemoryCounters { Size = size };
        return K32GetProcessMemoryInfo(process.Handle, ref c, size)
            ? c.PrivateWorking / 1048576d
            : double.NaN;
    }

    public int ExitStatus { get; private set; } = 1;

    public VideoWindow(string file, bool test, string? shaders = null)
    {
        path = file;
        benchmark = test;
        sceneShaders = shaders;
        Text = "Singularity native Direct3D 11 media prototype";
        FormBorderStyle = shaders == null ? FormBorderStyle.FixedSingle : FormBorderStyle.None;
        ClientSize = shaders == null ? new Size(960, 960) : new Size(1920, 1080);
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.Black;
        KeyPreview = true;
        Shown += (s, e) =>
        {
            try
            {
                Initialize();
            }
            catch (Exception ex)
            {
                Fail(ex);
            }
        };
        timer.Tick += (s, e) =>
        {
            try
            {
                TickFrame();
            }
            catch (Exception ex)
            {
                Fail(ex);
            }
        };
        KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Space)
                SetPaused(!paused);
            else if (e.KeyCode == Keys.Escape)
                Close();
        };
    }

    void Initialize()
    {
        MFStartup().CheckError();
        mf = true;
        D3D11CreateDevice(
                IntPtr.Zero,
                Environment.GetEnvironmentVariable("SINGULARITY_WARP_TEST") == "1"
                    ? DriverType.Warp
                    : DriverType.Hardware,
                DeviceCreationFlags.BgraSupport
                    | (
                        Environment.GetEnvironmentVariable("SINGULARITY_WARP_TEST") == "1"
                            ? DeviceCreationFlags.None
                            : DeviceCreationFlags.VideoSupport
                    ),
                new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 },
                out ID3D11Device created,
                out FeatureLevel level,
                out ID3D11DeviceContext ctx
            )
            .CheckError();
        device = created;
        context = ctx;
        using (var mt = device.QueryInterface<ID3D11Multithread>())
            mt.SetMultithreadProtected(true);
        using var dxgiDevice = device.QueryInterface<IDXGIDevice>();
        using var adapter = dxgiDevice.GetAdapter();
        using var factory = adapter.GetParent<IDXGIFactory2>();
        var desc = new SwapChainDescription1
        {
            Width = (uint)ClientSize.Width,
            Height = (uint)ClientSize.Height,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            BufferUsage = Usage.RenderTargetOutput,
            BufferCount = 2,
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipDiscard,
            AlphaMode = AlphaMode.Ignore,
        };
        chain = factory.CreateSwapChainForHwnd(device, Handle, desc);
        using (var buffer = chain.GetBuffer<ID3D11Texture2D>(0))
        {
            if (sceneShaders == null)
                surface = buffer.QueryInterface<IDXGISurface>();
            else
            {
                sceneTarget = device.CreateRenderTargetView(buffer);
                scene = new SceneCompositor(
                    device,
                    context,
                    Path.GetDirectoryName(path)!,
                    sceneShaders,
                    ClientSize.Width,
                    ClientSize.Height,
                    Path.GetFileName(path).StartsWith("top", StringComparison.OrdinalIgnoreCase)
                );
                surface = scene.MediaSurface();
            }
        }
        manager = MFCreateDXGIDeviceManager();
        manager.ResetDevice(device).CheckError();
        using var engineFactory = new IMFMediaEngineClassFactory();
        using var attributes = MFCreateAttributes(2);
        attributes.VideoOutputFormat = Format.B8G8R8A8_UNorm;
        attributes.DxgiManager = manager;
        player = engineFactory.CreateInstance(
            MediaEngineCreateFlags.RealTimeMode,
            attributes,
            OnMediaEvent
        );
        player.Muted = true;
        player.Loop = true;
        using var ex = player.QueryInterface<IMFMediaEngineEx>();
        stream = new MFByteStream(path);
        ex.SetSourceFromByteStream(stream, path);
        clock.Start();
        timer.Start();
        Console.WriteLine(
            $"GPU: {adapter.Description.Description}; feature level {level}; swap chain {ClientSize.Width}x{ClientSize.Height}"
        );
    }

    void OnMediaEvent(MediaEngineEvent e, nuint p1, int p2)
    {
        if (e == MediaEngineEvent.CanPlay)
            canPlay = true;
        else if (e == MediaEngineEvent.Error || e == MediaEngineEvent.Abort)
        {
            mediaError = true;
            Console.WriteLine($"Media event {e}: {p1} {p2}");
        }
    }

    void SetPaused(bool value)
    {
        if (player == null || !started || paused == value)
            return;
        if (value)
            player.Pause().CheckError();
        else
            player.Play().CheckError();
        paused = value;
        Console.WriteLine(value ? "Paused" : "Resumed");
    }

    void TickFrame()
    {
        if (mediaError)
            throw new InvalidOperationException("Media Foundation playback failed.");
        double now = clock.Elapsed.TotalSeconds;
        if (!started && canPlay)
        {
            player!.Play().CheckError();
            started = true;
            Console.WriteLine($"Input {player.NativeVideoSize}");
        }
        if (!first && now > 15)
            throw new TimeoutException("No decoded frame within 15 seconds.");
        if (
            started
            && !paused
            && player!.OnVideoStreamTick(out long timestamp)
            && timestamp != long.MinValue
        )
        {
            player.TransferVideoFrame(
                surface!,
                null,
                new RawRect(
                    0,
                    0,
                    scene == null ? ClientSize.Width : 1440,
                    scene == null ? ClientSize.Height : 1440
                ),
                null
            );
            scene?.VideoFrameChanged();
            scene?.Draw(sceneTarget!, now);
            if (benchmark && (count == 30 || count == 120))
                VerifyFrame();
            chain!.Present(1, PresentFlags.None).CheckError();
            count++;
            if (!first)
            {
                first = true;
                Console.WriteLine($"First presented frame: {now:F3}s, PTS={timestamp}");
                lastSample = now;
                lastFrames = count;
                process.Refresh();
                lastCpu = process.TotalProcessorTime.TotalSeconds;
            }
        }
        if (!first)
            return;
        if (now - lastSample >= 1)
        {
            process.Refresh();
            double elapsed = now - lastSample,
                cpu = process.TotalProcessorTime.TotalSeconds;
            double rss = process.WorkingSet64 / 1048576d;
            ram.Add(rss);
            double resident = PrivateResident();
            if (double.IsFinite(resident))
                privateRam.Add(resident);
            Console.WriteLine(
                $"SAMPLE seconds={now:F2} frames={count} present_fps={(count - lastFrames) / elapsed:F1} working_mib={rss:F1} private_resident_mib={resident:F1} private_commit_mib={process.PrivateMemorySize64 / 1048576d:F1} cpu_pct={(cpu - lastCpu) / elapsed / Environment.ProcessorCount * 100:F2} paused={paused}"
            );
            lastSample = now;
            lastFrames = count;
            lastCpu = cpu;
        }
        if (!benchmark)
            return;
        if (!testedPause && count >= 180)
        {
            testedPause = true;
            prePauseCount = count;
            pauseAt = now;
            SetPaused(true);
        }
        if (testedPause && !testedResume && now - pauseAt >= 2)
        {
            if (count != prePauseCount)
                throw new InvalidOperationException("Presented while paused");
            testedResume = true;
            SetPaused(false);
        }
        if (testedResume && count >= prePauseCount + 180)
        {
            if (!verifiedMotion)
                throw new InvalidOperationException("Video image variation not verified.");
            ExitStatus = 0;
            Console.WriteLine(
                $"PASS: {count} native frames; pause/resume; working set min={ram.Min():F1} max={ram.Max():F1} avg={ram.Average():F1} MiB"
            );
            if (privateRam.Count > 0)
                Console.WriteLine(
                    $"Private resident min={privateRam.Min():F1} max={privateRam.Max():F1} avg={privateRam.Average():F1} MiB"
                );
            Close();
        }
        else if (now > 30)
            throw new TimeoutException("Playback benchmark did not complete.");
    }

    void VerifyFrame()
    {
        using var buffer = chain!.GetBuffer<ID3D11Texture2D>(0);
        int w = ClientSize.Width,
            h = ClientSize.Height;
        using var staging = device!.CreateTexture2D(
            new Texture2DDescription(
                Format.B8G8R8A8_UNorm,
                (uint)w,
                (uint)h,
                1,
                1,
                BindFlags.None,
                ResourceUsage.Staging,
                CpuAccessFlags.Read
            )
        );
        context!.CopyResource(staging, buffer);
        context
            .Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out var mapped)
            .CheckError();
        var row = new byte[w * 4];
        int lit = 0,
            centerLit = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(
                    IntPtr.Add(mapped.DataPointer, (int)(y * mapped.RowPitch)),
                    row,
                    0,
                    row.Length
                );
                hash.AppendData(row);
                for (int x = 0; x < row.Length; x += 4)
                    if (row[x] > 30 || row[x + 1] > 30 || row[x + 2] > 30)
                    {
                        lit++;
                        if (Math.Abs(x / 4 - w / 2) < w * .12 && Math.Abs(y - h / 2) < h * .20)
                            centerLit++;
                    }
            }
        }
        finally
        {
            context.Unmap(staging, 0);
        }
        if (scene != null && centerLit < 2000)
            throw new InvalidOperationException(
                "Expected visible black-hole disc in the composited center."
            );
        if (lit < 100)
            throw new InvalidOperationException("Decoded GPU video texture appears black.");
        string digest = Convert.ToHexString(hash.GetHashAndReset());
        if (firstImageHash == null)
            firstImageHash = digest;
        else
            verifiedMotion = firstImageHash != digest;
        Console.WriteLine(
            $"Verified video texture at frame {count}: lit_pixels={lit}, center_lit_pixels={centerLit}, SHA256={digest}"
        );
    }

    void Fail(Exception ex)
    {
        Console.Error.WriteLine(ex);
        ExitStatus = 1;
        Close();
    }

    protected override void Dispose(bool disposingFlag)
    {
        if (disposingFlag && !disposing)
        {
            disposing = true;
            timer.Stop();
            timer.Dispose();
            try
            {
                player?.Shutdown();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
            }
            player?.Dispose();
            try
            {
                stream?.Close();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
            }
            stream?.Dispose();
            surface?.Dispose();
            context?.ClearState();
            scene?.Dispose();
            sceneTarget?.Dispose();
            chain?.Dispose();
            manager?.Dispose();
            context?.ClearState();
            context?.Flush();
            context?.Dispose();
            device?.Dispose();
            if (mf)
                MFShutdown();
            process.Dispose();
        }
        base.Dispose(disposingFlag);
    }
}

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--preview-frames" && Console.IsOutputRedirected)
            return EnvironmentSmoke.Run(args[1], args[2], null, Console.OpenStandardOutput());
        if (args.Length is 3 or 4 && args[0] == "--environment-test")
            return EnvironmentSmoke.Run(args[1], args[2], args.Length == 4 ? args[3] : null);
        if (args.Length == 3 && args[0] == "--tiled-test")
            return TiledSmoke.Run(Path.GetFullPath(args[1]), int.Parse(args[2]));
        if (args.Length == 2 && args[0] == "--cinematic-test")
            return CinematicSmoke.Run(Path.GetFullPath(args[1]));
        if (args.Length == 2 && args[0] == "--effects-test")
            return EffectSmoke.Run(Path.GetFullPath(args[1]));
        if (args.Length == 2 && args[0] == "--icon-test")
            return IconPathSmoke.Run(args[1]);
        if (args.Length == 2 && args[0] == "--matter-test")
            return MatterSmoke.Run(args[1]);
        if (args.Length == 2 && args[0] == "--rock-test")
            return RockFieldSmoke.Run(args[1]);
        if (args.Length == 2 && args[0] == "--space-asset-test")
            return SpaceAssetSmoke.Run(args[1]);
        if (args.Length == 2 && args[0] == "--star-test")
            return StarSmoke.Run(args[1]);
        if (args.Length == 2 && args[0] == "--gravity-test")
            return GravitySmoke.Run(args[1]);
        if (args.Length < 1 || !File.Exists(args[0]))
        {
            Console.Error.WriteLine("Provide an existing local MP4 path.");
            return 2;
        }
        int si = Array.IndexOf(args, "--scene");
        string? shaders = si >= 0 && si + 1 < args.Length ? Path.GetFullPath(args[si + 1]) : null;
        ApplicationConfiguration.Initialize();
        using var form = new VideoWindow(
            Path.GetFullPath(args[0]),
            args.Contains("--benchmark"),
            shaders
        );
        Application.Run(form);
        return form.ExitStatus;
    }
}
