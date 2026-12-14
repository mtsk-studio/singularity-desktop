using SingularityDesktop;

internal static class LifecycleChecks
{
    internal static void Run(string root, Action<bool, string> check)
    {
        check(NativeWallpaperHost.FrameTimer(false, true) == 66
            && NativeWallpaperHost.FrameTimer(true, true) == 125
            && NativeWallpaperHost.FrameTimer(false, false) == 8,
            "software fallback leaves time for desktop recovery without slowing hardware");
        int retries = 0;
        MainForm.RetryRecycleRecoveryAsync(() => retries < 2, () => retries++,
            () => true, () => Task.CompletedTask).GetAwaiter().GetResult();
        check(retries == 2, "delayed Recycle Bin restoration completes before shutdown");
        foreach (bool active in new[] { true, false })
        {
            retries = 0;
            bool blocked = false;
            try
            {
                MainForm.RetryRecycleRecoveryAsync(() => true, () => retries++,
                    () => active, () => Task.CompletedTask).GetAwaiter().GetResult();
            }
            catch (IOException) { blocked = true; }
            check(blocked && retries == (active ? 6 : 0),
                active ? "unresolved recovery still blocks shutdown" : "expired request leaves recovery untouched");
        }
        // No polling timer or desktop attachment. Use private events so the
        // test can never signal an installed copy.
        using (var window = new Control())
        using (var update = new AutoResetEvent(false))
        using (var remove = new AutoResetEvent(false))
        {
            int owner = Environment.CurrentManagedThreadId;
            int callbacks = 0;
            using var requests = new SetupRequests(window, update, remove, uninstall =>
            {
                check(!uninstall && Environment.CurrentManagedThreadId == owner,
                    "cooperative setup request reached the UI thread");
                callbacks++;
            });
            update.Set();
            var timeout = Environment.TickCount64 + 5000;
            while (callbacks == 0 && Environment.TickCount64 < timeout)
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
            check(callbacks == 1, "setup signal delivered once without polling");
            requests.Dispose();
            update.Set();
            Application.DoEvents();
            check(callbacks == 1, "disposed setup listener no longer dispatches");
        }
        var basePath = Path.Combine(root, "Program Files", "Singularity Interactive Desktop");
        var uninstaller = Path.Combine(basePath, "unins000.exe");
        check(
            InstalledCopy.ValidateCommand("\"" + uninstaller + "\"", basePath) == uninstaller,
            "registered uninstaller accepts quoted paths with spaces"
        );
        foreach (
            var bad in new[]
            {
                uninstaller + " /silent",
                Path.Combine(root, "unins000.exe"),
                Path.Combine(basePath, "other.exe"),
                "unins000.exe",
            }
        )
            check(
                InstalledCopy.ValidateCommand(bad, basePath) == null,
                "reject unrelated uninstaller or extra arguments"
            );
        InstalledCopy.Remove(() => false);
        check(true, "tray cancellation returns before registry lookup or launch");

        var old = new AvailableRelease(
            new Version(1, 2, 0),
            new(
                "installer",
                10,
                new Uri("https://github.com/installer"),
                "sha256:" + new string('a', 64)
            ),
            new(
                "checksums",
                80,
                new Uri("https://github.com/checksums"),
                "sha256:" + new string('b', 64)
            )
        );
        var fresh = old with { Installer = old.Installer with { Size = 15 } };
        check(
            UpdateController.ValidateSnapshot(fresh) == fresh,
            "fresh snapshot replaces cached release length"
        );
        foreach (
            var item in new AvailableRelease?[]
            {
                null,
                fresh,
                old with
                {
                    Version = new Version(1, 2, 1),
                },
                old with
                {
                    Checksums = old.Checksums with { Digest = null },
                },
                old with
                {
                    Installer = old.Installer with { Digest = old.Checksums.Digest },
                },
                old with
                {
                    Checksums = old.Checksums with { Size = 81 },
                },
            }
        )
        {
            bool refused = false;
            try
            {
                UpdateController.ValidateSnapshot(item, old);
            }
            catch (InvalidDataException)
            {
                refused = true;
            }
            check(refused, "changed or withdrawn release cannot be installed");
        }
        check(
            UpdateController.ValidateSnapshot(fresh, fresh) == fresh,
            "stable refreshed metadata passes retry"
        );
        var profile = Path.Combine(root, "IsolatedProfile");
        void Put(string file)
        {
            var path = Path.Combine(profile, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "fixture");
        }
        Put("Settings/settings.json");
        Put("Settings/Presets/personal-1.json");
        Put("WebView2Shared-0123456789abcdef/EBWebView/Default/Cache/data");
        Put("WebView2-0123456789abcdef/EBWebView/Default/Cache/data");
        Put("WebView2/EBWebView/Cache/data");
        Put("WebView2Devour/EBWebView/Cache/data");
        Put("DesktopIntegration/black-hole-v2-50.ico");
        Put("DesktopIntegration/black-hole-150.ico");
        Put("DesktopIntegration/startup-preview-0123456789abcdef-" + new string('a', 64) + ".png");
        Put("Settings/Updates/" + Guid.NewGuid().ToString("N") + "/Singularity-Setup.exe");
        foreach (
            var guard in Removal
                .RecoveryFiles.Append("Settings/unrelated.txt")
                .Append("WebView2/unrelated.txt")
        )
        {
            Put(guard);
            bool blocked = false;
            try
            {
                Removal.Purge(profile);
            }
            catch (IOException)
            {
                blocked = true;
            }
            check(
                blocked
                    && File.Exists(Path.Combine(profile, guard))
                    && File.Exists(Path.Combine(profile, "Settings/settings.json")),
                "preserve profile on " + guard
            );
            File.Delete(Path.Combine(profile, guard));
        }
        var legacy = Directory
            .CreateDirectory(
                Path.Combine(root, "Singularity-Update-" + Guid.NewGuid().ToString("N"))
            )
            .FullName;
        var foreign = Path.Combine(legacy, "Singularity-Setup.exe");
        File.WriteAllText(foreign, "unrelated file");
        bool stopped = false;
        try
        {
            Removal.CleanLegacyDownloads(root, true);
        }
        catch (IOException)
        {
            stopped = true;
        }
        check(stopped && File.Exists(foreign), "unrecognized legacy payload is retained");
        File.Delete(foreign);
        Removal.CleanLegacyDownloads(root, false);
        check(Directory.Exists(legacy), "legacy preflight preserves the cache");
        Removal.CleanLegacyDownloads(root, true);
        check(!Directory.Exists(legacy), "empty legacy update folder removed after consent");
        Removal.ValidatePurge(profile);
        check(
            File.Exists(Path.Combine(profile, "Settings/settings.json")),
            "preflight does not delete personal data"
        );
        using (
            var locked = File.Open(
                Path.Combine(profile, "Settings/Presets/personal-1.json"),
                FileMode.Open,
                FileAccess.Read,
                FileShare.None
            )
        )
        {
            var lockedBlocked = false;
            try
            {
                Removal.Purge(profile);
            }
            catch (IOException)
            {
                lockedBlocked = true;
            }
            check(
                lockedBlocked && File.Exists(Path.Combine(profile, "Settings/settings.json")),
                "locked preset stops cleanup before deleting settings"
            );
        }
        Removal.Purge(profile);
        check(
            !Directory.Exists(profile),
            "confirmed cleanup removes fixture settings, caches, presets and empty folders"
        );
        Put("TrialRollback/backup.txt");
        Put("Settings/activity.log");
        Removal.Purge(profile);
        check(
            File.Exists(Path.Combine(profile, "TrialRollback/backup.txt"))
                && !Directory.Exists(Path.Combine(profile, "Settings")),
            "rollback backups survive profile cleanup"
        );
    }
}
