namespace SingularityDesktop;

internal static class IconRecovery
{
    internal static void Park(string path, Point target)
    {
        if (!Native.Position(path, target))
            throw new InvalidOperationException("Explorer could not find the icon to hide.");
        VerifyParking(path, target, Native.Items());
    }

    internal static void VerifyParking(
        string path,
        Point target,
        IEnumerable<Native.DesktopItem> items
    )
    {
        Point? observed = null;
        foreach (var item in items)
        {
            if (!Slots.Same(item.Path, path))
                continue;
            if (item.Position == target)
                return;
            observed = item.Position;
        }
        throw new InvalidOperationException(
            observed.HasValue
                ? $"Explorer could not hide icon. Requested {target}, observed {observed.Value}."
                : "Explorer stopped listing the icon after the move."
        );
    }

    internal static bool IsParked(string path, Point p) =>
        Native.Items().Any(i => Slots.Same(i.Path, path) && i.Position == p);

    internal static bool IsParkingPosition(Point p) =>
        p.X <= -4000 && p.Y <= -4000 && !SystemInformation.VirtualScreen.Contains(p);

    internal static Point ParkingPoint(int slot)
    {
        var area = SystemInformation.VirtualScreen;
        return new(
            Math.Min(-5000, area.Left - 5000) - slot * 128,
            Math.Min(-5000, area.Top - 5000)
        );
    }

    internal static bool IsParked(string path) =>
        Native.Items().Any(i => Slots.Same(i.Path, path) && IsParkingPosition(i.Position));

    internal static bool RestoreIconAt(
        string path,
        Point original,
        Rectangle area,
        Point spacing,
        Func<List<Native.DesktopItem>> inventory,
        Func<string, Point, bool> position
    )
    {
        var rejected = new HashSet<Point>();
        var desired = Slots.ClampSlot(area, original, spacing);
        for (int i = 0; i < 8; i++)
        {
            var items = inventory();
            if (!items.Any(x => Slots.Same(x.Path, path)))
                return false;
            var options = Slots.Near(area, desired, spacing, items, path, rejected);
            if (options.Count == 0)
                return false;
            var destination = options[0];
            if (!position(path, destination))
                return false;
            items = inventory();
            var actual = items.FirstOrDefault(x => Slots.Same(x.Path, path));
            if (
                actual != null
                && area.Contains(actual.Position)
                && !IsParkingPosition(actual.Position)
                && Slots.Free(actual.Position, items, path, spacing)
            )
                return true;
            rejected.Add(destination);
            if (actual != null)
                rejected.Add(actual.Position);
        }
        return false;
    }

    internal static bool RestoreIcon(string path, Point original)
    {
        var area = Screen
            .AllScreens.FirstOrDefault(s => s.WorkingArea.Contains(original))
            ?.WorkingArea
            ?? Screen.PrimaryScreen!.WorkingArea;
        return RestoreIconAt(
            path,
            original,
            area,
            Native.Spacing(),
            () => Native.Items(),
            Native.Position
        );
    }

    internal static List<string> RecoverRecords(
        List<ParkRecord> records,
        Func<ParkRecord, bool> recover,
        Action<List<ParkRecord>> persist
    )
    {
        var unresolved = new List<string>();
        foreach (var r in records.ToArray())
        {
            try
            {
                if (!recover(r))
                {
                    unresolved.Add(r.Path);
                    continue;
                }
            }
            catch
            {
                unresolved.Add(r.Path);
                continue;
            }
            records.Remove(r);
            persist(records);
        }
        return unresolved;
    }

    internal static void Recover(bool force = false)
    {
        var journal = IconJournal.Current;
        var records = journal.Read();
        var unresolved = RecoverRecords(
            records,
            r =>
            {
                var item = Native.Items().FirstOrDefault(i => Slots.Same(i.Path, r.Path));
                if (item == null)
                    return false;
                var area = Screen
                    .AllScreens.FirstOrDefault(s => s.WorkingArea.Contains(item.Position))
                    ?.WorkingArea;
                bool needsRestore =
                    force
                    || item.Position == new Point(r.ParkX, r.ParkY)
                    || IsParkingPosition(item.Position)
                    || area == null
                    || !Slots.Free(item.Position, Native.Items(), r.Path, Native.Spacing());
                return !needsRestore || RestoreIcon(r.Path, new Point(r.X, r.Y));
            },
            journal.Save
        );
        if (unresolved.Count > 0)
            throw new InvalidOperationException(
                $"{unresolved.Count} desktop recovery item(s) unavailable; unresolved journal retained."
            );
    }
}
