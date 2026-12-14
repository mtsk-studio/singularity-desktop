using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm
{
    void OnGraphicsRecovery(Wallpaper w, string why, bool balanced)
    {
        if (closing || updating || w.Disposed)
            return;
        var previousRenderer = w.Config.Renderer;
        var previousQuality = w.Config.Quality;
        var previousAdapter = w.Config.GpuAdapter;
        if (
            why.StartsWith("adaptive-quality:", StringComparison.Ordinal)
            && WallpaperProfile.Qualities.Contains(why[17..])
        )
        {
            w.Config.Quality = why[17..];
            why = "Selected highest measured sustainable resolution.";
        }
        else if (balanced)
        {
            var next = GpuRecovery.RecoveryTarget(w.Config.Renderer, w.Config.Quality);
            w.Config.Renderer = next.Renderer;
            w.Config.Quality = next.Quality;
        }
        else
        {
            w.Config.Renderer = "video";
            w.Config.Quality = "1080p";
        }
        if (w != wallpaper && cfg.DisplayProfiles.TryGetValue(w.Device, out var profile))
        {
            profile.Renderer = w.Config.Renderer;
            profile.Quality = w.Config.Quality;
        }
        if (cfg.PreviewBaseline is Config baseline)
        {
            if (
                w == wallpaper
                && baseline.Renderer == previousRenderer
                && baseline.Quality == previousQuality
                && baseline.GpuAdapter == previousAdapter
            )
            {
                baseline.Renderer = w.Config.Renderer;
                baseline.Quality = w.Config.Quality;
            }
            else if (
                w != wallpaper
                && baseline.DisplayProfiles.TryGetValue(w.Device, out var bp)
                && bp.Renderer == previousRenderer
                && bp.Quality == previousQuality
                && bp.GpuAdapter == previousAdapter
            )
            {
                bp.Renderer = w.Config.Renderer;
                bp.Quality = w.Config.Quality;
            }
        }
        cfg.Save();
        w.Publish();
        studioWindow?.ReflectRecovery(w.Device, w.Config.Renderer, w.Config.Quality, why, previousQuality, previousRenderer);
        Report(
            "Graphics safety recovery: "
                + w.Device
                + " -> "
                + w.Config.Renderer
                + " / "
                + w.Config.Quality
                + ". "
                + why
        );
    }

    IEnumerable<Wallpaper> Surfaces()
    {
        if (wallpaper != null)
            yield return wallpaper;
        foreach (var w in secondary.Values)
            yield return w;
    }

    Wallpaper? SurfaceAt(Point p) => Surfaces().FirstOrDefault(w => w.Bounds.Contains(p));

    static string DisplayTopology() =>
        string.Join(
            ";",
            Screen
                .AllScreens.OrderBy(x => x.DeviceName)
                .Select(x => $"{x.DeviceName}:{x.Bounds}:{x.WorkingArea}:{x.Primary}")
        );

    void ReconcileDisplays(bool force = false)
    {
        if (studioWindow != null && studioTopology != DisplayTopology())
        {
            Report("Display layout changed; unapplied Studio changes discarded.");
            studioWindow.Close();
            return;
        }
        if (
            wallpaper == null
            || captures.Any(c => !c.RecoverOnly)
            || Surfaces().Any(w => w.View.Playing || w.View.Hold)
            || devour?.Busy == true
            || wasDown
        )
            return;
        var primary = Screen.PrimaryScreen!;
        var all = Screen.AllScreens;
        bool primaryChanged = cfg.BindPrimary(primary.DeviceName);
        if (primaryChanged)
        {
            refreshPrimaryControls?.Invoke();
            cfg.Save();
        }
        var topology = string.Join(
            ";",
            all.OrderBy(x => x.DeviceName).Select(x => $"{x.DeviceName}:{x.Bounds}:{x.Primary}")
        );
        bool changedTopology = topology != lastTopology;
        lastTopology = topology;
        if (
            wallpaper.Device != primary.DeviceName
            || wallpaper.Bounds != primary.Bounds
            || wallpaper.WorkingArea != primary.WorkingArea
            || wallpaper.AdapterKey != cfg.GpuAdapter
            || (
                changedTopology
                && wallpaper.ResolvedAdapter
                    != GraphicsAdapters.Resolve(cfg.GpuAdapter, primary.DeviceName)
            )
        )
        {
            wallpaper.Dispose();
            screen = primary.Bounds;
            overlay.Hide();
            overlay.Dispose();
            overlay = new(screen);
            overlayVisible = false;
            dot.Hide();
            dot.Stop();
            radiusHandle.Stop();
            radiusHandle.Hide();
            updateDock?.Invoke();
            wallpaper = new(cfg, primary, true, Report, OnArrival, OnGraphicsRecovery, () =>
                cfg.PreviewBaseline == null
            );
            Report("Primary display geometry synchronized.");
        }
        var enabled = all.Where(x =>
                !x.Primary && cfg.DisplayProfiles.TryGetValue(x.DeviceName, out var p) && p.Enabled
            )
            .ToDictionary(x => x.DeviceName, StringComparer.OrdinalIgnoreCase);
        foreach (var key in secondary.Keys.ToArray())
        {
            var w = secondary[key];
            if (
                !enabled.TryGetValue(key, out var monitor)
                || w.Bounds != monitor.Bounds
                || w.WorkingArea != monitor.WorkingArea
                || w.AdapterKey != cfg.DisplayProfiles[key].GpuAdapter
                || (
                    changedTopology
                    && w.ResolvedAdapter
                        != GraphicsAdapters.Resolve(cfg.DisplayProfiles[key].GpuAdapter, key)
                )
            )
            {
                w.Dispose();
                secondary.Remove(key);
                if (
                    cfg.PreviewBaseline == null
                    && key != primary.DeviceName
                    && all.Any(x => x.DeviceName == key)
                    && !enabled.ContainsKey(key)
                )
                    try
                    {
                        DesktopIntegration.RestoreFallbackFor(w.Bounds);
                    }
                    catch (Exception ex)
                    {
                        Report("Display restore: " + ex.Message);
                    }
            }
        }
        foreach (var (key, monitor) in enabled)
        {
            var p = cfg.DisplayProfiles[key];
            p.IconSoundEnabled = cfg.IconSoundEnabled;
            p.IconSoundVolume = cfg.IconSoundVolume;
            if (!secondary.TryGetValue(key, out var existing))
            {
                secondary[key] = new Wallpaper(
                    p.ToConfig(),
                    monitor,
                    false,
                    Report,
                    OnArrival,
                    OnGraphicsRecovery,
                    () => cfg.PreviewBaseline == null
                );
                Report("Independent wallpaper enabled: " + key);
            }
            else if (
                force && !WallpaperProfile.Equivalent(p, WallpaperProfile.From(existing.Config))
            )
            {
                p.Apply(existing.Config, true);
                existing.UpdateBudget(false, false);
                existing.Publish();
            }
        }
        if (cfg.PreviewBaseline == null && (force || changedTopology))
            foreach (
                var monitor in all.Where(m => !m.Primary && !enabled.ContainsKey(m.DeviceName))
            )
                try
                {
                    DesktopIntegration.RestoreFallbackFor(monitor.Bounds);
                }
                catch (Exception ex)
                {
                    Report("Display restore: " + ex.Message);
                }
        if (force && wallpaper != null)
        {
            wallpaper.UpdateBudget(false, false);
            wallpaper.Publish();
        }
    }
}
