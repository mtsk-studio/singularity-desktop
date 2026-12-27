namespace SingularityDesktop.Tests;

public class IconJournalTests
{
    [Theory]
    [InlineData(1, 0x20, null)]
    [InlineData(1, 0x24, "Align icons to grid")]
    [InlineData(1, 0x21, "Auto arrange icons")]
    [InlineData(0, 0x20, "Auto arrange icons")]
    [InlineData(-1, 0x20, "Cannot verify")]
    public void CaptureRequiresVerifiedFreePlacement(int result, int flags, string? message)
    {
        var reason = CaptureLayout.BlockReason(result, (uint)flags);
        if (message == null)
            Assert.Null(reason);
        else
            Assert.Contains(message, reason);
    }

    [Fact]
    public void ParkingRequiresTheRightIconAtTheExactRequestedPosition()
    {
        var target = new System.Drawing.Point(-5000, -5000);
        var icon = new Native.DesktopItem("fixture.txt", target);
        IconRecovery.VerifyParking(icon.Path, target, [icon]);
        var other = icon with { Path = "other.txt" };
        var missing = Assert.Throws<InvalidOperationException>(
            () => IconRecovery.VerifyParking(icon.Path, target, [other])
        );
        Assert.Contains("stopped listing", missing.Message);
        var moved = icon with { Position = new System.Drawing.Point(-4999, -5000) };
        var mismatch = Assert.Throws<InvalidOperationException>(
            () => IconRecovery.VerifyParking(icon.Path, target, [other, moved])
        );
        Assert.Contains(target.ToString(), mismatch.Message);
        Assert.Contains(moved.Position.ToString(), mismatch.Message);
        Assert.DoesNotContain(icon.Path, mismatch.Message);
    }

    [Fact]
    public void PersistsEachSuccessAndRetainsMissingAndFailedRestores()
    {
        List<ParkRecord> records = [
            new("missing", 1, 2), new("ready", 3, 4),
            new("failed", 5, 6), new("last", 7, 8)
        ];
        var snapshots = new List<string[]>();
        var pending = IconRecovery.RecoverRecords(
            records,
            r => r.Path switch
            {
                "missing" => false,
                "failed" => throw new IOException(),
                _ => true
            },
            remaining => snapshots.Add(remaining.Select(r => r.Path).ToArray())
        );
        Assert.Equal(new[] { "missing", "failed" }, pending);
        Assert.Equal(2, snapshots.Count);
        Assert.Equal(new[] { "missing", "failed", "last" }, snapshots[0]);
        Assert.Equal(pending, snapshots[1]);
    }

    [Fact]
    public void ReadsLegacyRecordAndDurablyReplacesPendingIcons()
    {
        var root = Directory.CreateTempSubdirectory("SingularityJournal-");
        try
        {
            var path = Path.Combine(root.FullName, "parked-icon.json");
            var journal = new IconJournal(path);
            Assert.Empty(journal.Read());
            File.WriteAllText(path, """{"Path":"first","X":12,"Y":34}""");
            var first = Assert.Single(journal.Read());
            Assert.Equal(new ParkRecord("first", 12, 34, -5000, -5000), first);
            var second = new ParkRecord("second", 45, 67, -5128, -5000);
            journal.Save([first, second]);
            Assert.Equal(new[] { first, second }, journal.Read());
            journal.Save([second]);
            Assert.Equal(second, Assert.Single(journal.Read()));
            Assert.False(File.Exists(path + ".tmp"));
            journal.Save([]);
            Assert.False(journal.Exists);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
