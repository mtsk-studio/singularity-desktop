using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm
{
    bool removing;

    void FinishClosing(CloseReason reason)
    {
        if (closing)
            return;
        closing = true;
        ClearModeHotkeys();
        studioWindow?.Close();
        cancelShortcutRecording?.Invoke();
        preserveFallback =
            (updating && !removing)
            || (
                cfg.StartAtSignIn
                && DesktopIntegration.StartupAllowed
                && reason == CloseReason.WindowsShutDown
            );
        if (escapeRegistered)
        {
            UnregisterHotKey(Handle, DevourEscapeId);
            escapeRegistered = false;
        }
        poll.Stop();
        save.Stop();
        mouseTrace.Dispose();
        windowClose?.Dispose();
        StopWallpaper();
        recycleLayer.Dispose();
        if (!auditMode && !preserveFallback)
            try
            {
                DesktopIntegration.SetRecycle(false);
                Report("Original Recycle Bin icon restored on exit.");
            }
            catch (Exception ex)
            {
                Report("Recycle Bin exit restore: " + ex.Message);
            }
        devour?.Dispose();
        overlay.Dispose();
        dot.Dispose();
        radiusHandle.Dispose();
        updater.Dispose();
        tray.Visible = false;
        tray.Dispose();
        if (!auditMode)
            cfg.Save();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!queryingSession)
            FinishClosing(e.CloseReason);
        base.OnFormClosing(e);
    }
}
