using Vortice.MediaFoundation;

namespace SingularityDesktop;

// Media Foundation can keep decoding into new surfaces during a long UI stall.
// Only the render thread may restart playback, replace the engine or dispose it.
internal sealed class VideoStallGuard : IDisposable
{
    const int DelayMs = 225;
    readonly Lock gate = new();
    readonly System.Threading.Timer timer;
    IMFMediaEngine? engine;
    bool suspended;
    long lastTick;

    public VideoStallGuard(IMFMediaEngine engine)
    {
        this.engine = engine;
        timer = new System.Threading.Timer(OnStall);
    }

    public bool Heartbeat()
    {
        lock (gate)
        {
            var now = Environment.TickCount64;
            if (lastTick == 0 || suspended)
                timer.Change(DelayMs, Timeout.Infinite);
            lastTick = now;
            var resume = suspended;
            suspended = false;
            return resume;
        }
    }

    void OnStall(object? state)
    {
        lock (gate)
        {
            if (engine == null || suspended)
                return;
            // Only reschedule at the deadline, not for every decoded frame.
            var remaining = DelayMs - (Environment.TickCount64 - lastTick);
            if (remaining > 0)
            {
                timer.Change((int)remaining, Timeout.Infinite);
                return;
            }
            lastTick = 0;
            try
            {
                suspended = engine.Pause().Success;
            }
            catch (Exception)
            {
                // Normal playback and decode error handling continue on the render thread.
            }
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            engine = null;
            timer.Dispose();
        }
    }
}
