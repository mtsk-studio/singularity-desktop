using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm
{
    bool StartCapture(
        Wallpaper surface,
        Native.DesktopItem i,
        Point from,
        CaptureMode mode,
        Point desired,
        bool held,
        bool automatic
    )
    {
        if (
            surface.Disposed
            || !surface.Ready
            || !surface.Config.HoleEnabled
            || !surface.Config.CaptureEnabled
            || captures.Any(c => Slots.Same(c.Path, i.Path))
        )
            return false;
        var geometry = CaptureGeometry(surface);
        var chain = captureLoops.Begin(
            i.Path,
            i.Position,
            geometry,
            watch.Elapsed.TotalSeconds,
            automatic
        );
        if (chain == 0)
            return false;
        var footprint = CaptureFootprint(i, Native.Spacing());
        bool escape = automatic && chain >= 2 && mode != CaptureMode.Recycle;
        try
        {
            var target =
                mode == CaptureMode.Recycle ? from
                : mode == CaptureMode.VisualOnly
                && Slots.Free(i.Position, Occupied(i.Path), i.Path, Native.Spacing())
                    ? i.Position
                : AllocateIcon(
                    surface,
                    desired,
                    i.Path,
                    footprint,
                    escape ? 24 : 8,
                    escape,
                    automatic ? i.Position : null
                );
            if (escape)
            {
                desired = target;
                mode = CaptureMode.Random;
                Report("Repeat capture: selecting a different safe random slot for " + i.Name);
            }
            int slot = 0;
            while (captures.Any(c => c.Parking == IconRecovery.ParkingPoint(slot)))
                slot++;
            var identity = mode == CaptureMode.Recycle ? FileIdentity.Read(i.Path) : null;
            if (mode == CaptureMode.Recycle && identity == null)
                throw new IOException(
                    "Cannot verify the original file identity; recycling cancelled."
                );
            var started = watch.Elapsed.TotalSeconds;
            var c = new CaptureJob
            {
                Path = i.Path,
                Name = i.Name,
                Surface = surface,
                Identity = identity,
                Original = i.Position,
                IconOffset = new Point(i.Center.X - i.Position.X, i.Center.Y - i.Position.Y),
                Desired = desired,
                Target = target,
                Parking = IconRecovery.ParkingPoint(slot),
                Action = mode,
                Footprint = footprint,
                ChainCount = chain,
                Automatic = automatic,
                EscapeLoop = escape,
                AwaitDragEnd = held,
                Started = started,
                ParkDue = started + (held ? .095 : .015),
                Due = started + 5.5,
            };
            using var icon = Native.GetIcon(i.Path);
            captures.Add(c);
            PersistCaptures();
            c.EffectId = surface.View.Trigger(
                icon,
                surface.Local(from),
                surface.Local(
                    new Point(
                        target.X + i.Center.X - i.Position.X,
                        target.Y + i.Center.Y - i.Position.Y
                    )
                ),
                mode != CaptureMode.Recycle,
                i.IconSize
            );
            c.Started = watch.Elapsed.TotalSeconds;
            var timing = surface.View.Timing(c.EffectId);
            c.Arrival = c.Started + timing.Arrival;
            c.Due = c.Started + timing.Duration;
            Report((automatic ? "Clearing effect circle: " : "Absorbing: ") + i.Name);
            return true;
        }
        catch (Exception ex)
        {
            if (automatic)
                captureLoops.Block(i.Path, i.Position, geometry, watch.Elapsed.TotalSeconds);
            Report("Capture not started: " + i.Name + " | " + ex.Message);
            var failed = captures.Find(c => Slots.Same(c.Path, i.Path) && c.EffectId == 0);
            if (failed != null)
            {
                captures.Remove(failed);
                PersistCaptures();
            }
            return false;
        }
    }

    void ClearCircle(double now)
    {
        if (
            wallpaper == null
            || dot.Moving
            || radiusHandle.Moving
            || now < nextClearance
            || RecoveryBlocked()
        )
            return;
        nextClearance = now + .65;
        foreach (
            var w in Surfaces()
                .Where(w =>
                    w.Ready
                    && w.Config.HoleEnabled
                    && w.Config.CaptureEnabled
                    && (w.Config.Mode is CaptureMode.Eject or CaptureMode.Random)
                    && !w.View.Budget.Paused
                )
        )
        {
            var inside = iconPositions
                .Where(i =>
                    w.Bounds.Contains(i.Position)
                    && !OutsideFor(w, i.Position, CaptureFootprint(i, currentSpacing))
                    && !captures.Any(c => Slots.Same(c.Path, i.Path))
                    && !captureLoops.Suppressed(i.Path, i.Position, CaptureGeometry(w))
                )
                .ToArray();
            if (inside.Length == 0)
                continue;
            if (CaptureLayout.Check() != null)
                return;
            bool changed = false;
            foreach (var i in inside)
            {
                try
                {
                    var selected = w.Config.Mode;
                    var desired =
                        selected == CaptureMode.Random
                            ? RandomDestination(w, i.Position, i.Path)
                            : i.Position;
                    if (StartCapture(w, i, i.Center, selected, desired, false, true))
                        changed = true;
                }
                catch (Exception ex)
                {
                    Report("Automatic capture skipped: " + ex.Message);
                }
            }
            if (changed)
                w.Publish();
        }
    }

    bool BeginCapture(Point pos, bool held)
    {
        var w = gestureWallpaper;
        if (
            w == null
            || !w.Ready
            || !w.Config.HoleEnabled
            || candidates.Count == 0
            || !w.Config.CaptureEnabled
            || RecoveryBlocked()
        )
            return false;
        if (CaptureLayout.Check() is string reason)
        {
            cancelled = true;
            Report(reason);
            return false;
        }
        var batch = candidates
            .Where(i =>
                w.Bounds.Contains(i.Position) && !captures.Any(c => Slots.Same(c.Path, i.Path))
            )
            .ToArray();
        if (batch.Length == 0)
            return false;
        if (held && !Native.CancelDesktopDrag())
            return false;
        var spacing = Native.Spacing();
        var anchor = batch
            .OrderBy(i => Math.Abs(i.Position.X - origin.X) + Math.Abs(i.Position.Y - origin.Y))
            .First()
            .Position;
        bool started = false;
        foreach (var i in batch)
        {
            try
            {
                var mode = EffectiveAction(w.Config.Mode, i.Path);
                var desired =
                    mode == CaptureMode.Eject ? Slots.Mirror(w.WorkingArea, i.Position, spacing)
                    : mode == CaptureMode.Random ? RandomDestination(w, i.Position, i.Path)
                    : i.Position;
                started |= StartCapture(
                    w,
                    i,
                    new Point(pos.X + i.Position.X - anchor.X, pos.Y + i.Position.Y - anchor.Y),
                    mode,
                    desired,
                    held,
                    false
                );
            }
            catch (Exception ex)
            {
                Report("Capture not started: " + i.Name + " | " + ex.Message);
            }
        }
        if (started)
        {
            w.Publish();
            gestureConsumed = true;
            candidates.Clear();
        }
        return started;
    }
}
