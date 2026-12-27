namespace SingularityDesktop;

sealed partial class MainForm
{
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
                IconRecovery.Recover();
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
            IconRecovery.Recover(true);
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
