namespace SingularityDesktop;

sealed partial class MainForm
{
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

    static bool RestoreIcon(string path, Point original)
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

    bool RecoveryBlocked()
    {
        return captures.Any(c => c.RecoverOnly) || (captures.Count == 0 && IconJournal.Current.Exists);
    }

    void RetryPendingRecovery(long now)
    {
        if (now < nextRecovery || captures.Count != 0)
            return;
        nextRecovery = now + 5000;
        try
        {
            if (IconJournal.Current.Exists)
            {
                Recover();
                Report("Pending desktop recovery completed.");
            }
            if (
                Native.ListView() != IntPtr.Zero
                && File.Exists(Path.Combine(Program.DataRoot, "recycle-widget-lease.json"))
            )
                RecycleVisibilityLease.RestoreStale();
        }
        catch (Exception ex)
        {
            Report("Recovery pending: " + ex.Message);
        }
    }

    internal static bool RecoveryRetryDue(bool recoverOnly, double now, double due) =>
        recoverOnly && now >= due;

    void PersistCaptures() =>
        IconJournal.Current.Save(
            captures
                .Where(c => !c.Landed)
                .Select(c => new ParkRecord(
                    c.Path,
                    c.Original.X,
                    c.Original.Y,
                    c.Parking.X,
                    c.Parking.Y
                ))
                .ToList()
        );

    void Reset()
    {
        gestureWallpaper?.SetGravity(Cursor.Position, 0);
        gestureWallpaper = null;
        originHit = false;
        dragDistanceReached = false;
        sourceAtDown = null;
        candidates.Clear();
        startedOnDesktop = false;
        cancelled = false;
        gestureConsumed = false;
        nextSelect = 0;
        firstEntry = null;
    }

    void AbortCapture()
    {
        try
        {
            Recover(true);
        }
        catch (Exception ex)
        {
            Report("Recovery: " + ex.Message);
        }
        captures.Clear();
        foreach (var w in Surfaces())
        {
            w.View.Cancel();
            w.Publish();
        }
        Reset();
    }
}
