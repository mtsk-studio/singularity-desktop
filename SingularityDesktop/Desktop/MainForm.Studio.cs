using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm : Form
{
    void OpenStudio(int tab, Action refreshSidebar)
    {
        if (studioWindow != null && !studioWindow.IsDisposed)
        {
            studioWindow.SelectTab(tab);
            studioWindow.Activate();
            return;
        }
        if (
            captures.Count != 0
            || Surfaces().Any(w => w.View.Playing)
            || devour?.Busy == true
            || (Native.GetAsyncKeyState(1) & 0x8000) != 0
        )
        {
            Report("Finish the current desktop interaction before editing profiles.");
            return;
        }
        Reset();
        wasDown = false;
        void ApplyProfiles(
            WallpaperProfile primary,
            Dictionary<string, WallpaperProfile> displays,
            bool commit
        )
        {
            if (closing || updating)
                return;
            if (studioWindow != null && studioTopology != DisplayTopology())
            {
                Report("Display layout changed; reopen Studio to edit the new layout.");
                studioWindow.Close();
                return;
            }
            studioApplying = true;
            try
            {
                Reset();
                wasDown = false;
                var oldPrimary = WallpaperProfile.From(cfg);
                var oldDisplays = JsonSerializer.Serialize(cfg.DisplayProfiles);
                var oldMode = cfg.Mode;
                var oldArmed = cfg.CaptureEnabled;
                var audio = (
                    cfg.SoundEnabled,
                    cfg.SoundVolume,
                    cfg.IconSoundEnabled,
                    cfg.IconSoundVolume
                );
                primary.Apply(cfg);
                (cfg.SoundEnabled, cfg.SoundVolume, cfg.IconSoundEnabled, cfg.IconSoundVolume) =
                    audio;
                cfg.Mode = oldMode;
                cfg.CaptureEnabled = oldArmed;
                cfg.DisplayProfiles = displays.ToDictionary(
                    x => x.Key,
                    x => StudioForm.Clone(x.Value),
                    StringComparer.OrdinalIgnoreCase
                );
                SyncIconAudio();
                refreshSidebar();
                devour?.ConfigureAudio(cfg);
                bool displaysChanged = oldDisplays != JsonSerializer.Serialize(cfg.DisplayProfiles);
                if (
                    wallpaper != null
                    && (displaysChanged || oldPrimary.GpuAdapter != cfg.GpuAdapter)
                )
                    ReconcileDisplays(true);
                else if (
                    wallpaper != null
                    && !WallpaperProfile.Equivalent(oldPrimary, WallpaperProfile.From(cfg))
                )
                    wallpaper.UpdateBudget(false, devour?.Busy == true);
                if (commit)
                {
                    cfg.CommitPreview();
                    Report("Studio profile settings applied.");
                }
                Changed();
            }
            finally
            {
                studioRuntime = cfg.Snapshot();
                studioApplying = false;
            }
        }
        save.Stop();
        cfg.Save();
        cfg.PreviewBaseline = cfg.Snapshot();
        studioRuntime = cfg.Snapshot();
        var studio = new StudioForm(
            cfg,
            tab,
            Surfaces()
                .ToDictionary(w => w.Device, w => w.RenderStatus, StringComparer.OrdinalIgnoreCase),
            s => ApplyProfiles(s.Primary, s.Secondary, true),
            key => Surfaces().FirstOrDefault(w => w.Device == key)?.ActiveAdapter ?? "",
            key => Surfaces().FirstOrDefault(w => w.Device == key)?.GpuDetails ?? "",
            s => ApplyProfiles(s.Primary, s.Secondary, false)
        );
        studioTopology = DisplayTopology();
        studioWindow = studio;
        UpdateDevourHotkey(true);
        studio.FormClosed += (sender, args) =>
        {
            studioWindow = null;
            studioRuntime = null;
            var baseline = cfg.PreviewBaseline;
            if (baseline != null && !closing && !updating)
            {
                // Apply the last committed profile through the same runtime path.
                ApplyProfiles(WallpaperProfile.From(baseline), baseline.DisplayProfiles, false);
            }
            if (baseline != null && (closing || updating))
            {
                foreach (var prop in typeof(Config).GetProperties())
                    if (prop.CanRead && prop.CanWrite && prop.GetIndexParameters().Length == 0)
                        prop.SetValue(cfg, prop.GetValue(baseline));
            }
            cfg.PreviewBaseline = null;
            if (!closing && !updating)
            {
                cfg.Save();
                if (wallpaper != null)
                    ReconcileDisplays(true);
                UpdateDevourHotkey(true);
            }
            Reset();
            wasDown = false;
        };
        studio.Show(this);
    }
}
