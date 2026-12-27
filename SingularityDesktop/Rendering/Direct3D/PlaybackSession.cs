using Vortice.MediaFoundation;

namespace SingularityDesktop;

// Each Media Foundation callback closes over its own session. A late notification
// from a retired player cannot change the new player's state during a view switch.
internal sealed class PlaybackSession
{
    volatile bool ready;
    volatile bool failed;
    long? lastTimestamp;
    double lastProgress;

    internal bool Ready => ready;
    internal bool Failed => failed;

    internal void Notify(MediaEngineEvent notification)
    {
        if (notification == MediaEngineEvent.CanPlay)
            ready = true;
        else if (notification is MediaEngineEvent.Error or MediaEngineEvent.Abort)
            failed = true;
    }

    // Progress and timeout checks run on the UI thread.
    internal void ResetDeadline(double now) => lastProgress = now;

    internal bool Observe(long timestamp, double now)
    {
        if (timestamp == long.MinValue || timestamp == lastTimestamp)
            return false;
        // A looping clip legitimately wraps to an earlier timestamp.
        lastTimestamp = timestamp;
        lastProgress = now;
        return true;
    }

    internal bool Stalled(double now) => now - lastProgress > 12;
}
