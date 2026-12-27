using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm : Form
{
    internal SetupRequests? SetupListener;

    void InitializeTimers()
    {
        Disposed += (_, _) =>
        {
            poll.Dispose();
            save.Dispose();
        };
        save.Tick += (s, e) =>
        {
            save.Stop();
            try
            {
                cfg.Save();
                save.Interval = 300;
            }
            catch (Exception ex)
            {
                Report("Settings save failed; retrying: " + ex.Message);
                save.Interval = 2000;
                if (!closing && !updating)
                    save.Start();
            }
        };
        poll.Tick += (s, e) =>
        {
            try
            {
                SetupListener?.DispatchPending();
                if (updating || closing)
                    return;
                if (!desktopReady)
                {
                    UpdateDevourHotkey();
                    return;
                }
                // Keep pointer tracking responsive during capture. The tray-only state
                // needs only occasional maintenance and installer signal checks.
                poll.Interval =
                    !EffectsActive ? 250
                    : (
                        !Visible
                        && !wasDown
                        && !recycleLayer.Dragging
                        && !devourQueued
                        && devour?.Busy != true
                        && captures.Count == 0
                        && !CaptureEnabledOnAnyDisplay()
                    )
                        ? 50
                    : 16;
                if (!EffectsActive)
                {
                    mouseTrace.Drain(out _);
                    RetryPendingRecovery(Environment.TickCount64);
                    if (Environment.TickCount64 >= nextRecycleSync)
                    {
                        nextRecycleSync = Environment.TickCount64 + 2000;
                        try
                        {
                            DesktopIntegration.SetRecycle(false);
                        }
                        catch (Exception ex)
                        {
                            Report("Recycle restoration retry: " + ex.Message);
                        }
                    }
                    return;
                }
                TrimIdleDevour();
                UpdateOverlay();
                dot.Follow();
                FlushSettings();
                UpdateDevourHotkey();
                if (studioWindow == null && !recycleLayer.Dragging)
                    TrackDrag();
                else
                {
                    mouseTrace.Drain(out _);
                    Reset();
                    wasDown = false;
                    ServiceDevourRequest();
                }
                UpdateDisplayPolicies();
                if (Environment.TickCount64 >= nextRecycleSync)
                {
                    nextRecycleSync = Environment.TickCount64 + 300;
                    try
                    {
                        if (
                            cfg.BlackHoleRecycleIcon
                            && cfg.RecycleArtworkSize > 50
                            && (studioWindow != null || recycleLayer.Dragging)
                            && watch.Elapsed.TotalSeconds >= nextSnapshot
                        )
                        {
                            nextSnapshot = watch.Elapsed.TotalSeconds + .65;
                            RefreshIconPositions();
                        }
                        recycleLayer.Sync(
                            cfg,
                            iconPositions,
                            EffectsActive && devour?.Busy != true && !devourQueued
                        );
                    }
                    catch (Exception ex)
                    {
                        recycleLayer.Hide();
                        Report("Recycle artwork layer: " + ex.Message);
                        nextRecycleSync = Environment.TickCount64 + 3000;
                    }
                }
            }
            catch (Exception ex)
            {
                Reset();
                Report("Input processing: " + ex.Message);
            }
        };
        if (!auditMode)
            poll.Start();
        VisibleChanged += (s, e) =>
        {
            if (!Visible)
                dot.Stop();
            Changed();
            UpdateOverlay();
        };
        var startupKick = new System.Windows.Forms.Timer { Interval = 1 };
        startupKick.Tick += async (s, e) =>
        {
            startupKick.Stop();
            startupKick.Dispose();
            if (auditMode || closing || updating)
                return;
            try
            {
                var boot = Stopwatch.StartNew();
                Report("Startup: main settings constructed; launching wallpaper first.");
                ActivateWallpaper(deferDesktop: true);
                UpdateDevourHotkey(true);
                await Task.Delay(100);
                bool waitingLogged = false;
                while (Native.ListView() == IntPtr.Zero && !closing && !updating)
                {
                    if (!waitingLogged && boot.Elapsed.TotalSeconds > 10)
                    {
                        Report("Startup waiting for Explorer; native wallpaper retained.");
                        waitingLogged = true;
                    }
                    await Task.Delay(waitingLogged ? 250 : 50);
                }
                if (closing || updating)
                    return;
                while (
                    EffectsActive
                    && wallpaper?.Ready != true
                    && boot.Elapsed.TotalSeconds < 20
                    && !closing
                    && !updating
                )
                    await Task.Delay(50);
                if (closing || updating)
                    return;
                try
                {
                    IconRecovery.Recover();
                    RecycleVisibilityLease.RestoreStale();
                }
                catch (Exception ex)
                {
                    Report("Recovery pending: " + ex.Message);
                }
                try
                {
                    RefreshIconPositions();
                }
                catch (Exception ex)
                {
                    Report("Desktop icon snapshot: " + ex.Message);
                }
                desktopReady = true;
                nextSnapshot = 0;
                ReconcileDisplays(true);
                UpdateOverlay();
                Report(
                    "Startup desktop integration ready ("
                        + boot.ElapsedMilliseconds
                        + " ms since initialization)."
                );
                Report(
                    mouseTrace.Ready
                        ? "Desktop mouse trace ready."
                        : "Mouse trace starting; polling fallback available."
                );
            }
            catch (Exception ex)
            {
                Report("Startup initialization: " + ex.Message);
            }
            finally
            {
                _ = FinishStartupServices();
            }
        };
        if (!auditMode)
            startupKick.Start();
        else
            startupKick.Dispose();
    }
}
