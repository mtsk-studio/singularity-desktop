using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SingularityDesktop;

internal sealed partial class DevourHost
{
    public async Task InitializeAsync()
    {
        if (initializing || configured || disposed)
            return;
        initializing = true;
        retryRendererAt = Environment.TickCount64 + 15000;
        try
        {
            if (
                !disableNative
                && File.Exists(
                    Path.Combine(AppContext.BaseDirectory, "native-cinematic-trial.enabled")
                )
            )
            {
                native = new NativeDevourSurface(msg =>
                {
                    try
                    {
                        MessageReceived(msg);
                    }
                    catch (Exception ex)
                    {
                        End("Native Devour message failure: " + ex.Message);
                    }
                });
                Controls.Remove(web);
                Controls.Add(native);
                configured = true;
                ready = true;
                phase = "idle";
                Hide();
                report("Native Devour renderer ready.");
                return;
            }
            Show();
            var env = await RendererEnvironment.Create("auto", testMode);
            if (disposed)
                return;
            await web.EnsureCoreWebView2Async(env);
            if (disposed)
                return;
            var core = web.CoreWebView2;
            core.IsMuted = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            WebViewSecurity.Apply(core, env);
            core.SetVirtualHostNameToFolderMapping(
                "singularity.local",
                Path.Combine(AppContext.BaseDirectory, "WebWallpaper"),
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
                    MessageReceived(e.TryGetWebMessageAsString());
                }
                catch (Exception ex)
                {
                    End("Devour message failure: " + ex.Message);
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
                                End("Devour renderer interrupted: " + kind);
                                ready = false;
                                phase = "loading";
                                retryRendererAt = Environment.TickCount64 + 8000;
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
            core.NavigationCompleted += (s, e) =>
            {
                if (!e.IsSuccess)
                {
                    ready = false;
                    End("Devour navigation failed: " + e.WebErrorStatus);
                    phase = "loading";
                    retryRendererAt = Environment.TickCount64 + 3000;
                }
            };
            configured = true;
            core.Navigate("https://singularity.local/devour-cinematic.html");
        }
        catch (Exception ex)
        {
            ready = false;
            phase = "loading";
            retryRendererAt = Environment.TickCount64 + 3000;
            Hide();
            report("Devour startup failed: " + ex.Message);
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
        configured = false;
        phase = "loading";
        retryRendererAt = Environment.TickCount64 + 3000;
        Hide();
        if (native != null)
        {
            Controls.Remove(native);
            native.Dispose();
            native = null;
        }
        var previous = web;
        Controls.Remove(previous);
        previous.Dispose();
        web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
        Controls.Add(web);
        _ = InitializeAsync();
    }

    internal void AuditRecreateRenderer()
    {
        if (!testMode)
            throw new InvalidOperationException();
        End("Isolated browser restart.");
        RecreateRenderer();
    }

    void Send(object q)
    {
        if (native != null)
            native.Receive(JsonSerializer.SerializeToElement(q));
        else
            web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(q));
    }

    void MessageReceived(string msg)
    {
        if (msg == "ready")
        {
            ready = true;
            phase = "idle";
            Hide();
            RendererEnvironment.Memory(web.CoreWebView2, true);
            report("Devour renderer ready.");
            return;
        }
        if (msg.StartsWith("error:"))
        {
            End("Devour: " + msg);
            if (native != null)
            {
                disableNative = true;
                RecreateRenderer();
            }
            return;
        }
        if (msg.StartsWith("prepared:") && phase == "preparing")
        {
            phase = "absorb";
            deadline =
                clock.Elapsed.TotalSeconds
                + (
                    shutdownIntent == ShutdownIntent.None
                        ? 12 / (sessionSpeed / 100.0)
                        : shutdownSeconds
                )
                + 5;
            if (!testMode)
            {
                Bounds = originalScreen;
                TopMost = true;
                Show();
                Activate();
                BringToFront();
                ((Control?)native ?? web).Focus();
                if (!OwnsForeground)
                {
                    SetForegroundWindow(Handle);
                    ((Control?)native ?? web).Focus();
                    if (!OwnsForeground)
                    {
                        End("Devour cancelled: Windows denied overlay activation.");
                        return;
                    }
                }
            }
            else
                Show();
            Send(new { type = "start" });
            if (nativeAudioRun)
            {
                nativeAudio!.SetPhase("devour", sessionSpeed);
                report("Devour native absorption audio started.");
            }
            report("Devour absorbing: " + msg);
            changed();
            return;
        }
        if (msg == "void" && phase == "absorb")
        {
            if (shutdownIntent != ShutdownIntent.None)
            {
                phase = "shutdown-final";
                deadline = clock.Elapsed.TotalSeconds + 10;
                int generation = captureGeneration;
                changed();
                _ = BeginShutdownFinalAsync(generation);
                return;
            }
            phase = "void";
            report("Devour complete. Devour shortcut or Escape restores.");
            changed();
            if (restorePending)
                Restore();
            else if (nativeAudioRun)
            {
                nativeAudio!.SetPhase("void");
                report("Devour native spatial void audio started.");
            }
            return;
        }
        if (msg == "shutdown-finished" && phase == "shutdown-final")
        {
            var complete = shutdownCompleted;
            var intent = shutdownIntent;
            shutdownCompleted = null;
            if (ShutdownDevour.ShouldPowerOff(intent, true, testMode) && complete != null)
            {
                phase = "shutdown-wait";
                deadline = clock.Elapsed.TotalSeconds + 3;
                nativeAudio?.SetPhase("idle");
                try
                {
                    complete();
                }
                catch (Exception ex)
                {
                    End("Shutdown request failed: " + ex.Message);
                }
                return;
            }
            End("Shutdown Devour animation completed.");
            return;
        }
        if (msg == "joined" && phase == "restore")
        {
            ReleaseMute();
            return;
        }
        if (msg == "restore-request")
        {
            RequestRestore();
            return;
        }
        if (msg.StartsWith("rocks-front:") && phase == "restore")
        {
            if (msg.Length <= 4100000)
                frontRocks = msg.Substring(12);
            return;
        }
        if (msg.StartsWith("rocks-return:") && phase == "restore")
        {
            if (msg.Length <= 65536)
                returnedRocks = msg.Substring(13);
            return;
        }
        if (msg == "restored" && phase == "restore")
        {
            if (!finishingRocks)
                _ = FinishRocksAsync();
        }
    }
}
