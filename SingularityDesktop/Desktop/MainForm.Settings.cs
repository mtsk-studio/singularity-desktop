using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm
{
    void ToggleSettings()
    {
        startupVisibilityReleased = true;
        if (Visible)
            Hide();
        else
        {
            collapseSettings?.Invoke();
            Show();
            Activate();
            UpdateOverlay();
        }
    }

    void RefreshLog()
    {
        try
        {
            using var stream = new FileStream(
                log,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );
            const int limit = 65536;
            if (stream.Length > limit)
                stream.Seek(-limit, SeekOrigin.End);
            using var reader = new StreamReader(stream);
            if (stream.Position > 0)
                reader.ReadLine();
            logBox.Text = reader.ReadToEnd();
            logBox.SelectionStart = logBox.TextLength;
            logBox.ScrollToCaret();
        }
        catch { }
    }

    long nextLogSizeCheck;

    void Report(string msg)
    {
        try
        {
            long now = Environment.TickCount64;
            if (now >= nextLogSizeCheck)
            {
                nextLogSizeCheck = now + 30000;
                if (File.Exists(log) && new FileInfo(log).Length > 4 * 1024 * 1024)
                    File.Move(log, log + ".previous", true);
            }
            File.AppendAllText(
                log,
                DateTime.Now.ToString("HH:mm:ss") + " " + msg + Environment.NewLine
            );
        }
        catch { }
        if (logBox?.Visible == true)
        {
            if (logBox.TextLength > 65536)
                RefreshLog();
            else
                logBox.AppendText(
                    DateTime.Now.ToString("HH:mm:ss") + " " + msg + Environment.NewLine
                );
            logBox.ScrollToCaret();
        }
    }

    Point Local(Point p) => new(p.X - screen.X, p.Y - screen.Y);

    Point Global(PointF p) => new(screen.X + (int)Math.Round(p.X), screen.Y + (int)Math.Round(p.Y));

    void MoveCenter(Point p, bool locked)
    {
        if (wallpaper == null)
            return;
        var l = Local(p);
        double x = Math.Clamp(l.X, 12, screen.Width - 12) / (double)screen.Width,
            y = Math.Clamp(l.Y, 12, screen.Height - 12) / (double)screen.Height;
        if (x != cfg.CaptureX || y != cfg.CaptureY)
        {
            cfg.CaptureX = x;
            cfg.CaptureY = y;
            Changed();
        }
        if (locked)
            Report("Capture zone locked at " + Global(wallpaper.View.Center));
    }

    void SyncIconAudio()
    {
        if (rebindingDefaults)
            return;
        foreach (var p in cfg.DisplayProfiles.Values)
        {
            p.IconSoundEnabled = cfg.IconSoundEnabled;
            p.IconSoundVolume = cfg.IconSoundVolume;
        }
        foreach (var w in secondary.Values)
        {
            if (
                w.Config.IconSoundEnabled == cfg.IconSoundEnabled
                && w.Config.IconSoundVolume == cfg.IconSoundVolume
            )
                continue;
            w.Config.IconSoundEnabled = cfg.IconSoundEnabled;
            w.Config.IconSoundVolume = cfg.IconSoundVolume;
            if (sliderDragging)
                secondaryAudioDirty = true;
            else
                w.Publish();
        }
    }

    void Changed(bool affectsWallpaper = true)
    {
        if (closing || rebindingDefaults)
            return;
        if (
            !studioApplying
            && studioWindow != null
            && studioRuntime != null
            && cfg.PreviewBaseline != null
        )
        {
            var actual = cfg.Snapshot();
            ProfileMerge.CopyChanges(studioRuntime, actual, cfg.PreviewBaseline);
            studioWindow.MergeSidebar(studioRuntime, actual);
            studioRuntime = actual;
        }
        if (!save.Enabled)
            save.Start();
        if (affectsWallpaper && wallpaper != null)
        {
            settingsDirty = true;
            if (!sliderDragging)
                FlushSettings();
        }
    }

    void FlushSettings()
    {
        if (settingsDirty)
        {
            settingsDirty = false;
            if (wallpaper != null)
            {
                wallpaper.View.SettingsOpen = overlayVisible;
                UpdateRing();
                wallpaper.Publish();
            }
        }
        if (secondaryAudioDirty)
        {
            secondaryAudioDirty = false;
            foreach (var w in secondary.Values)
                if (!w.Disposed)
                    w.Publish();
        }
    }

    void ResizeRadius(int value, bool finished)
    {
        if (wallpaper == null || closing || updating)
            return;
        lastSliderChange = watch.Elapsed.TotalSeconds;
        nextClearance = lastSliderChange + .22;
        if (cfg.Radius != value)
        {
            cfg.Radius = value;
            refreshRadiusControl?.Invoke();
            Changed();
        }
        if (finished)
            try
            {
                cfg.Save();
            }
            catch (Exception ex)
            {
                Report("Radius save failed: " + ex.Message);
                if (!save.Enabled)
                    save.Start();
            }
    }

    void UpdateRing()
    {
        if (wallpaper == null || !overlayVisible)
            return;
        var c = wallpaper.View.Center;
        overlay.UpdateRing(c, wallpaper.View.Radius);
        dot.Place(Global(c));
        radiusHandle.Place(
            Global(c),
            wallpaper.View.Radius,
            Screen.FromRectangle(screen).WorkingArea
        );
    }

    void UpdateOverlay()
    {
        bool visible =
            devour?.Busy != true
            && wallpaper != null
            && cfg.HoleEnabled
            && Visible
            && (
                Native.DesktopForeground()
                || Native.GetForegroundWindow() == Handle
                || Native.GetForegroundWindow() == dot.Handle
                || Native.GetForegroundWindow() == radiusHandle.Handle
                || dot.Moving
                || radiusHandle.Moving
            );
        if (visible == overlayVisible)
            return;
        overlayVisible = visible;
        if (wallpaper != null)
        {
            wallpaper.View.SettingsOpen = visible;
            settingsDirty = true;
        }
        if (visible)
        {
            UpdateRing();
            overlay.Show();
            dot.Show();
            dot.BringToFront();
            radiusHandle.Show();
            radiusHandle.BringToFront();
        }
        else
        {
            overlay.Hide();
            dot.Stop();
            dot.Hide();
            radiusHandle.Stop();
            radiusHandle.Hide();
        }
    }
}
