using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm
{
    bool NeedsIconInventory() =>
        cfg.BlackHoleRecycleIcon && cfg.RecycleArtworkSize > 50
        || Surfaces().Any(w => w.Config.CaptureEnabled && w.Config.HoleEnabled);

    void RefreshIconPositions()
    {
        mouseTrace.SetDesktopList(Native.ListView());
        iconPositions = Native.Items(includeBounds: true);
        currentSpacing = Native.Spacing();
        nextSnapshot = watch.Elapsed.TotalSeconds + .65;
    }

    internal static Native.DesktopItem? HitIcon(
        IEnumerable<Native.DesktopItem> items,
        Point p,
        Point spacing
    )
    {
        // Use a conservative icon footprint for the rapid-selection fallback, never a whole empty grid cell.
        return items
            .Where(i =>
                (
                    i.Bounds.IsEmpty
                        ? new Rectangle(
                            i.Position.X - 4,
                            i.Position.Y - 4,
                            Math.Max(24, spacing.X - 22) + 8,
                            Math.Max(24, spacing.Y - 25) + 8
                        )
                        : i.Bounds
                ).Contains(p)
            )
            .OrderBy(i => Math.Abs(i.Center.X - p.X) + Math.Abs(i.Center.Y - p.Y))
            .FirstOrDefault();
    }

    void SelectCandidate(Point pos, bool force = false)
    {
        if (candidates.Count > 0 || cancelled || !originHit || !dragDistanceReached)
            return;
        if (!force && watch.Elapsed.TotalSeconds < nextSelect)
            return;
        nextSelect = watch.Elapsed.TotalSeconds + .025;
        var spacing = Native.Spacing();
        var selected = Native.Items(true);
        var prior = selected
            .Select(i => iconPositions.FirstOrDefault(x => Slots.Same(x.Path, i.Path)) ?? i)
            .Where(i => !captures.Any(c => Slots.Same(c.Path, i.Path)))
            .ToList();
        var hit = sourceAtDown ?? HitIcon(iconPositions, origin, spacing);
        if (hit != null && prior.Any(i => Slots.Same(i.Path, hit.Path)))
            candidates.AddRange(prior);
        else if (hit != null && !captures.Any(c => Slots.Same(c.Path, hit.Path)))
            candidates.Add(hit);
    }

    internal static CaptureMode EffectiveAction(CaptureMode requested, string key) =>
        requested == CaptureMode.Recycle && !Native.Eligible(key)
            ? CaptureMode.VisualOnly
            : requested;

    List<Native.DesktopItem> Occupied(string path) =>
        Native
            .Items()
            .Concat(
                captures
                    .Where(c => !Slots.Same(c.Path, path) && c.Action != CaptureMode.Recycle)
                    .Select(c => new Native.DesktopItem("reserved:" + c.Path, c.Target))
            )
            .Concat(
                captures
                    .Where(c => !Slots.Same(c.Path, path))
                    .Select(c => new Native.DesktopItem("original:" + c.Path, c.Original))
            )
            .ToList();

    // Explorer positions are top-left coordinates. Keep the icon footprint outside the circle, not merely its anchor.
    internal static bool OutsideCircle(
        Point pos,
        PointF center,
        int radius,
        int width = 48,
        int height = 48
    )
    {
        var x = Math.Clamp(center.X, pos.X, pos.X + width);
        var y = Math.Clamp(center.Y, pos.Y, pos.Y + height);
        double dx = x - center.X,
            dy = y - center.Y;
        return dx * dx + dy * dy > (radius + 4.0) * (radius + 4.0);
    }

    // Use the same translated, measured icon footprint for candidate slots,
    // post-placement validation and automatic capture. No anchor-only mismatch.
    internal static Rectangle CaptureFootprint(Native.DesktopItem item, Point spacing)
    {
        var estimated = new Rectangle(
            0,
            0,
            Math.Max(24, spacing.X - 16),
            Math.Max(24, spacing.Y - 14)
        );
        if (!item.IconBounds.IsEmpty)
        {
            var real = item.IconBounds;
            real.Offset(-item.Position.X, -item.Position.Y);
            estimated = Rectangle.Union(estimated, real);
        }
        if (!item.Bounds.IsEmpty)
        {
            var real = item.Bounds;
            real.Offset(-item.Position.X, -item.Position.Y);
            estimated = Rectangle.Union(estimated, real);
        }
        return estimated;
    }

    internal static bool OutsideFootprint(
        Point pos,
        PointF center,
        int radius,
        Rectangle footprint,
        int margin = 0
    ) =>
        OutsideCircle(
            new Point(pos.X + footprint.X, pos.Y + footprint.Y),
            center,
            radius + margin,
            footprint.Width,
            footprint.Height
        );

    string CaptureGeometry(Wallpaper w) =>
        $"{w.Device}:{w.Bounds}:{w.View.Center}:{w.View.Radius}:{currentSpacing}";

    bool OutsideFor(Wallpaper w, Point pos, Rectangle footprint, int margin = 0) =>
        OutsideFootprint(pos, w.Global(w.View.Center), w.View.Radius, footprint, margin);

    bool AllowedDestination(CaptureJob c, Point pos) =>
        c.Action == CaptureMode.VisualOnly && pos == c.Original
        || (!c.Automatic || pos != c.Original)
            && OutsideFor(c.Surface, pos, c.Footprint, c.EscapeLoop ? 24 : 8);

    Point AllocateIcon(
        Wallpaper w,
        Point desired,
        string path,
        Rectangle footprint,
        int margin = 8,
        bool random = false,
        Point? exclude = null
    )
    {
        var slots = Slots
            .Near(w.WorkingArea, desired, Native.Spacing(), Occupied(path), path)
            .Where(p =>
                OutsideFor(w, p, footprint, margin) && (!exclude.HasValue || p != exclude.Value)
            )
            .ToList();
        if (slots.Count == 0)
            throw new InvalidOperationException(
                "No free safe icon slot outside the effect circle."
            );
        return random ? slots[System.Random.Shared.Next(slots.Count)] : slots[0];
    }

    bool Outside(Wallpaper w, Point pos)
    {
        var spacing = currentSpacing;
        return OutsideCircle(
            pos,
            w.Global(w.View.Center),
            w.View.Radius,
            Math.Max(24, spacing.X - 16),
            Math.Max(24, spacing.Y - 14)
        );
    }

    Point Allocate(Wallpaper w, Point desired, string path)
    {
        var slots = Slots
            .Near(w.WorkingArea, desired, Native.Spacing(), Occupied(path), path)
            .Where(p => Outside(w, p))
            .ToList();
        if (slots.Count == 0)
            throw new InvalidOperationException(
                "No free desktop icon slot outside the effect circle."
            );
        return slots[0];
    }

    internal static Point RandomSlot(
        Rectangle area,
        Point original,
        Point spacing,
        List<Native.DesktopItem> occupied,
        string path,
        Func<Point, bool> outside
    )
    {
        var slots = Slots
            .Near(area, original, spacing, occupied, path)
            .Where(p => outside(p) && p != original)
            .ToList();
        if (slots.Count == 0)
            throw new InvalidOperationException("No random destination outside the effect radius.");
        return slots[System.Random.Shared.Next(slots.Count)];
    }

    Point RandomDestination(Wallpaper w, Point original, string path) =>
        RandomSlot(w.WorkingArea, original, Native.Spacing(), Occupied(path), path, p =>
            Outside(w, p)
        );
}
