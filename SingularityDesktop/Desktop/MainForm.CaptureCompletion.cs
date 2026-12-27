using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm
{
    void OnArrival(Wallpaper w, long id)
    {
        var c = captures.Find(v => v.Surface == w && v.EffectId == id);
        if (
            c != null
            && !c.Landed
            && c.Action != CaptureMode.Recycle
            && watch.Elapsed.TotalSeconds >= c.Arrival - .10
        )
            c.ArrivalReported = true;
    }

    void RevokeRecycleJobs()
    {
        foreach (var c in captures)
            if (!c.Landed && c.Action == CaptureMode.Recycle)
                c.ConsentRevoked = true;
    }

    void FinishCapture(CaptureJob c)
    {
        var w = c.Surface;
        if (w.Disposed)
            throw new InvalidOperationException("Capture display unavailable.");
        if (c.Action == CaptureMode.Recycle)
        {
            if (
                c.ConsentRevoked
                || !w.Config.HoleEnabled
                || !w.Config.CaptureEnabled
                || w.Config.Mode != CaptureMode.Recycle
                || c.Identity == null
                || FileIdentity.Read(c.Path) != c.Identity
            )
                throw new InvalidOperationException(
                    "Recycle authorization or file identity changed; restoring icon."
                );
            if (!Native.Recycle(c.Path, Handle))
                throw new InvalidOperationException("Recycle failed.");
            c.Landed = true;
            c.Parked = false;
            PersistCaptures();
            Report("Recycled: " + c.Name);
        }
        else
        {
            if (
                !AllowedDestination(c, c.Target)
                || !Slots.Free(c.Target, Occupied(c.Path), c.Path, Native.Spacing())
            )
                c.Target = AllocateIcon(
                    w,
                    c.Desired,
                    c.Path,
                    c.Footprint,
                    c.EscapeLoop ? 24 : 8,
                    c.EscapeLoop,
                    c.Automatic ? c.Original : null
                );
            var actual = Slots.Place(
                c.Path,
                c.Desired,
                c.Target,
                () => Occupied(c.Path),
                p => AllowedDestination(c, p),
                w.WorkingArea
            );
            var measured = Native
                .Items(includeBounds: true)
                .FirstOrDefault(i => Slots.Same(i.Path, c.Path));
            if (measured != null)
            {
                c.Footprint = CaptureFootprint(measured, Native.Spacing());
                if (!AllowedDestination(c, actual))
                {
                    var safe = AllocateIcon(w, actual, c.Path, c.Footprint, 24, true, actual);
                    actual = Slots.Place(
                        c.Path,
                        safe,
                        safe,
                        () => Occupied(c.Path),
                        p => OutsideFor(w, p, c.Footprint, 24),
                        w.WorkingArea
                    );
                }
            }
            c.Target = actual;
            var settled = Native
                .Items(includeBounds: true)
                .FirstOrDefault(i => Slots.Same(i.Path, c.Path));
            if (settled != null)
            {
                c.Target = actual = settled.Position;
                c.IconOffset = new Point(settled.Center.X - actual.X, settled.Center.Y - actual.Y);
            }
            captureLoops.Record(
                c.Path,
                actual,
                CaptureGeometry(w),
                watch.Elapsed.TotalSeconds,
                c.ChainCount
            );
            w.View.Land(
                c.EffectId,
                w.Local(new Point(actual.X + c.IconOffset.X, actual.Y + c.IconOffset.Y))
            );
            Report(
                (c.Action == CaptureMode.VisualOnly ? "Returned: " : "Ejected: ")
                    + c.Name
                    + " | Destination: "
                    + actual
            );
        }
    }

    void AdvanceCaptures(double now, bool released)
    {
        if (wallpaper == null || captures.Count == 0)
            return;
        bool changed = false;
        foreach (var c in captures.ToArray())
        {
            var w = c.Surface;
            try
            {
                if (
                    !c.Landed
                    && !c.RecoverOnly
                    && c.Action == CaptureMode.Recycle
                    && (
                        c.ConsentRevoked
                        || !w.Config.CaptureEnabled
                        || !w.Config.HoleEnabled
                        || w.Config.Mode != CaptureMode.Recycle
                    )
                )
                    throw new InvalidOperationException("Recycle permission withdrawn.");
                if (c.Landed)
                {
                    if (now >= c.Due)
                    {
                        captures.Remove(c);
                        w.View.Complete(c.EffectId);
                        changed = true;
                    }
                    continue;
                }
                if (c.RecoverOnly)
                {
                    if (!RecoveryRetryDue(c.RecoverOnly, now, c.Due))
                        continue;
                    try
                    {
                        if (!IconRecovery.RestoreIcon(c.Path, c.Original))
                            throw new InvalidOperationException("Recovery pending.");
                        captures.Remove(c);
                        PersistCaptures();
                        changed = true;
                    }
                    catch (Exception ex)
                    {
                        if (!captures.Contains(c))
                            captures.Add(c);
                        c.Due = now + 5;
                        Report("Recovery retained: " + ex.Message);
                    }
                    continue;
                }
                if (!Screen.AllScreens.Any(m => m.DeviceName == w.Device && m.Bounds == w.Bounds))
                    throw new InvalidOperationException("Capture monitor disconnected or changed.");
                if (!c.Parked && now >= c.ParkDue)
                {
                    if (c.AwaitDragEnd && Native.DesktopDragStillCaptured())
                    {
                        if (now - c.Started < .85)
                            continue;
                        throw new InvalidOperationException(
                            "Explorer drag cancellation not confirmed."
                        );
                    }
                    c.AwaitDragEnd = false;
                    if (!Native.Position(c.Path, c.Parking) || !IconRecovery.IsParked(c.Path, c.Parking))
                        throw new InvalidOperationException("Explorer could not hide icon.");
                    c.Parked = true;
                    Report("Icon hidden: " + c.Name);
                }
                if (c.Parked && released && !IconRecovery.IsParked(c.Path, c.Parking))
                {
                    if (!Native.Position(c.Path, c.Parking) || !IconRecovery.IsParked(c.Path, c.Parking))
                        throw new InvalidOperationException("Could not maintain hidden icon.");
                }
                if (
                    c.Parked
                    && c.Action != CaptureMode.Recycle
                    && c.Action != CaptureMode.VisualOnly
                    && !sliderDragging
                    && !sliders.Any(b => b.Dragging)
                    && now - lastSliderChange >= .18
                    && (
                        !c.Retargeted && now - c.Started >= 3.05
                        || !AllowedDestination(c, c.Target)
                        || now >= c.Arrival - .22 && now < c.Arrival - .15
                    )
                )
                {
                    c.Retargeted = true;
                    if (
                        !AllowedDestination(c, c.Target)
                        || !Slots.Free(c.Target, Occupied(c.Path), c.Path, Native.Spacing())
                    )
                    {
                        c.Target = AllocateIcon(
                            w,
                            c.Desired,
                            c.Path,
                            c.Footprint,
                            c.EscapeLoop ? 24 : 8,
                            c.EscapeLoop,
                            c.EscapeLoop ? c.Original : null
                        );
                        w.View.SetExit(
                            c.EffectId,
                            w.Local(
                                new Point(c.Target.X + c.IconOffset.X, c.Target.Y + c.IconOffset.Y)
                            )
                        );
                        changed = true;
                    }
                }
                if (
                    c.Parked
                    && c.Arrival < c.Due
                    && (c.ArrivalReported && now >= c.Arrival - .05 || now >= c.Arrival + .10)
                )
                {
                    FinishCapture(c);
                    c.Landed = true;
                    c.Parked = false;
                    PersistCaptures();
                    changed = true;
                    // Keep the visual event alive for the final dissipating trail, but never park the real icon again.
                }
                else if (c.Parked && now >= c.Due)
                {
                    FinishCapture(c);
                    captures.Remove(c);
                    w.View.Complete(c.EffectId);
                    PersistCaptures();
                    changed = true;
                }
            }
            catch (Exception ex)
            {
                Report("Capture failed: " + c.Name + " | " + ex.Message);
                if (c.Automatic)
                    captureLoops.Block(c.Path, c.Original, CaptureGeometry(w), now);
                try
                {
                    if (
                        !Native.Items().Any(i => Slots.Same(i.Path, c.Path))
                        || !IconRecovery.RestoreIcon(c.Path, c.Original)
                    )
                        throw new Exception("Restore failed.");
                    captures.Remove(c);
                    PersistCaptures();
                }
                catch (Exception recovery)
                {
                    if (!captures.Contains(c))
                        captures.Add(c);
                    Report("Recovery retained: " + recovery.Message);
                    c.RecoverOnly = true;
                    c.Due = now + 5;
                    w.View.Complete(c.EffectId);
                    changed = true;
                    continue;
                }
                w.View.Complete(c.EffectId);
                changed = true;
            }
        }
        if (changed)
            foreach (var w in Surfaces())
                w.Publish();
    }
}
