using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm
{
    async Task FinishStartupServices()
    {
        if (closing || updating) return;
        updater.Start();
        while (!closing && !updating && EffectsActive && wallpaper?.Ready != true)
            await Task.Delay(100);
        if (closing || updating)
            return;
        if (cfg.StartAtSignIn && DesktopIntegration.StartupAllowed)
            try
            {
                DesktopIntegration.SyncStartupTask(true);
            }
            catch (Exception ex)
            {
                Program.LogUnhandled("Startup fallback migration", ex);
            }
    }

    async Task StartActiveFeatures(int generation)
    {
        try
        {
            while (EffectsActive && generation == activationGeneration && !desktopReady)
                await Task.Delay(50);
            if (!EffectsActive || generation != activationGeneration)
                return;
            Report("Activation: Explorer ready; applying Recycle Bin preference.");
            try
            {
                DesktopIntegration.SetRecycle(
                    cfg.BlackHoleRecycleIcon,
                    cfg.RecycleArtworkSize,
                    cfg.RecycleArtworkOffset,
                    cfg.RecycleArtworkRotation
                );
                nextRecycleSync = 0;
            }
            catch (Exception ex)
            {
                Report("Recycle Bin activation: " + ex.Message);
            }
            while (EffectsActive && generation == activationGeneration && wallpaper?.Ready != true)
                await Task.Delay(50);
            if (!EffectsActive || generation != activationGeneration)
                return;
            Report("Activation: live wallpaper ready; enabling remaining effects.");
            UpdateDevourHotkey(true);
            if (!cfg.WindowCloseEnabled)
                return;
            var frames = await Task.Run(ClothOverlay.LoadHoleFrames);
            if (!EffectsActive || generation != activationGeneration || !cfg.WindowCloseEnabled)
            {
                frames.Dispose();
                return;
            }
            if (windowClose?.SetEnabled(true, frames) == true)
                Report("Black hole window closing enabled.");
            else
                Report("Window closing animation unavailable; preference retained.");
        }
        catch (Exception ex)
        {
            Report("Active feature initialization: " + ex.Message);
        }
    }

    void EnsureDevour()
    {
        if (
            auditMode
            || !EffectsActive
            || (!cfg.DevourEnabled && !cfg.DevourModeBindings.ContainsKey(DevourMode.Shutdown))
            || devour != null
        )
            return;
        devourLastUsed = Environment.TickCount64;
        devour = new(Report, DevourChanged);
        devour.ConfigureAudio(cfg);
        _ = devour.InitializeAsync();
    }

    void TrimIdleDevour()
    {
        if (
            devour == null
            || devour.Busy
            || devourQueued
            || Environment.TickCount64 - devourLastUsed < 30000
        )
            return;
        var unused = devour;
        devour = null;
        unused.Dispose();
        Report("Idle Devour renderer and audio released.");
    }
}
