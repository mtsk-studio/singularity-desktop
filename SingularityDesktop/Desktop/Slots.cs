using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

static class Slots
{
    public static bool Same(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    // Treat each Shell icon as an occupied cell using Explorer's actual icon spacing.
    public static bool Free(
        Point p,
        IEnumerable<Native.DesktopItem> items,
        string path,
        Point spacing
    ) =>
        items.All(i =>
            Same(i.Path, path)
            || IconRecovery.IsParkingPosition(i.Position)
            || Math.Abs(i.Position.X - p.X) >= spacing.X - 5
            || Math.Abs(i.Position.Y - p.Y) >= spacing.Y - 5
        );

    public static Point ClampSlot(Rectangle area, Point p, Point spacing) =>
        new(
            Math.Clamp(p.X, area.Left, Math.Max(area.Left, area.Right - spacing.X)),
            Math.Clamp(p.Y, area.Top, Math.Max(area.Top, area.Bottom - spacing.Y))
        );

    public static Point Mirror(Rectangle area, Point origin, Point spacing) =>
        ClampSlot(
            area,
            new(
                area.Left + area.Right - spacing.X - origin.X,
                area.Top + area.Bottom - spacing.Y - origin.Y
            ),
            spacing
        );

    public static List<Point> Near(
        Rectangle area,
        Point desired,
        Point spacing,
        List<Native.DesktopItem> items,
        string path,
        HashSet<Point>? exclude = null
    )
    {
        int sx = Math.Max(48, spacing.X),
            sy = Math.Max(48, spacing.Y);
        if (!area.Contains(desired))
            desired = ClampSlot(area, desired, spacing);
        var candidates = new HashSet<Point>();
        candidates.Add(desired);
        var anchors = items
            .Where(i => !Same(i.Path, path) && area.Contains(i.Position))
            .OrderBy(i => Distance(i.Position, desired))
            .ToList();
        int ax = anchors.Count > 0 ? anchors[0].Position.X : area.Left + 12,
            ay = anchors.Count > 0 ? anchors[0].Position.Y : area.Top + 12;
        int mod(int x, int n) => ((x % n) + n) % n;
        int firstX = area.Left + mod(ax - area.Left, sx),
            firstY = area.Top + mod(ay - area.Top, sy);
        for (int x = firstX; x <= area.Right - 48; x += sx)
        for (int y = firstY; y <= area.Bottom - 64; y += sy)
            candidates.Add(ClampSlot(area, new(x, y), spacing));
        return candidates
            .Where(p => (exclude == null || !exclude.Contains(p)) && Free(p, items, path, spacing))
            .OrderBy(p => Distance(p, desired))
            .ThenBy(p => p.X)
            .ThenBy(p => p.Y)
            .ToList();
    }

    static long Distance(Point a, Point b) =>
        (long)(a.X - b.X) * (a.X - b.X) + (long)(a.Y - b.Y) * (a.Y - b.Y);

    public static List<Point> Candidates(
        Rectangle area,
        Point origin,
        Point spacing,
        List<Native.DesktopItem> items,
        string path,
        HashSet<Point>? exclude = null
    ) => Near(area, Mirror(area, origin, spacing), spacing, items, path, exclude);

    public static Point ChooseNear(Point desired, string path, HashSet<Point>? exclude = null)
    {
        var items = Native.Items();
        var spacing = Native.Spacing();
        var area = Screen.PrimaryScreen!.WorkingArea;
        var candidates = Near(area, desired, spacing, items, path, exclude);
        if (candidates.Count == 0)
            throw new InvalidOperationException("No free desktop icon slot.");
        return candidates[0];
    }

    public static Point Choose(Point origin, string path, HashSet<Point>? exclude = null) =>
        ChooseNear(
            Mirror(Screen.PrimaryScreen!.WorkingArea, origin, Native.Spacing()),
            path,
            exclude
        );

    public static Point Place(
        string path,
        Point desired,
        Point intended,
        Func<List<Native.DesktopItem>>? occupied = null,
        Func<Point, bool>? allowed = null,
        Rectangle? destinationArea = null
    )
    {
        var area = destinationArea ?? Screen.PrimaryScreen!.WorkingArea;
        var rejected = new HashSet<Point>();
        var dest = intended;
        var spacing = Native.Spacing();
        List<Native.DesktopItem> Inventory() => occupied?.Invoke() ?? Native.Items();
        Point Next() =>
            Near(area, desired, spacing, Inventory(), path, rejected)
                .First(p => allowed == null || allowed(p));
        for (int i = 0; i < 8; i++)
        {
            if ((allowed != null && !allowed(dest)) || !Free(dest, Inventory(), path, spacing))
                dest = Next();
            if (!Native.Position(path, dest))
                throw new InvalidOperationException("Explorer refused icon placement.");
            var items = Inventory();
            var actual = items.FirstOrDefault(x => Same(x.Path, path));
            if (
                actual != null
                && area.Contains(actual.Position)
                && Free(actual.Position, items, path, spacing)
                && (allowed == null || allowed(actual.Position))
            )
                return actual.Position;
            rejected.Add(dest);
            dest = Next();
        }
        throw new InvalidOperationException("No verified non-overlapping icon position.");
    }
}
