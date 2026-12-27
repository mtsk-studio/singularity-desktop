namespace SingularityDesktop.Tests;

public class WallpaperConfirmationTests
{
    [Fact]
    public async Task WaitsForExplorerWithoutBlockingOrRewriting()
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int checks = 0;
        var confirmation = DesktopIntegration.ConfirmFallbackAsync(
            () => ++checks == 3,
            _ => ready.Task
        );
        Assert.False(confirmation.IsCompleted);
        Assert.Equal(0, checks);
        ready.SetResult();
        await confirmation;
        Assert.Equal(3, checks);
    }

    [Fact]
    public async Task NeverTreatsAnUnconfirmedWallpaperAsActive()
    {
        int elapsed = 0;
        await Assert.ThrowsAsync<IOException>(() =>
            DesktopIntegration.ConfirmFallbackAsync(
                () => false,
                ms =>
                {
                    elapsed += ms;
                    return Task.CompletedTask;
                }
            ));
        Assert.InRange(elapsed, 1000, 3000);
    }
}
