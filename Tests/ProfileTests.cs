namespace SingularityDesktop.Tests;

public class ProfileTests : IDisposable
{
    readonly DirectoryInfo root = Directory.CreateTempSubdirectory("SingularityTests-");
    string Settings => Path.Combine(root.FullName, "Settings", "settings.json");

    string Put(string relative, string contents)
    {
        var path = Path.Combine(root.FullName, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents);
        return path;
    }

    public void Dispose()
    {
        if (Directory.Exists(root.FullName))
            Directory.Delete(root.FullName, recursive: true);
    }

    [Fact]
    public void MigratesOldAudioAndCloseSpeedKeepingOriginal()
    {
        const string old = """{"Version":13,"SoundVolume":27,"WindowCloseSpeed":50}""";
        Put("Settings/settings.json", old);
        var migrated = Config.LoadSettings(Settings);
        Assert.Equal(Config.CurrentVersion, migrated.Version);
        Assert.Equal(27, migrated.IconSoundVolume);
        Assert.Equal(125, migrated.WindowCloseSpeed);
        var backup = Settings + ".before-v" + Config.CurrentVersion;
        Assert.Equal(old, File.ReadAllText(backup));
        File.WriteAllText(Settings, """{"Version":12}""");
        Config.LoadSettings(Settings);
        Assert.Equal(old, File.ReadAllText(backup));
    }

    [Fact]
    public void PreservesCorruptionAndRecoversMissingOrBrokenPrimary()
    {
        Put("Settings/settings.json.last-good", """{"SoundVolume":31}""");
        Assert.Equal(31, Config.LoadSettings(Settings).SoundVolume);
        Put("Settings/settings.json", "{broken");
        Assert.Equal(31, Config.LoadSettings(Settings).SoundVolume);
        var preserved = Assert.Single(Directory.GetFiles(
            Path.GetDirectoryName(Settings)!, "settings.json.corrupt-*"));
        Assert.Equal("{broken", File.ReadAllText(preserved));
        File.WriteAllText(Settings + ".last-good", "null");
        Assert.False(Config.LoadSettings(Settings).BlackHoleRecycleIcon);
    }

    [Theory]
    [InlineData("")]
    [InlineData(".last-good")]
    public void RefusesFutureSettingsWithoutOverwriting(string suffix)
    {
        const string future = """{"Version":99999}""";
        var path = Put("Settings/settings.json" + suffix, future);
        Assert.Throws<NotSupportedException>(() => Config.LoadSettings(Settings));
        Assert.Equal(future, File.ReadAllText(path));
    }

    [Theory]
    [InlineData("Settings/export.json")]
    [InlineData("Settings/parked-icon.json")]
    [InlineData("DesktopIntegration/wallpaper-original.json")]
    [InlineData("DesktopIntegration/fallback-personal.png")]
    [InlineData("Settings/Updates/custom/Singularity-Setup.exe")]
    [InlineData("WebView2/notes.txt")]
    public void UnsafePurgeLeavesAllFilesIntact(string relative)
    {
        Put("Settings/settings.json", "{}");
        var extra = Put(relative, "keep");
        Assert.Throws<IOException>(() => Removal.Purge(root.FullName));
        Assert.Equal("keep", File.ReadAllText(extra));
        Assert.True(File.Exists(Settings));
    }

    [Fact]
    public void WallpaperCleanupOnlyRemovesUnprotectedGeneratedImages()
    {
        string folder = Path.Combine(root.FullName, "DesktopIntegration");
        string personal = Put("DesktopIntegration/fallback-personal.png", "keep");
        string invalid = Put($"DesktopIntegration/fallback-{new string('z', 32)}.png", "keep");
        string active = Put($"DesktopIntegration/fallback-{Guid.NewGuid():N}.png", "active");
        string obsolete = Put($"DesktopIntegration/fallback-{Guid.NewGuid():N}.png", "obsolete");
        Assert.False(DesktopIntegration.IsGeneratedFallback(folder, personal));
        Assert.False(DesktopIntegration.IsGeneratedFallback(folder, invalid));
        Assert.False(DesktopIntegration.IsGeneratedFallback(folder, null));
        Assert.False(DesktopIntegration.IsGeneratedFallback(root.FullName, active));

        // Keep the active path even when the journal uses a different slash and case.
        DesktopIntegration.CleanFallbacks(folder, [active.ToUpperInvariant(), null, ""]);
        Assert.Equal("keep", File.ReadAllText(personal));
        Assert.Equal("keep", File.ReadAllText(invalid));
        Assert.Equal("active", File.ReadAllText(active));
        Assert.False(File.Exists(obsolete));
    }

    [Fact]
    public void DryRunKeepsFilesAndPurgePreservesRollback()
    {
        Put("Settings/settings.json", "{}");
        var snapshot = Put("TrialRollback/backup.txt", "keep");
        var cache = Put("WebView2/EBWebView/Cache/block", "cache");
        Removal.ValidatePurge(root.FullName);
        Assert.True(File.Exists(Settings));
        Removal.Purge(root.FullName);
        Assert.False(File.Exists(Settings));
        Assert.False(File.Exists(cache));
        Assert.Equal("keep", File.ReadAllText(snapshot));
    }

    [Fact]
    public void LeavesUnverifiedLegacyInstaller()
    {
        var path = Put($"Singularity-Update-{Guid.NewGuid():N}/Singularity-Setup.exe", "unknown");
        Assert.Throws<IOException>(() => Removal.CleanLegacyDownloads(root.FullName, true));
        Assert.True(File.Exists(path));
    }
}
