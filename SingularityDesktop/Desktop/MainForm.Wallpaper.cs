using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm
{
    bool gravityApplied;

    void UpdateDisplayPolicies()
    {
        if (wallpaper == null)
            return;
        long now = Environment.TickCount64;
        if (now >= nextDisplayCheck)
        {
            nextDisplayCheck = now + 1800;
            ReconcileDisplays();
        }
        if (now >= nextPerformance)
        {
            nextPerformance = now + 500;
            foreach (var w in Surfaces())
                w.UpdateBudget(w == gestureWallpaper && wasDown, devour?.Busy == true);
        }
        if (now >= nextGravity && (wasDown || recycleLayer.Dragging || gravityApplied))
        {
            gravityApplied = wasDown || recycleLayer.Dragging;
            nextGravity = now + 50;
            var p = Cursor.Position;
            foreach (var w in Surfaces())
            {
                double strength = 0;
                if (
                    (
                        (
                            w == gestureWallpaper
                            && startedOnDesktop
                            && originHit
                            && wasDown
                            && !gestureConsumed
                            && !cancelled
                        )
                        || (
                            recycleLayer.Dragging && w.Bounds.Contains(p) && w.Config.CaptureEnabled
                        )
                    )
                    && devour?.Busy != true
                )
                {
                    var c = w.Global(w.View.Center);
                    var d = Math.Sqrt(Math.Pow(p.X - c.X, 2) + Math.Pow(p.Y - c.Y, 2));
                    strength = Math.Clamp(
                        1
                            - d
                                / (
                                    Math.Max(
                                        w.View.Radius,
                                        w.Bounds.Width * w.Config.Size / 100 * .30
                                    ) * 2.5
                                ),
                        0,
                        1
                    );
                }
                w.SetGravity(p, strength);
            }
        }
    }

    void ActivateWallpaper(bool deferDesktop = false)
    {
        if (wallpaper != null || closing || updating)
            return;
        deactivating = false;
        poll.Interval = 16;
        if (!auditMode)
            WallpaperCompetition.Start();
        int generation = ++activationGeneration;
        var p = Screen.PrimaryScreen!;
        if (cfg.BindPrimary(p.DeviceName))
        {
            refreshPrimaryControls?.Invoke();
            cfg.Save();
        }
        if (screen != p.Bounds)
        {
            screen = p.Bounds;
            overlay.Hide();
            overlay.Dispose();
            overlay = new(screen);
            overlayVisible = false;
            dot.Hide();
            dot.Stop();
            radiusHandle.Stop();
            radiusHandle.Hide();
            updateDock?.Invoke();
        }
        wallpaper = new(cfg, p, true, Report, OnArrival, OnGraphicsRecovery, () =>
            cfg.PreviewBaseline == null
        );
        if (!deferDesktop)
        {
            RefreshIconPositions();
            ReconcileDisplays(true);
        }
        wallpaper.View.SettingsOpen = overlayVisible;
        wallpaper.Publish();
        activation.Text = "Deactivate";
        UpdateOverlay();
        Report("Wallpaper active. " + cfg.Mode + " mode.");
        if (!auditMode)
        {
            mouseTrace.SetActive(true);
            _ = StartActiveFeatures(generation);
        }
    }

    void StopWallpaper()
    {
        EarlyWallpaper.Cancel();
        var elapsed = Stopwatch.StartNew();
        deactivating = true;
        ++activationGeneration;
        studioWindow?.Close();
        cancelBinTimer?.Invoke();
        mouseTrace.SetActive(false);
        ClearModeHotkeys();
        if (escapeRegistered)
        {
            UnregisterHotKey(Handle, DevourEscapeId);
            escapeRegistered = false;
        }
        overlay.Hide();
        dot.Hide();
        radiusHandle.Hide();
        windowClose?.SetEnabled(false);
        recycleLayer.Hide();
        devourQueued = false;
        devour?.DismissRockDepth();
        if (devour?.Busy == true)
            devour.End();
        AbortCapture();
        overlay.Hide();
        dot.Hide();
        dot.Stop();
        radiusHandle.Stop();
        radiusHandle.Hide();
        overlayVisible = false;
        var oldDevour = devour;
        devour = null;
        oldDevour?.Dispose();
        var hadWallpaper = wallpaper != null;
        foreach (var w in Surfaces())
            w.Park();
        if (!auditMode && !preserveFallback)
            try
            {
                DesktopIntegration.SetRecycle(false);
            }
            catch (Exception ex)
            {
                Report("Restore original Recycle Bin: " + ex.Message);
            }
        if (hadWallpaper && !auditMode && !preserveFallback)
            try
            {
                DesktopIntegration.RestoreFallback();
            }
            catch (Exception ex)
            {
                Report("Restore original wallpaper: " + ex.Message);
            }
        foreach (var w in secondary.Values)
            w.Dispose();
        secondary.Clear();
        wallpaper?.Dispose();
        wallpaper = null;
        WallpaperCompetition.Stop(!preserveFallback, exiting: closing);
        nextRecycleSync = 0;
        activation.Text = "Activate";
        deactivating = false;
        Report(
            "Singularity fully deactivated; preferences retained. "
                + elapsed.ElapsedMilliseconds
                + " ms."
        );
    }
}
