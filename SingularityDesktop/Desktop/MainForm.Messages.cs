using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm
{
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x11)
        {
            queryingSession = true;
            try
            {
                base.WndProc(ref m);
            }
            finally
            {
                queryingSession = false;
            }
            return;
        }
        if (m.Msg == 0x16)
        {
            if (m.WParam == IntPtr.Zero) { }
            else
            {
                try
                {
                    FinishClosing(CloseReason.WindowsShutDown);
                }
                catch (Exception ex)
                {
                    Report("Shutdown cleanup: " + ex.Message);
                }
            }
            base.WndProc(ref m);
            return;
        }
        if (m.Msg == Program.SetupCloseMessage && Program.SetupCloseMessage != 0)
        {
            RequestUpdateShutdown();
            return;
        }
        if (m.Msg == 0x0312)
        {
            if (recordingShortcut || modeEditing)
                return;
            int id = m.WParam.ToInt32();
            if (
                id >= ModeHotkeyBase
                && id < ModeHotkeyBase + 5
                && registeredModes.ContainsKey((DevourMode)(id - ModeHotkeyBase))
            )
            {
                DevourToggle((DevourMode)(id - ModeHotkeyBase));
                return;
            }
            if (id == DevourEscapeId)
            {
                if (devour?.OwnsForeground == true)
                    devour.RequestRestore();
                return;
            }
        }
        base.WndProc(ref m);
    }

    internal static async Task RetryRecycleRecoveryAsync(
        Func<bool> pending, Action restoreStale, Func<bool> active, Func<Task> wait
    )
    {
        // Do not delete the journal or take over a live process's lease. Only
        // RestoreStale may clear it after Explorer confirms the original icon.
        for (int attempt = 0; pending(); attempt++)
        {
            if (attempt >= 6 || !active())
                throw new IOException("Recycle Bin recovery remains pending.");
            await wait();
            if (!active())
                throw new IOException("Desktop recovery request expired.");
            if (pending())
                restoreStale();
        }
    }

    internal void RequestUpdateShutdown(bool uninstall = false)
    {
        if (closing || updating)
            return;
        updating = true;
        cancelShortcutRecording?.Invoke();
        studioWindow?.Close();
        BeginInvoke(
            (Action)(
                async () =>
                {
                    if (closing)
                        return;
                    if (uninstall && !SetupRequests.RemovalPending())
                    {
                        updating = false;
                        return;
                    }
                    try
                    {
                        Report(
                            uninstall
                                ? "Uninstaller requested graceful shutdown."
                                : "Installer requested graceful update shutdown."
                        );
                        ClearModeHotkeys();
                        poll.Stop();
                        save.Stop();
                        devourQueued = false;
                        recycleLayer.Hide();
                        if (devour?.Busy == true)
                            devour.End(
                                uninstall ? "Devour ended for removal." : "Devour ended for update."
                            );
                        AbortCapture();
                        IconRecovery.Recover();
                        // Explorer may finish repainting the original Recycle Bin after
                        // its visibility guard has restored the registry preference.
                        await RetryRecycleRecoveryAsync(
                            () => File.Exists(Path.Combine(Program.DataRoot, "recycle-widget-lease.json")),
                            RecycleVisibilityLease.RestoreStale,
                            () => !closing && (!uninstall || SetupRequests.RemovalPending()),
                            () => Task.Delay(500)
                        );
                        if (closing)
                            return;
                        if (uninstall && !SetupRequests.RemovalPending())
                            throw new IOException("The removal request expired.");
                        if (
                            IconJournal.Current.Exists
                            || File.Exists(Path.Combine(Program.DataRoot, "devour-mute-lease.json"))
                            || File.Exists(
                                Path.Combine(Program.DataRoot, "recycle-widget-lease.json")
                            )
                        )
                            throw new IOException("Desktop or audio recovery journal remains.");
                        cfg.Save();
                        // Uninstall must also release the desktop ownership leases. Never
                        // terminate a stalled process. The installer cancels on timeout.
                        if (uninstall)
                        {
                            removing = true;
                            StopWallpaper();
                            DesktopIntegration.SetRecycle(false);
                            DesktopIntegration.RestoreFallback();
                        }
                        Close();
                    }
                    catch (Exception ex)
                    {
                        Report("Safe shutdown blocked: " + ex.Message);
                        if (!closing)
                        {
                            removing = false;
                            updating = false;
                            poll.Start();
                        }
                    }
                }
            )
        );
    }
}
