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
    public void RequestRestore()
    {
        if (shutdownIntent != ShutdownIntent.None)
        {
            End("Shutdown Devour cancelled.");
            return;
        }
        if (phase == "void")
            Restore();
        else if ((phase == "absorb" || phase == "preparing") && !restorePending)
        {
            restorePending = true;
            report("Devour restoration queued.");
        }
    }

    void ReleaseMute()
    {
        var lease = muteLease;
        muteLease = null;
        try
        {
            lease?.Dispose();
        }
        catch (Exception ex)
        {
            report("Devour audio restore: " + ex.Message);
        }
    }

    public void Restore()
    {
        if (phase != "void")
            return;
        restorePending = false;
        phase = "restore";
        double fixedTime = sessionBlast == 1 ? 8.2 : 7.4;
        deadline =
            clock.Elapsed.TotalSeconds + fixedTime + (20 - fixedTime) / (sessionSpeed / 100.0) + 8;
        try
        {
            Send(new { type = "restore" });
            if (nativeAudioRun)
            {
                nativeAudio!.SetPhase("rebirth", sessionSpeed, sessionBlast);
                report("Devour native restoration audio started.");
            }
            report("Devour restoring.");
            changed();
        }
        catch (Exception ex)
        {
            End("Devour restore failed: " + ex.Message);
        }
    }

    public void Toggle(Config cfg)
    {
        if (phase == "void")
            Restore();
        else if (!Busy)
            Begin(cfg);
    }

    public void DismissRockDepth()
    {
        rockDepth?.Dismiss();
        rockDepth = null;
    }

    public void RockDepthClick(Point p) => rockDepth?.OnPointerSelection(p);

    async Task UnpinSafe(Func<Task>? unpin)
    {
        try
        {
            if (unpin != null)
                await unpin();
        }
        catch (Exception ex)
        {
            report("Rock depth release: " + ex.Message);
        }
    }

    RockDepthOverlay? PrepareRockDepth()
    {
        if (
            testMode
            || suppressRocks
            || frontRocks == null
            || returnedRocks == null
            || rockWindows.Length == 0
        )
            return null;
        RockDepthOverlay? layer = null;
        try
        {
            var current = RockWindowCoverage.Snapshot(originalScreen, Handle);
            if (
                RockWindowCoverage.Full(originalScreen, current)
                || !rockWindows.SequenceEqual(current)
            )
                return null;
            var payload = JsonNode.Parse(frontRocks)!.AsObject();
            var ids = payload["ids"]!.AsArray().Select(n => n!.GetValue<int>()).ToHashSet();
            if (ids.Count == 0 || ids.Count > 32)
                return null;
            var state = JsonNode.Parse(returnedRocks)!.AsObject();
            foreach (var item in state["items"]!.AsArray())
                if (ids.Contains(item!["id"]!.GetValue<int>()))
                    item["pinned"] = true;
            var unpin = unpinRocks;
            layer = new RockDepthOverlay(originalScreen, rockWindows, () =>
            {
                rockDepth = null;
                _ = UnpinSafe(unpin);
            });
            if (!layer.Present(payload["png"]!.GetValue<string>()))
            {
                layer.Dispose();
                return null;
            }
            returnedRocks = state.ToJsonString();
            return layer;
        }
        catch (Exception ex)
        {
            layer?.Dispose();
            report("Rock depth preparation: " + ex.Message);
            return null;
        }
    }

    async Task FinishRocksAsync()
    {
        finishingRocks = true;
        var generation = captureGeneration;
        var release = returnRocks;
        returnRocks = null;
        var layer = PrepareRockDepth();
        try
        {
            if (release != null)
                await release(returnedRocks).WaitAsync(TimeSpan.FromMilliseconds(900));
        }
        catch (Exception ex)
        {
            layer?.Dispose();
            layer = null;
            _ = UnpinSafe(unpinRocks);
            report("Rock handoff: " + ex.Message);
        }
        if (generation == captureGeneration)
        {
            End("Devour restored.");
            if (layer != null)
            {
                try
                {
                    rockDepth = layer;
                    layer.ActivateLayer();
                }
                catch
                {
                    layer.Dismiss();
                }
            }
        }
        else
        {
            layer?.Dispose();
            _ = UnpinSafe(unpinRocks);
        }
    }

    public void End(string reason = "Devour closed.")
    {
        var release = returnRocks;
        returnRocks = null;
        returnedRocks = null;
        frontRocks = null;
        finishingRocks = false;
        if (release != null)
            _ = ReleaseRocksAsync(release);
        bool wasBusy = Busy;
        bool hadFocus = Native.GetForegroundWindow() == Handle;
        captureGeneration++;
        phase = "idle";
        restorePending = false;
        shutdownIntent = ShutdownIntent.None;
        shutdownCompleted = null;
        nativeAudio?.SetPhase("idle");
        nativeAudioRun = false;
        if (
            wasBusy
            && !testMode
            && hadFocus
            && priorForeground != IntPtr.Zero
            && Native.IsWindow(priorForeground)
        )
            SetForegroundWindow(priorForeground);
        try
        {
            if (native != null || web.CoreWebView2 != null)
                Send(new { type = "clear" });
        }
        catch { }
        Hide();
        if (native == null)
            RendererEnvironment.Memory(web.CoreWebView2, true);
        TopMost = false;
        Bounds = new Rectangle(
            -10000,
            -10000,
            Screen.PrimaryScreen!.Bounds.Width,
            Screen.PrimaryScreen.Bounds.Height
        );
        ReleaseMute();
        if (wasBusy)
        {
            if (
                !testMode
                && hadFocus
                && priorForeground != IntPtr.Zero
                && Native.IsWindow(priorForeground)
                && Native.GetForegroundWindow() != priorForeground
            )
                SetForegroundWindow(priorForeground);
            priorForeground = IntPtr.Zero;
            report(reason);
            changed();
        }
    }

    async Task ReleaseRocksAsync(Func<string?, Task> release)
    {
        try
        {
            await release(null);
        }
        catch (Exception ex)
        {
            report("Rock release: " + ex.Message);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (Busy)
        {
            if ((keyData == Keys.Escape) && (msg.LParam.ToInt64() & (1L << 30)) == 0)
                RequestRestore();
            if (keyData == (Keys.Alt | Keys.F4))
            {
                End("Devour emergency exit.");
                return true;
            }
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!disposed && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            End("Devour emergency exit.");
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            DismissRockDepth();
            End();
            disposed = true;
            ready = false;
            if (sessionNotifications)
            {
                DevourModes.WTSUnRegisterSessionNotification(Handle);
                sessionNotifications = false;
            }
            if (displayNotification != IntPtr.Zero)
            {
                DevourModes.UnregisterPowerSettingNotification(displayNotification);
                displayNotification = IntPtr.Zero;
            }
            guard.Stop();
            guard.Dispose();
            nativeAudio?.Dispose();
            native?.Dispose();
            web.Dispose();
        }
        base.Dispose(disposing);
    }
}
