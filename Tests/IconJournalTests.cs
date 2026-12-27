namespace SingularityDesktop.Tests;

public class IconJournalTests
{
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
