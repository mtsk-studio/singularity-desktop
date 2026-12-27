using Vortice.MediaFoundation;

namespace SingularityDesktop.Tests;

public class PlaybackSessionTests
{
    [Fact]
    public void OldViewCallbacksCannotArmOrFailNewVideo()
    {
        var old = new PlaybackSession();
        var next = new PlaybackSession();
        old.Notify(MediaEngineEvent.CanPlay);
        old.Notify(MediaEngineEvent.Abort);
        Assert.True(old.Ready);
        Assert.True(old.Failed);
        Assert.False(next.Ready);
        Assert.False(next.Failed);
        next.Notify(MediaEngineEvent.CanPlay);
        Assert.True(next.Ready);
    }

    [Fact]
    public void RepeatedOrMissingFramesCannotHideAStall()
    {
        var session = new PlaybackSession();
        session.ResetDeadline(100);
        Assert.True(session.Observe(42, 101));
        Assert.False(session.Observe(42, 111));
        Assert.False(session.Observe(long.MinValue, 112));
        Assert.False(session.Stalled(113));
        Assert.True(session.Stalled(113.01));
    }

    [Fact]
    public void ResumeAndLoopingClipResetTheDeadline()
    {
        var session = new PlaybackSession();
        Assert.True(session.Observe(100, 1));
        session.ResetDeadline(1000);
        Assert.False(session.Stalled(1001));
        Assert.True(session.Observe(0, 1005));
        Assert.False(session.Stalled(1016));
        Assert.True(session.Stalled(1018));
    }
}
