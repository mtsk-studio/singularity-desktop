using Singularity.NativeGpuVideo;

namespace SingularityDesktop;

// Keep only one renderer resident after a successful native or compatibility handoff.
internal sealed class AdaptiveWallpaperHost : IWallpaperRenderer
{
    readonly Func<StandaloneHost> browserFactory;
    readonly Func<NativeWallpaperHost> nativeFactory;
    readonly Action<string> report;
    readonly Action<string, bool> recover;
    string? failureReason,
        adaptiveReason;
    bool reconciling;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };
    IWallpaperRenderer? current,
        pending,
        devourOwner;
    string latest = "{}";
    SceneSettings state = new();
    bool started,
        disposed,
        parked,
        nativeFailed;
    long pendingSince;

    internal AdaptiveWallpaperHost(
        Action<string> logger,
        Action<long> arrival,
        string device,
        Rectangle bounds,
        Action<string, bool> recover,
        string adapter,
        Func<bool>? allowFallback
    )
    {
        report = logger;
        this.recover = recover;
        browserFactory = () =>
            new StandaloneHost(logger, arrival, device, bounds, recover, adapter, allowFallback);
        nativeFactory = () =>
            new NativeWallpaperHost(
                device,
                bounds,
                logger,
                why => failureReason = why,
                allowFallback ?? (() => true),
                arrival,
                why => adaptiveReason = why
            );
        timer.Tick += (s, e) =>
        {
            try
            {
                Reconcile();
            }
            catch (Exception ex)
            {
                report("Renderer handoff: " + ex.Message);
                nativeFailed = true;
            }
        };
    }

    bool WantBrowser => nativeFailed;
    public bool Ready => current?.Ready == true;
    public string RenderStatus => current?.RenderStatus ?? "Native renderer initializing";
    public string ActiveAdapter => current?.ActiveAdapter ?? "";
    public string GpuDetails => current?.GpuDetails ?? "";

    public Task StartAsync()
    {
        if (disposed || started)
            return Task.CompletedTask;
        started = true;
        timer.Start();
        Reconcile();
        return Task.CompletedTask;
    }

    void Reconcile()
    {
        if (disposed || !started || parked || devourOwner != null || reconciling)
            return;
        reconciling = true;
        try
        {
            HandleRecovery();
            bool browser = WantBrowser;
            if (pending != null)
            {
                if ((pending is StandaloneHost) != browser)
                {
                    pending.Dispose();
                    pending = null;
                }
                else if (pending.Ready)
                {
                    var previous = current;
                    current = pending;
                    pending = null;
                    previous?.Dispose();
                    SendState(current);
                    report(
                        current is NativeWallpaperHost
                            ? "Native wallpaper active."
                            : "Compatibility wallpaper active."
                    );
                    return;
                }
                else if (
                    pending is NativeWallpaperHost
                    && !nativeFailed
                    && (
                        !DesktopIntegration.IsInteractiveDesktop()
                        || Native.ListView() == IntPtr.Zero
                    )
                )
                {
                    pendingSince = Environment.TickCount64;
                    return;
                }
                else if (
                    pending is NativeWallpaperHost
                    && (nativeFailed || Environment.TickCount64 - pendingSince > 18000)
                )
                {
                    pending.Dispose();
                    pending = null;
                    if (!nativeFailed)
                        failureReason = "Native renderer startup timed out.";
                    return;
                }
                else
                    return;
            }
            if (current != null && (current is StandaloneHost) == browser)
                return;
            pending = browser ? browserFactory() : nativeFactory();
            pendingSince = Environment.TickCount64;
            SendState(pending);
            _ = pending.StartAsync();
        }
        finally
        {
            reconciling = false;
        }
    }

    void HandleRecovery()
    {
        var fail = failureReason;
        var adaptive = adaptiveReason;
        failureReason = adaptiveReason = null;
        if (fail != null)
        {
            if (pending is NativeWallpaperHost)
            {
                pending.Dispose();
                pending = null;
            }
            if (current is NativeWallpaperHost)
            {
                current.Dispose();
                current = null;
            }
            if (state.Renderer is "procedural" or "auto")
            {
                recover("Native GPU failure: " + fail, true);
                return;
            }
            nativeFailed = true;
            report("Native video unavailable; using compatibility renderer: " + fail);
            return;
        }
        if (adaptive != null && state.Renderer is "auto" or "procedural")
            recover(adaptive, true);
    }

    // Native rendering can reuse the immutable packet already parsed for recovery.
    // WebView2 still receives the original packet with its event timing and revision.
    void SendState(IWallpaperRenderer? destination)
    {
        if (destination is NativeWallpaperHost native)
            native.PublishScene(latest, state);
        else
            destination?.Publish(latest);
    }

    public void Publish(string json)
    {
        if (disposed)
            return;
        latest = json;
        var next = SceneSettings.Parse(json);
        if (state.GpuQuality != next.GpuQuality || state.Renderer != next.Renderer
            || state.GpuAdapter != next.GpuAdapter)
            adaptiveReason = null;
        state = next;
        SendState(current);
        SendState(pending);
        if (started)
            Reconcile();
    }

    IWallpaperRenderer Owner() =>
        devourOwner ?? current ?? throw new InvalidOperationException("Wallpaper not ready.");

    public Task<string?> TakeDevourDisc()
    {
        devourOwner = Owner();
        return devourOwner.TakeDevourDisc();
    }

    public Task<string?> TakeDevourMatter() => Owner().TakeDevourMatter();

    public Task<string?> TakeDevourRocks() => Owner().TakeDevourRocks();

    public async Task ReturnDevourRocks(string? s)
    {
        try
        {
            await Owner().ReturnDevourRocks(s);
        }
        finally
        {
            devourOwner = null;
        }
    }

    public Task UnpinDevourRocks() => Owner().UnpinDevourRocks();

    public Task SetDevourHoleHidden(bool hidden) => Owner().SetDevourHoleHidden(hidden);

    public void Park()
    {
        parked = true;
        pending?.Park();
        current?.Park();
    }

    public void Resume()
    {
        parked = false;
        current?.Resume();
        pending?.Resume();
        Reconcile();
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        timer.Dispose();
        pending?.Dispose();
        current?.Dispose();
        pending = current = devourOwner = null;
    }
}
