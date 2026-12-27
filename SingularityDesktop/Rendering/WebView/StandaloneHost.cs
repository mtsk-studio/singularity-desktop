using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SingularityDesktop;

internal sealed class StandaloneHost : Form, IWallpaperRenderer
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

    public async Task StartAsync()
    {
        if (initializing || disposed || coreConfigured)
            return;
        initializing = true;
        watchdog.Start();
        try
        {
            if (!File.Exists(Path.Combine(AssetRoot, "index-v18-devour.html")))
                throw new FileNotFoundException("Bundled wallpaper assets are missing.");
            TryShowStartupPreview();
            Show(); // Offscreen until the selected media is ready and Explorer exists.
            var env = await RendererEnvironment.Create(adapterKey);
            if (disposed)
                return;
            await web.EnsureCoreWebView2Async(env);
            if (disposed)
                return;
            var core = web.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            WebViewSecurity.Apply(core, env);
            core.SetVirtualHostNameToFolderMapping(
                "singularity.local",
                AssetRoot,
                CoreWebView2HostResourceAccessKind.DenyCors
            );
            core.NavigationStarting += (s, e) =>
            {
                if (
                    !e.Uri.StartsWith(
                        "https://singularity.local/",
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    e.Cancel = true;
            };
            core.WebMessageReceived += (s, e) =>
            {
                if (
                    !e.Source.StartsWith(
                        "https://singularity.local/",
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    return;
                try
                {
                    var msg = e.TryGetWebMessageAsString();
                    if (msg.StartsWith("motion-ready:"))
                    {
                        report(device + " Smooth media " + msg[13..]);
                        return;
                    }
                    if (msg.StartsWith("render-health:"))
                    {
                        OnGraphicsHealth(msg[14..]);
                        return;
                    }
                    if (msg.StartsWith("render-failed:"))
                    {
                        if (expectingGpu && !intentionalPause && !devourHidden)
                            RecoverGraphics(msg[14..], false);
                        return;
                    }
                    if (msg == "render-degraded:1080p")
                    {
                        if (expectingGpu && !intentionalPause && !devourHidden)
                            RecoverGraphics("Sustained GPU overload; selected 1080p", true);
                        return;
                    }
                    if (msg.StartsWith("render-status:"))
                    {
                        RenderStatus = msg[14..];
                        report(device + " " + RenderStatus);
                        appliedFallback = "";
                        return;
                    }
                    if (msg.StartsWith("arrival:") && long.TryParse(msg.AsSpan(8), out long id))
                    {
                        arrival(id);
                        return;
                    }
                    if (msg == "ready")
                    {
                        ready = true;
                        rendererRecoveryAt = Environment.TickCount64 + 15000;
                        presentable = false;
                        healthAt = progressAt = Environment.TickCount64;
                        completed = 0;
                        gpuReportedActive = false;
                        Publish(latest);
                        return;
                    }
                    if (msg == "startup-presentable")
                    {
                        presentable = true;
                        rendererRecoveryAt = 0;
                        TryAttachReady();
                        return;
                    }
                }
                catch (Exception ex)
                {
                    report("Renderer message: " + ex.Message);
                }
            };
            core.NavigationCompleted += (s, e) =>
            {
                if (!e.IsSuccess)
                {
                    ready = false;
                    presentable = false;
                    rendererRecoveryAt = Environment.TickCount64 + 3000;
                    Hide();
                    report("Standalone navigation failed: " + e.WebErrorStatus);
                }
            };
            core.ProcessFailed += (s, e) =>
            {
                var kind = e.ProcessFailedKind;
                if (
                    kind
                    is not (
                        CoreWebView2ProcessFailedKind.BrowserProcessExited
                        or CoreWebView2ProcessFailedKind.RenderProcessExited
                        or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive
                    )
                )
                    return;
                try
                {
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (disposed || web.CoreWebView2 != core)
                                    return;
                                ready = false;
                                presentable = false;
                                attached = false;
                                watchdog.Interval = 100;
                                Hide();
                                rendererRecoveryAt = Environment.TickCount64 + 8000;
                                healthAt = progressAt = Environment.TickCount64;
                                gpuReportedActive = false;
                                report("Standalone renderer interrupted: " + kind);
                                if (kind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                                    RecreateRenderer();
                                else
                                    try
                                    {
                                        core.Reload();
                                    }
                                    catch
                                    {
                                        RecreateRenderer();
                                    }
                            }
                        )
                    );
                }
                catch { }
            };
            coreConfigured = true;
            rendererRecoveryAt = Environment.TickCount64 + 15000;
            core.Navigate("https://singularity.local/index-v18-devour.html");
        }
        catch (Exception ex)
        {
            ready = false;
            presentable = false;
            retryAt = Environment.TickCount64 + 1500;
            report("Standalone startup failed: " + ex.Message);
            Hide();
        }
        finally
        {
            initializing = false;
        }
    }

    void RecreateRenderer()
    {
        if (disposed || initializing)
            return;
        ready = false;
        presentable = false;
        attached = false;
        coreConfigured = false;
        memoryLow = null;
        rendererRecoveryAt = 0;
        watchdog.Interval = 100;
        fallbackTimer.Stop();
        Hide();
        var previous = web;
        Controls.Remove(previous);
        previous.Dispose();
        web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
        Controls.Add(web);
        healthAt = progressAt = Environment.TickCount64;
        gpuReportedActive = false;
        _ = StartAsync();
    }

    async Task ProbeAsync()
    {
        try
        {
            await Task.Delay(1300);
            if (disposed || !Ready)
                return;
            var result = await web.ExecuteScriptAsync(
                "JSON.stringify({edge:V.edge.readyState,top:V.top.readyState,renderer:\"canvas2d\",worker:!!starWorker,width:innerWidth,height:innerHeight,style:s.style})"
            );
            report("Standalone media: " + result);
        }
        catch (Exception ex)
        {
            report("Standalone probe: " + ex.Message);
        }
    }

    public async Task<string?> TakeDevourRocks()
    {
        if (!Ready)
            throw new InvalidOperationException("Wallpaper renderer is not ready.");
        var value = await web.ExecuteScriptAsync("window.takeDevourRocks()");
        return value == "null" ? null : value;
    }

    public async Task UnpinDevourRocks()
    {
        if (!disposed && Ready)
            await web.ExecuteScriptAsync("window.unpinDevourRocks()");
    }

    public async Task ReturnDevourRocks(string? state)
    {
        if (disposed || !Ready)
            return;
        // The argument is JSON, not a script supplied by the user.
        string data = "null";
        if (state != null)
        {
            using var json = JsonDocument.Parse(state);
            data = json.RootElement.GetRawText();
        }
        await web.ExecuteScriptAsync("window.returnDevourRocks(" + data + ")");
    }

    public async Task<string?> TakeDevourDisc()
    {
        if (!Ready)
            return null;
        try
        {
            var result = await web.ExecuteScriptAsync("window.takeDevourDisc()");
            return result == "null" ? null : result;
        }
        catch (Exception ex)
        {
            report("Devour disc snapshot unavailable: " + ex.Message);
            return null;
        }
    }

    public void Park()
    {
        parked = true;
        fallbackTimer.Stop();
        CloseStartupPreview();
        Hide();
    }

    public void Resume()
    {
        parked = false;
        layerFailures = 0;
        nextLayerAttempt = 0;
        healthAt = progressAt = Environment.TickCount64;
        appliedFallback = "";
        desiredFallback = "";
        fallbackRetryAt = 0;
        TryAttachReady();
    }

    public async Task<string?> TakeDevourMatter()
    {
        if (!Ready)
            return null;
        try
        {
            var value = await web.ExecuteScriptAsync("window.takeDevourMatter()");
            return JsonSerializer.Deserialize<string>(value);
        }
        catch (Exception ex)
        {
            report("Offscreen Devour matter unavailable: " + ex.Message);
            return null;
        }
    }

    public async Task SetDevourHoleHidden(bool hidden)
    {
        if (!Ready)
            throw new InvalidOperationException("Wallpaper renderer is not ready.");
        devourHidden = hidden;
        var result = await web.ExecuteScriptAsync(
            "(()=>{document.documentElement.classList.toggle('devour-clean-capture',"
                + (hidden ? "true" : "false")
                + ");if(!document.documentElement.classList.contains('devour-clean-capture'))window.restoreWallpaperEnvironment?.();return true})()"
        );
        if (result != "true")
            throw new InvalidOperationException("Wallpaper layer visibility failed.");
        // Give the compositor a presentation interval before the GDI snapshot.
        await Task.Delay(90);
    }

    string FallbackSpec()
    {
        try
        {
            using var doc = JsonDocument.Parse(latest);
            var q = doc.RootElement;
            if (
                !q.TryGetProperty("style", out var st)
                || (q.GetProperty("active").GetBoolean() || q.GetProperty("hold").GetBoolean())
            )
                return "";
            var b = targetBounds;
            return JsonSerializer.Serialize(
                new
                {
                    holeEnabled = q.TryGetProperty("holeEnabled", out var he)
                        ? he.GetBoolean()
                        : true,
                    style = st.GetString(),
                    size = q.GetProperty("size").GetDouble(),
                    rotation = q.GetProperty("rotation").GetInt32(),
                    stars = q.GetProperty("stars").GetInt32(),
                    realisticSpace = q.GetProperty("realisticSpace").GetBoolean(),
                    spaceDebris = q.GetProperty("spaceDebris").GetBoolean(),
                    debrisDensity = q.GetProperty("debrisDensity").GetInt32(),
                    debrisSize = q.GetProperty("debrisSize").GetInt32(),
                    debrisDrift = q.GetProperty("debrisDrift").GetInt32(),
                    spaceDust = q.GetProperty("spaceDust").GetInt32(),
                    palette = q.GetProperty("palette").GetString(),
                    temperature = q.GetProperty("temperature").GetInt32(),
                    brightness = q.GetProperty("brightness").GetInt32(),
                    glow = q.GetProperty("glow").GetInt32(),
                    discSpan = q.GetProperty("discSpan").GetInt32(),
                    contrast = q.GetProperty("contrast").GetInt32(),
                    saturation = q.GetProperty("saturation").GetInt32(),
                    hueShift = q.GetProperty("hueShift").GetInt32(),
                    starBrightness = q.GetProperty("starBrightness").GetInt32(),
                    renderer = q.GetProperty("renderer").GetString(),
                    discStyle = q.GetProperty("discStyle").GetString(),
                    quality = q.GetProperty("gpuQuality").GetString(),
                    battery = q.GetProperty("batteryRestricted").GetBoolean(),
                    width = b.Width,
                    height = b.Height,
                }
            );
        }
        catch
        {
            return "";
        }
    }

    async Task RefreshFallbackAsync()
    {
        if (
            disposed
            || parked
            || !Ready
            || fallbackBusy
            || devourHidden
            || intentionalPause
            || !canWriteFallback()
        )
            return;
        if (!DesktopIntegration.IsInteractiveDesktop())
        {
            if (!fallbackDeferred)
            {
                fallbackDeferred = true;
                report("Static fallback deferred until the interactive desktop is available.");
            }
            return;
        }
        if (fallbackDeferred)
        {
            fallbackDeferred = false;
            fallbackRetryAt = 0;
            fallbackFailures = 0;
            fallbackChanged = Environment.TickCount64;
            report("Interactive desktop available; resuming static fallback.");
        }
        if (Environment.TickCount64 < fallbackRetryAt)
            return;
        var spec = FallbackSpec();
        if (spec == "")
            return;
        if (spec != desiredFallback)
        {
            desiredFallback = spec;
            fallbackChanged = Environment.TickCount64;
            return;
        }
        if (spec == appliedFallback)
        {
            if (Environment.TickCount64 - fallbackVerified < 10000)
                return;
            fallbackVerified = Environment.TickCount64;
            try
            {
                if (DesktopIntegration.IsFallbackCurrent(appliedFallbackPath, targetBounds))
                    return;
                appliedFallback = "";
            }
            catch (Exception ex)
            {
                report("Static fallback verification: " + ex.Message);
                return;
            }
        }
        if (Environment.TickCount64 - fallbackChanged < 550)
            return;
        fallbackBusy = true;
        try
        {
            var json = await web.ExecuteScriptAsync("window.createStaticFallback(" + spec + ")");
            if (
                disposed
                || parked
                || intentionalPause
                || devourHidden
                || !canWriteFallback()
                || !DesktopIntegration.IsInteractiveDesktop()
                || spec != FallbackSpec()
            )
                return;
            var image = JsonSerializer.Deserialize<string>(json);
            if (image == null || !image.StartsWith("data:image/png;base64,"))
                return;
            var bytes = Convert.FromBase64String(image[22..]);
            SavePreview(spec, bytes);
            string path = DesktopIntegration.ApplyFallback(bytes, targetBounds);
            appliedFallback = spec;
            appliedFallbackPath = path;
            fallbackVerified = Environment.TickCount64;
            fallbackFailures = 0;
            fallbackRetryAt = 0;
            report("Static fallback synchronized: " + spec + " | " + Path.GetFileName(path));
        }
        catch (Exception ex)
        {
            fallbackFailures = Math.Min(6, fallbackFailures + 1);
            fallbackRetryAt =
                Environment.TickCount64 + Math.Min(120000, 5000L * (1L << fallbackFailures));
            report(
                "Static fallback retry deferred (" + ex.HResult.ToString("X8") + "): " + ex.Message
            );
        }
        finally
        {
            fallbackBusy = false;
        }
    }

    void RecoverGraphics(string why, bool balanced)
    {
        if (disposed)
            return;
        expectingGpu = false;
        healthKey = "";
        healthAt = progressAt = Environment.TickCount64;
        report(device + " graphics recovery: " + why);
        recoverGraphics(why, balanced);
    }

    void OnGraphicsHealth(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var q = doc.RootElement;
            var key =
                q.GetProperty("requested").GetString() + ":" + q.GetProperty("quality").GetString();
            if (key != healthKey)
                return;
            long now = Environment.TickCount64;
            healthAt = now;
            bool paused = q.GetProperty("paused").GetBoolean(),
                active = q.GetProperty("active").GetBoolean();
            long frames = q.GetProperty("completed").GetInt64();
            if (paused || !active || frames != completed || !gpuReportedActive)
                progressAt = now;
            completed = frames;
            gpuReportedActive = active;
            var adapter = q.TryGetProperty("adapter", out var a) ? a.GetString() ?? "" : "";
            ActiveAdapter = expectingGpu && !paused ? adapter : "";
            int pixels = q.TryGetProperty("actual", out var px) ? px.GetInt32() : 0;
            double fps = q.TryGetProperty("fps", out var fr) ? fr.GetDouble() : 0;
            string tier = q.TryGetProperty("tier", out var tq) ? tq.GetString() ?? "" : "";
            GpuDetails =
                paused ? "Paused"
                : pixels > 0
                    ? $"Effective quality: {tier.ToUpperInvariant()} | {pixels} x {pixels} | {fps:0.0} FPS"
                : expectingGpu && !string.IsNullOrEmpty(adapter)
                    ? "Testing sustainable GPU resolution..."
                : "";
            if (
                active
                && !paused
                && expectingGpu
                && q.TryGetProperty("settled", out var settled)
                && settled.GetBoolean()
                && WallpaperProfile.Qualities.Contains(tier)
                && Array.IndexOf(WallpaperProfile.Qualities, tier)
                    < Array.IndexOf(
                        WallpaperProfile.Qualities,
                        q.GetProperty("quality").GetString()
                    )
            )
            {
                recoverGraphics("adaptive-quality:" + tier, true);
                return;
            }
            if (
                !string.IsNullOrEmpty(adapter)
                && expectingGpu
                && adapterKey != "auto"
                && adapterKey != "cpu"
                && (selectedAdapter == null || !selectedAdapter.Matches(adapter))
            )
            {
                RecoverGraphics(
                    "Selected GPU could not be verified; actual adapter: " + adapter,
                    false
                );
            }
        }
        catch { }
    }

    void CheckGraphicsHealth()
    {
        if (!ready || !presentable || parked || intentionalPause || devourHidden || disposed)
            return;
        long now = Environment.TickCount64;
        if (!expectingGpu)
        {
            if (now - healthAt > 15000)
            {
                report("Wallpaper heartbeat timed out; recreating without changing user settings.");
                RecreateRenderer();
            }
            return;
        }
        if (now - healthAt > 9000 || gpuReportedActive && now - progressAt > 6500)
        {
            RecoverGraphics(
                "Renderer stopped responding or GPU made no completed-frame progress",
                false
            );
            if (coreConfigured && !disposed)
                try
                {
                    web.CoreWebView2.Reload();
                }
                catch { }
        }
    }

    public void Publish(string json)
    {
        latest = json;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var q = doc.RootElement;
            string requested = q.GetProperty("renderer").GetString() ?? "video";
            var key = requested + ":" + q.GetProperty("gpuQuality").GetString();
            bool paused =
                q.GetProperty("renderPaused").GetBoolean()
                || q.GetProperty("batteryRestricted").GetBoolean();
            if (healthKey != key || intentionalPause != paused)
            {
                healthKey = key;
                healthAt = progressAt = Environment.TickCount64;
                completed = 0;
                gpuReportedActive = false;
            }
            expectingGpu =
                (requested == "auto" || requested == "procedural")
                && (!q.TryGetProperty("holeEnabled", out var hole) || hole.GetBoolean());
            intentionalPause = paused;
            if (ready && coreConfigured && memoryLow != paused)
            {
                RendererEnvironment.Memory(web.CoreWebView2, paused);
                memoryLow = paused;
            }
            if (!expectingGpu || paused)
            {
                ActiveAdapter = "";
                GpuDetails = "";
            }
        }
        catch { }
        if (!ready || !coreConfigured || disposed)
            return;
        try
        {
            web.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch
        {
            ready = false;
            rendererRecoveryAt = Environment.TickCount64 + 3000;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            ready = false;
            CloseStartupPreview();
            watchdog.Stop();
            watchdog.Dispose();
            fallbackTimer.Stop();
            fallbackTimer.Dispose();
            web.Dispose();
        }
        base.Dispose(disposing);
    }
}
