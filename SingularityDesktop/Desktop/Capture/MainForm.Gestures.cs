using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm
{
    internal static bool SegmentEntry(Point a, Point b, PointF c, float r, out Point hit)
    {
        hit = b;
        double dx = b.X - a.X,
            dy = b.Y - a.Y,
            ox = a.X - c.X,
            oy = a.Y - c.Y,
            A = dx * dx + dy * dy,
            B = 2 * (ox * dx + oy * dy),
            C = ox * ox + oy * oy - r * r;
        if (C <= 0)
        {
            hit = a;
            return true;
        }
        if (A < .001)
            return false;
        double d = B * B - 4 * A * C;
        if (d < 0)
            return false;
        double t = (-B - Math.Sqrt(d)) / (2 * A);
        if (t < 0 || t > 1)
            return false;
        hit = new((int)Math.Round(a.X + t * dx), (int)Math.Round(a.Y + t * dy));
        return true;
    }

    void StartGesture(Point pos, bool desktop)
    {
        Reset();
        origin = lastPoint = pos;
        gestureWallpaper = SurfaceAt(pos);
        startedOnDesktop =
            desktop
            && gestureWallpaper?.Config.CaptureEnabled == true
            && gestureWallpaper.Config.HoleEnabled
            && gestureWallpaper.Ready;
        action = gestureWallpaper?.Config.Mode ?? CaptureMode.VisualOnly;
        if (!startedOnDesktop)
            return;
        if (iconPositions.Count == 0)
            RefreshIconPositions();
        var spacing = Native.Spacing();
        sourceAtDown = HitIcon(iconPositions, pos, spacing);
        var exact = Native.DesktopIconHit(pos, out var key);
        if (exact == true && key != null)
        {
            sourceAtDown = iconPositions.FirstOrDefault(i => Slots.Same(i.Path, key))
                ?? Native.Items(includeBounds: true).FirstOrDefault(i => Slots.Same(i.Path, key));
        }
        // If a whole fast gesture is already queued, Explorer may have moved the item at release.
        // Only use the conservative cached icon footprint in that case, not empty grid cells.
        if (sourceAtDown == null && key == null)
        {
            RefreshIconPositions();
            sourceAtDown = HitIcon(iconPositions, pos, spacing);
        }
        originHit =
            sourceAtDown != null
            && (
                exact != false
                || (
                    (Native.GetAsyncKeyState(1) & 0x8000) == 0
                    && !sourceAtDown.Bounds.IsEmpty
                    && sourceAtDown.Bounds.Contains(pos)
                    && action != CaptureMode.Recycle
                )
            );
    }

    void TraceGesture(Point pos)
    {
        var w = gestureWallpaper;
        if (!startedOnDesktop || !originHit || gestureConsumed || cancelled || w == null)
            return;
        if ((Native.GetAsyncKeyState(27) & 0x8000) != 0)
        {
            cancelled = true;
            return;
        }
        bool crossed = SegmentEntry(
            w.Local(lastPoint),
            w.Local(pos),
            w.View.Center,
            w.View.Radius,
            out var entry
        );
        lastPoint = pos;
        dragDistanceReached |= Math.Abs(pos.X - origin.X) + Math.Abs(pos.Y - origin.Y) > 5;
        if (crossed && dragDistanceReached && firstEntry == null)
            firstEntry = w.Global(entry);
    }

    void TryGesture(Point pos, bool held, bool force)
    {
        var w = gestureWallpaper;
        if (
            !startedOnDesktop
            || !originHit
            || gestureConsumed
            || cancelled
            || w == null
            || !firstEntry.HasValue
        )
            return;
        SelectCandidate(pos, force || firstEntry.HasValue);
        if (candidates.Count == 0)
            return;
        // A fast path may already be beyond the circle; the captured intersection remains authoritative.
        // Desktop origin plus a desktop-visible crossing excludes drags over unrelated app windows.
        if (!Native.DesktopForeground() && !Native.DesktopPoint(firstEntry.Value))
            return;
        if (!held && !Native.DesktopPoint(pos) && !Native.DesktopForeground())
            return;
        BeginCapture(w.View.Within(w.Local(pos)) ? pos : firstEntry.Value, held);
    }

    bool CaptureEnabledOnAnyDisplay()
    {
        if (wallpaper?.Config is { CaptureEnabled: true, HoleEnabled: true })
            return true;
        foreach (var w in secondary.Values)
            if (w.Config is { CaptureEnabled: true, HoleEnabled: true })
                return true;
        return false;
    }

    void TrackDrag()
    {
        bool down = (Native.GetAsyncKeyState(1) & 0x8000) != 0;
        Point pos = Cursor.Position;
        double now = watch.Elapsed.TotalSeconds;
        var samples = mouseTrace.Drain(out bool lost);
        foreach (var sample in samples)
            if (sample.Message == 0x201)
                devour?.RockDepthClick(sample.Position);
        if (!down && !wasDown)
            RetryPendingRecovery(Environment.TickCount64);
        if (wallpaper == null)
        {
            Reset();
            wasDown = down;
            return;
        }
        AdvanceCaptures(now, !down && wasDown);
        ServiceDevourRequest();
        if (!CaptureEnabledOnAnyDisplay() && !recycleLayer.Dragging)
        {
            if (now >= nextSnapshot && !down && NeedsIconInventory())
                RefreshIconPositions();
            if (wasDown || gestureWallpaper != null)
                Reset();
            wasDown = down;
            return;
        }
        if (
            devour?.Busy == true
            || devourQueued
            || sliderDragging
            || sliders.Any(b => b.Dragging)
            || now - lastSliderChange < .18
            || dot.Moving
            || radiusHandle.Moving
        )
        {
            Reset();
            wasDown = down;
            return;
        }
        if (lost)
        {
            Reset();
            Report("Mouse trace overflow; gesture safely discarded.");
        }
        if (!down && !wasDown && samples.Count == 0 && now >= nextSnapshot)
        {
            if (NeedsIconInventory())
            {
                RefreshIconPositions();
                ClearCircle(now);
            }
            else
                nextSnapshot = now + .65;
        }
        if (mouseTrace.Ready && !lost)
        {
            foreach (var sample in samples)
            {
                if (sample.Message == 0x201)
                {
                    StartGesture(sample.Position, sample.DesktopStart);
                    wasDown = true;
                }
                else if (sample.Message == 0x200)
                {
                    if (wasDown)
                        TraceGesture(sample.Position);
                }
                else if (sample.Message == 0x202)
                {
                    if (wasDown)
                    {
                        TraceGesture(sample.Position);
                        TryGesture(sample.Position, false, true);
                    }
                    Reset();
                    wasDown = false;
                    nextSnapshot = 0;
                    nextClearance = 0;
                }
            }
            if (down && wasDown)
            {
                TraceGesture(pos);
                TryGesture(pos, true, false);
            }
            // If a hook was installed mid-gesture, fall back to polling only for that transition.
            if (down && !wasDown)
            {
                StartGesture(pos, Native.DesktopPoint(pos));
                wasDown = true;
            }
            if (!down && wasDown)
            {
                TraceGesture(pos);
                TryGesture(pos, false, true);
                Reset();
                wasDown = false;
                nextSnapshot = 0;
                nextClearance = 0;
            }
        }
        else
        {
            if (down && !wasDown)
                StartGesture(pos, Native.DesktopPoint(pos));
            if (down || wasDown)
            {
                TraceGesture(pos);
                TryGesture(pos, down, !down);
            }
            if (!down && wasDown)
            {
                Reset();
                nextSnapshot = 0;
                nextClearance = 0;
            }
            wasDown = down;
        }
    }
}
