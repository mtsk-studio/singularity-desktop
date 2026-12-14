using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm
{
    bool CaptureRecycleWidget(Point origin, Point from, Point to, Action<Point> done)
    {
        if (
            closing
            || updating
            || studioWindow != null
            || devour?.Busy == true
            || captures.Count != 0
        )
            return false;
        var w = SurfaceAt(origin);
        if (
            w?.Ready != true
            || !w.Config.HoleEnabled
            || !w.Config.CaptureEnabled
            || !SegmentEntry(
                w.Local(from),
                w.Local(to),
                w.View.Center,
                w.View.Radius,
                out var entry
            )
        )
            return false;
        Point destination = origin;
        try
        {
            if (w.Config.Mode == CaptureMode.Eject || w.Config.Mode == CaptureMode.Random)
            {
                var spacing = Native.Spacing();
                var target =
                    w.Config.Mode == CaptureMode.Eject
                        ? Slots.Mirror(w.WorkingArea, origin, spacing)
                        : RandomDestination(w, origin, "shell:::" + Native.RecycleBinId);
                destination = Allocate(w, target, "shell:::" + Native.RecycleBinId);
            }
            using var image = new Bitmap(256, 256, PixelFormat.Format32bppArgb);
            using (var source = DesktopIntegration.LoadArtwork())
            using (var g = Graphics.FromImage(image))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                DesktopIntegration.DrawArtwork(
                    g,
                    source,
                    new RectangleF(0, 0, 256, 256),
                    .985,
                    cfg.RecycleArtworkOffset,
                    cfg.RecycleArtworkRotation
                );
            }
            long id = w.View.Trigger(
                image,
                entry,
                w.Local(destination),
                true,
                Math.Clamp(
                    (int)Math.Round(76 * RecycleArtworkLayer.Scale(cfg.RecycleArtworkSize)),
                    16,
                    256
                )
            );
            var timing = w.View.Timing(id);
            w.Publish();
            var started = Environment.TickCount64;
            var timer = new System.Windows.Forms.Timer { Interval = 50 };
            bool landed = false;
            timer.Tick += (s, e) =>
            {
                try
                {
                    var elapsed = (Environment.TickCount64 - started) / 1000.0;
                    if (!EffectsActive || w.Disposed || !w.View.Playing)
                    {
                        timer.Dispose();
                        done(origin);
                        return;
                    }
                    if (!landed && elapsed >= timing.Arrival)
                    {
                        landed = true;
                        w.View.Land(id, w.Local(destination));
                        w.Publish();
                    }
                    if (elapsed >= timing.Duration)
                    {
                        timer.Dispose();
                        w.View.Complete(id);
                        w.Publish();
                        done(destination);
                    }
                }
                catch (Exception ex)
                {
                    timer.Dispose();
                    w.View.Complete(id);
                    done(origin);
                    Report("Recycle widget capture: " + ex.Message);
                }
            };
            timer.Start();
            Report("Absorbing: Recycle Bin widget (non-destructive).");
            return true;
        }
        catch (Exception ex)
        {
            Report("Recycle widget capture: " + ex.Message);
            return false;
        }
    }
}
