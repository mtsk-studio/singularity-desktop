using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SingularityDesktop;

internal sealed partial class StandaloneHost
{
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
}
