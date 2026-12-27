using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SingularityDesktop;

internal sealed partial class StandaloneHost : Form, IWallpaperRenderer
{
    WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
    readonly System.Windows.Forms.Timer watchdog = new() { Interval = 100 };
    readonly System.Windows.Forms.Timer fallbackTimer = new() { Interval = 500 };
    string desiredFallback = "",
        appliedFallback = "";
    long fallbackChanged;
    bool fallbackBusy,
        devourHidden,
        coreConfigured;
    long fallbackVerified,
        fallbackRetryAt;
    int fallbackFailures;
    bool fallbackDeferred;
    string appliedFallbackPath = "";
    Rectangle attachedBounds;
    readonly Func<bool> canWriteFallback;
    readonly Action<string> report;
    readonly Action<long> arrival;
    readonly Action<string, bool> recoverGraphics;
    long healthAt,
        progressAt,
        completed;
    bool expectingGpu,
        intentionalPause,
        gpuReportedActive;
    bool? memoryLow;
    string healthKey = "";
    readonly string device;
    readonly string adapterKey;
    readonly GraphicsAdapter? selectedAdapter;
    readonly Rectangle targetBounds;
    string latest = "{}";
    StartupPreview? startupPreview;
    string previewAttempt = "";
    long nextPreviewAttempt;
    bool disposed,
        initializing,
        attached,
        ready,
        presentable,
        parked;
    long retryAt,
        rendererRecoveryAt,
        nextLayerAttempt;
    int layerFailures;
    IntPtr desktopParent;
    public bool Ready => ready && attached && !disposed;
    public string RenderStatus { get; private set; } = "Initializing";
    public string ActiveAdapter { get; private set; } = "";
    public string GpuDetails { get; private set; } = "";
    static string AssetRoot => Path.Combine(AppContext.BaseDirectory, "WebWallpaper");

    public StandaloneHost(
        Action<string> logger,
        Action<long> onArrival,
        string device,
        Rectangle bounds,
        Action<string, bool> recover,
        string adapter = "auto",
        Func<bool>? allowFallback = null
    )
    {
        canWriteFallback = allowFallback ?? (() => true);
        adapterKey = adapter;
        selectedAdapter = GraphicsAdapters.Find(adapter);
        report = logger;
        arrival = onArrival;
        recoverGraphics = recover;
        this.device = device;
        targetBounds = bounds;
        Text = "Singularity Native Wallpaper";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(-10000, -10000, bounds.Width, bounds.Height);
        BackColor = Color.Black;
        Controls.Add(web);
        watchdog.Tick += (s, e) =>
        {
            if (disposed)
                return;
            try
            {
                if (!parked && !presentable)
                    TryShowStartupPreview();
                if (
                    StartupRecoveryDue(
                        coreConfigured,
                        ready,
                        presentable,
                        initializing,
                        Environment.TickCount64,
                        rendererRecoveryAt
                    )
                )
                {
                    report("Renderer did not become presentable; recreating.");
                    RecreateRenderer();
                    return;
                }
                CheckGraphicsHealth();
                if (initializing)
                    return;
                if (!coreConfigured && !initializing && Environment.TickCount64 >= retryAt)
                {
                    RecreateRenderer();
                    return;
                }
                if (presentable && !parked)
                {
                    if (
                        attached
                        && Native.IsWindow(desktopParent)
                        && Native.GetParent(Handle) == desktopParent
                        && attachedBounds == targetBounds
                        && OwnsWallpaperLayer()
                    )
                    {
                        layerFailures = 0;
                        nextLayerAttempt = 0;
                    }
                    else if (Environment.TickCount64 >= nextLayerAttempt)
                    {
                        nextLayerAttempt =
                            Environment.TickCount64 + LayerRetryDelay(layerFailures++);
                        TryAttachReady();
                    }
                }
            }
            catch (Exception ex)
            {
                report("Host attach: " + ex.Message);
            }
        };
        fallbackTimer.Tick += async (s, e) => await RefreshFallbackAsync();
    }

    internal static int LayerRetryDelay(int failures) =>
        Math.Min(15000, 1500 * (1 << Math.Clamp(failures, 0, 4)));

    internal static bool StartupRecoveryDue(
        bool configured,
        bool ready,
        bool presentable,
        bool initializing,
        long now,
        long deadline
    ) =>
        configured && (!ready || !presentable) && !initializing && deadline != 0 && now >= deadline;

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

    bool OwnsWallpaperLayer() => DesktopWallpaperLayer.Owns(Handle, desktopParent, targetBounds);

    void Attach()
    {
        if (disposed)
            return;
        var a = DesktopWallpaperLayer.Attach(Handle, targetBounds);
        desktopParent = a.Parent;
        attachedBounds = targetBounds;
        attached = true;
        report(
            "Standalone attached: " + Native.Class(a.Parent) + "; behind icons; raised=" + a.Raised
        );
    }

    sealed class StartupPreview : Form
    {
        readonly Bitmap frame;

        internal StartupPreview(Bitmap frame, Rectangle bounds)
        {
            this.frame = frame;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(-10000, -10000, bounds.Width, bounds.Height);
            BackColor = Color.Black;
            BackgroundImage = frame;
            BackgroundImageLayout = ImageLayout.Stretch;
            Text = "Singularity cached startup frame";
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

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                BackgroundImage = null;
                frame.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal static string PreviewCacheKey(string device, string spec) =>
        Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(device + "\n" + spec)
            )
        );

    string PreviewCachePrefix =>
        Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(device))
        )[..16];

    string PreviewCachePath(string spec) =>
        Path.Combine(
            DesktopIntegration.Root,
            "startup-preview-" + PreviewCachePrefix + "-" + PreviewCacheKey(device, spec) + ".png"
        );

    void SavePreview(string spec, byte[] bytes)
    {
        if (bytes.Length > 32 * 1024 * 1024 || spec.Length == 0)
            return;
        try
        {
            using var ms = new MemoryStream(bytes);
            using var img = Image.FromStream(ms);
            if (img.Width != targetBounds.Width || img.Height != targetBounds.Height)
                return;
            Directory.CreateDirectory(DesktopIntegration.Root);
            string path = PreviewCachePath(spec);
            if (File.Exists(path))
                return;
            string temp = path + ".tmp";
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, true);
            foreach (
                var file in Directory.GetFiles(
                    DesktopIntegration.Root,
                    "startup-preview-" + PreviewCachePrefix + "-*.png"
                )
            )
                if (file != path)
                    try
                    {
                        File.Delete(file);
                    }
                    catch { }
        }
        catch (Exception ex)
        {
            report("Startup preview cache: " + ex.Message);
        }
    }

    void CloseStartupPreview()
    {
        var previous = startupPreview;
        startupPreview = null;
        previous?.Dispose();
    }

    void TryShowStartupPreview()
    {
        if (
            disposed
            || parked
            || presentable
            || !canWriteFallback()
            || Environment.TickCount64 < nextPreviewAttempt
        )
            return;
        if (Native.ListView() == IntPtr.Zero || !DesktopIntegration.IsInteractiveDesktop())
            return;
        var spec = FallbackSpec();
        if (spec.Length == 0)
            return;
        if (startupPreview != null && previewAttempt == spec)
            return;
        nextPreviewAttempt = Environment.TickCount64 + 500;
        CloseStartupPreview();
        if (previewAttempt == spec)
            return;
        previewAttempt = spec;
        try
        {
            var path = PreviewCachePath(spec);
            if (!File.Exists(path) || new FileInfo(path).Length > 32 * 1024 * 1024)
                return;
            using var image = Image.FromFile(path);
            if (image.Width != targetBounds.Width || image.Height != targetBounds.Height)
                return;
            startupPreview = new StartupPreview(new Bitmap(image), targetBounds);
            startupPreview.Show();
            DesktopWallpaperLayer.Attach(startupPreview.Handle, targetBounds);
            report("Cached wallpaper visible; live renderer warming up.");
        }
        catch (Exception ex)
        {
            CloseStartupPreview();
            report("Startup preview skipped: " + ex.Message);
        }
    }

    void TryAttachReady()
    {
        if (
            disposed
            || parked
            || !ready
            || !presentable
            || Native.ListView() == IntPtr.Zero
            || Environment.TickCount64 < retryAt
        )
            return;
        try
        {
            Attach();
            if (!Visible)
                Show();
            CloseStartupPreview();
            EarlyWallpaper.MarkLive(device);
            watchdog.Interval = 1500;
            fallbackTimer.Start();
            Publish(latest);
            report("Standalone renderer ready (WebView2).");
            _ = ProbeAsync();
        }
        catch (Exception ex)
        {
            attached = false;
            Hide();
            retryAt = Environment.TickCount64 + 500;
            report("Host attach pending: " + ex.Message);
        }
    }
}
