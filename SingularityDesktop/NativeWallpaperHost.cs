using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using Singularity.NativeGpuVideo;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;
using static Vortice.Direct3D11.D3D11;
using static Vortice.MediaFoundation.MediaFactory;

namespace SingularityDesktop;

// Experimental native wallpaper only; compatibility host retains the existing
// effect and procedural paths. No power or desktop-icon mutations here.
internal sealed partial class NativeWallpaperHost : Form, IWallpaperRenderer
{
    readonly string device;
    readonly Rectangle bounds;
    readonly Action<string> report;
    readonly Action<string> failed;
    readonly Action<string> adaptive;
    readonly Action<long> arrival;
    readonly Func<bool> canWriteFallback;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 8 };
    readonly Stopwatch clock = Stopwatch.StartNew();
    ID3D11Device? dev;
    ID3D11DeviceContext? ctx;
    IDXGISwapChain1? chain;
    ID3D11RenderTargetView? target;
    SceneCompositor? scene;
    NativeGravityLayer? gravity;
    IDXGISurface? surface;
    IMFDXGIDeviceManager? manager;
    IMFMediaEngine? player;
    VideoStallGuard? stallGuard;
    internal int StallPauses { get; private set; }
    internal long DecodedFrames { get; private set; }
    MFByteStream? stream;
    SceneSettings state = new();
    string file = "",
        latest = "";
    double rate,
        frameAt,
        lastFrame,
        mediaStart;
    long layerAt,
        fallbackAt;
    SceneSettings? fallbackKey,
        writtenKey;
    long trimAt;
    int generation;
    volatile bool canPlay,
        mediaError;
    bool waitForInputDesktop,
        firstLive,
        mediaInitialized,
        started,
        paused,
        dirty = true,
        disposed,
        parked,
        attached,
        mf,
        hidden,
        poster,
        failedOnce;
    IntPtr parent;

    // Offscreen verification uses the production swap chain without taking over Explorer.
    readonly bool Detached;
    internal bool HasLiveFrame => firstLive;
    internal bool HasDecodedVideo => player != null && started && !poster;
    internal int TimerInterval => timer.Interval;

    public bool Ready => attached && !disposed && !parked && !failedOnce;
    public string RenderStatus => Ready ? "Native Direct3D 11" : "Native initializing";
    public string ActiveAdapter { get; private set; } = "";
    public string GpuDetails { get; private set; } = "";
    readonly GpuQualityProbe probe = new();
    readonly Func<string, bool> canAllocate;
    ID3D11Query? timing, beforeDisc, afterDisc;
    bool pendingTiming, timingUnavailable;
    double gpuSeconds;
    bool softwareAdapter;

    // An automatic software fallback shares CPU time with Explorer, decoding,
    // the input loop and desktop recovery. Leave time for those between frames.
    internal static int FrameTimer(bool idle, bool software) => idle ? 125 : software ? 66 : 8;

    internal static bool SlowFrame(double seconds, int fps) =>
        seconds > GpuQualityProbe.Budget(fps);

    static string Assets => Path.Combine(AppContext.BaseDirectory, "WebWallpaper");

    public NativeWallpaperHost(
        string device,
        Rectangle bounds,
        Action<string> report,
        Action<string> failed,
        Func<bool> canWriteFallback,
        Action<long> arrival,
        Action<string> adaptive,
        bool detached = false
    )
    {
        Detached = detached;
        this.device = device;
        canAllocate = CanAllocate;
        this.bounds = bounds;
        this.report = report;
        this.failed = failed;
        this.arrival = arrival;
        this.adaptive = adaptive;
        this.canWriteFallback = canWriteFallback;
        Text = "Singularity Direct3D wallpaper";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(-10000, -10000, bounds.Width, bounds.Height);
        BackColor = Color.Black;
        timer.Tick += (s, e) =>
        {
            try
            {
                TickFrame();
            }
            catch (Exception ex)
            {
                if (!attached && !DesktopIntegration.IsInteractiveDesktop())
                {
                    try
                    {
                        ReleaseGraphics();
                        waitForInputDesktop = true;
                        report("Native prewarm deferred until interactive desktop: " + ex.Message);
                    }
                    catch (Exception release)
                    {
                        Fail(release);
                    }
                }
                else
                    Fail(ex);
            }
        };
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x80 | 0x20;
            return p;
        }
    }

    public Task StartAsync()
    {
        if (disposed)
            return Task.CompletedTask;
        timer.Start();
        return Task.CompletedTask;
    }

    static bool ShellReady() =>
        DesktopIntegration.IsInteractiveDesktop() && Native.ListView() != IntPtr.Zero;

    void Initialize()
    {
        var startupClock = Stopwatch.StartNew();
        report("Native startup: device initialization started.");
        using var selectedFactory = Vortice.DXGI.DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        var selection = GraphicsAdapters.Find(state.GpuAdapter);
        IDXGIAdapter1? selected = null;
        if (selection != null)
            selectedFactory.EnumAdapters1((uint)selection.Index, out selected).CheckError();
        using (selected)
        {
            D3D11CreateDevice(
                    selected?.NativePointer ?? IntPtr.Zero,
                    selected != null ? DriverType.Unknown
                        : state.GpuAdapter == "cpu" ? DriverType.Warp
                        : DriverType.Hardware,
                    DeviceCreationFlags.BgraSupport
                        | (
                            state.GpuAdapter == "cpu"
                                ? DeviceCreationFlags.None
                                : DeviceCreationFlags.VideoSupport
                        ),
                    new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 },
                    out ID3D11Device created,
                    out FeatureLevel level,
                    out ID3D11DeviceContext context
                )
                .CheckError();
            dev = created;
            ctx = context;
            GpuDetails = "";
        }
        var d = dev!;
        var c = ctx!;
        dev = d;
        ctx = c;
        using (var mt = d.QueryInterface<ID3D11Multithread>())
            mt.SetMultithreadProtected(true);
        using var dx = d.QueryInterface<IDXGIDevice>();
        using var adapter = dx.GetAdapter();
        using var factory = adapter.GetParent<IDXGIFactory2>();
        var description = adapter.Description;
        ActiveAdapter = description.Description;
        softwareAdapter = description.VendorId == 0x1414 && description.DeviceId == 0x8c;
        Show();
        report("Native startup: device created in " + startupClock.ElapsedMilliseconds + " ms.");
        chain = factory.CreateSwapChainForHwnd(
            d,
            Handle,
            new SwapChainDescription1
            {
                Width = (uint)bounds.Width,
                Height = (uint)bounds.Height,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                BufferUsage = Usage.RenderTargetOutput,
                BufferCount = 2,
                Scaling = Scaling.Stretch,
                SwapEffect = SwapEffect.FlipDiscard,
                AlphaMode = AlphaMode.Ignore,
            }
        );
        using (var buffer = chain.GetBuffer<ID3D11Texture2D>(0))
            target = d.CreateRenderTargetView(buffer);
        scene = new SceneCompositor(
            d,
            c,
            Assets,
            Path.Combine(AppContext.BaseDirectory, "NativeShaders"),
            bounds.Width,
            bounds.Height,
            state,
            arrival,
            msg =>
            {
                try
                {
                    if (!disposed && IsHandleCreated)
                        BeginInvoke((Action)(() => report(msg)));
                }
                catch { }
            }
        );
        scene.ShowPoster();
        poster = true;
        dirty = true;
        scene.Draw(target!, clock.Elapsed.TotalSeconds, null);
        chain!.Present(0, PresentFlags.None).CheckError();
        if (Detached)
            attached = true;
        else if (ShellReady() && !EarlyWallpaper.HasFrame(device))
            AttachPresented("first poster");
        else
            report("Native startup: prepared poster offscreen; awaiting safe desktop handoff.");
        dirty = true;
    }

    void AttachPresented(string kind)
    {
        if (!Detached)
            parent = DesktopWallpaperLayer.Attach(Handle, bounds).Parent;
        attached = true;
        EarlyWallpaper.MarkLive(device);
        WallpaperCompetition.Reassert();
        report(
            "Native Direct3D wallpaper attached: "
                + ActiveAdapter
                + " ("
                + kind
                + ", "
                + clock.ElapsedMilliseconds
                + " ms since host creation)."
        );
    }

    void Fail(Exception ex)
    {
        if (failedOnce || disposed)
            return;
        failedOnce = true;
        timer.Stop();
        report("Native renderer compatibility fallback: " + ex.Message);
        failed(ex.Message);
    }

    public void Park()
    {
        parked = true;
        timer.Stop();
        stallGuard?.Dispose();
        stallGuard = null;
        if (player != null && started)
            try
            {
                player.Pause();
                paused = true;
            }
            catch { }
        Hide();
    }

    public void Resume()
    {
        if (disposed || failedOnce)
            return;
        parked = false;
        probe.ResetWindow(gravity?.Completed ?? 0);
        scene?.RestoreEnvironment();
        dirty = true;
        if (dev != null)
        {
            Show();
            if (!Detached)
                parent = DesktopWallpaperLayer.Attach(Handle, bounds).Parent;
        }
        timer.Start();
    }

    void ReleaseGraphics()
    {
        StopMedia();
        ctx?.ClearState();
        if (gravity != null)
        {
            gravity.Dispose();
            gravity = null;
            probe.ResetWindow(0);
            ReleaseTiming();
        }
        scene?.Dispose();
        scene = null;
        target?.Dispose();
        target = null;
        chain?.Dispose();
        chain = null;
        ctx?.Flush();
        ctx?.Dispose();
        ctx = null;
        dev?.Dispose();
        dev = null;
        if (mf)
        {
            MFShutdown();
            mf = false;
        }
        mediaInitialized = firstLive = false;
        dirty = true;
        poster = true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            timer.Stop();
            timer.Dispose();
            ReleaseGraphics();
        }
        base.Dispose(disposing);
    }
}
