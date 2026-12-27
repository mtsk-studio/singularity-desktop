using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SingularityDesktop;

internal static class Removal
{
    const string RunName = "SingularityInteractiveDesktop";
    internal static readonly string[] RecoveryFiles =
    [
        "Settings/parked-icon.json",
        "Settings/devour-mute-lease.json",
        "Settings/recycle-widget-lease.json",
        "DesktopIntegration/recycle-original.json",
        "DesktopIntegration/wallpaper-original.json",
    ];

    // Only remove known application paths. A user's exports and unknown additions are retained.
    static readonly Regex Owned = new(
        @"^(?:Settings/(?:settings\.json(?:\.last-good|\.before-v\d+|\.corrupt-[a-f0-9]{32})?|activity\.log(?:\.previous)?|recycle-widget-position\.json|Presets/personal-[123]\.json|GraphicsRecovery/[a-f0-9]{64}\.json|Updates/[a-f0-9]{32}/Singularity-Setup\.exe)|DesktopIntegration/(?:black-hole(?:-(?:v[23]-)?\d+|-v4-\d+--?\d+--?\d+)?\.ico|fallback-[a-f0-9]{32}\.png|(?:native-startup|startup-preview)-[a-f0-9]{16}-[a-f0-9]{64}\.png))(?:\.tmp)?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );
    static readonly Regex OwnedDirectory = new(
        @"^(?:Settings(?:/Presets|/GraphicsRecovery|/Updates(?:/[a-f0-9]{32})?)?|DesktopIntegration)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );
    static readonly Regex Browser = new(
        @"^WebView2(?:(?:Shared)?-[a-f0-9]{16}|Devour(?:Test)?)?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );

    static bool Link(string path) => File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

    internal static void Purge(string root) => Inspect(root, true);

    internal static void ValidatePurge(string root) => Inspect(root, false);

    static void Inspect(string root, bool delete)
    {
        if (!Directory.Exists(root))
            return;
        if (Link(root))
            throw new IOException("Linked profile directory retained: " + root);
        foreach (var relative in RecoveryFiles)
            if (File.Exists(Path.Combine(root, relative)))
                throw new IOException("Recovery pending: " + relative);

        var files = new List<string>();
        var folders = new List<string>();
        bool retainedBackup = false;
        void Collect(string dir, bool browser)
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(dir))
            {
                string name = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (Link(path))
                    throw new IOException("Linked item retained: " + path);
                if (Directory.Exists(path))
                {
                    if (name.Equals("TrialRollback", StringComparison.OrdinalIgnoreCase))
                    {
                        // Developer snapshots are outside the runtime's ownership.
                        retainedBackup = true;
                        continue;
                    }
                    var cache =
                        Path.GetFileName(path)
                            .Equals("EBWebView", StringComparison.OrdinalIgnoreCase)
                        && Browser.IsMatch(Path.GetRelativePath(root, dir));
                    if (browser || cache || Browser.IsMatch(name) || OwnedDirectory.IsMatch(name))
                        Collect(path, browser || cache);
                    else
                        throw new IOException("Unknown folder retained: " + path);
                }
                else if (browser || Owned.IsMatch(name))
                    files.Add(path);
                else
                    throw new IOException("Unknown file retained: " + path);
            }
            folders.Add(dir);
        }
        Collect(root, false);
        foreach (var path in files)
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
                throw new IOException("Read-only file retained: " + path);
            using var probe = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
        }
        if (!delete)
            return;
        foreach (var path in files)
            File.Delete(path);
        foreach (var path in folders)
            if (path != root || !retainedBackup)
                Directory.Delete(path, false);
    }

    // Pre-cache versions downloaded the official installer into a GUID-named
    // temp folder. Only a pinned release payload is safe to identify there.
    internal static void CleanLegacyDownloads(string temp, bool delete)
    {
        const string known = "CD7ED05F435AE544C7D53F950A09C6BB5800CAE2A79C24047093F1E770E642D9";
        foreach (string dir in Directory.EnumerateDirectories(temp, "Singularity-Update-*"))
        {
            if (
                !Regex.IsMatch(
                    Path.GetFileName(dir),
                    @"^Singularity-Update-[0-9a-f]{32}\z",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
                )
            )
                continue;
            if (Link(dir))
                throw new IOException("Linked legacy cache retained: " + dir);
            string payload = Path.Combine(dir, "Singularity-Setup.exe");
            if (File.Exists(payload))
            {
                if (Link(payload))
                    throw new IOException("Linked installer retained: " + payload);
                using (
                    var stream = File.Open(payload, FileMode.Open, FileAccess.Read, FileShare.None)
                )
                {
                    if (
                        stream.Length != 263995236
                        || Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream))
                            != known
                    )
                        throw new IOException(
                            "Cannot verify the old installer. File retained: " + payload
                        );
                }
                if (delete)
                    File.Delete(payload);
            }
            if (
                Directory
                    .EnumerateFileSystemEntries(dir)
                    .Any(entry =>
                        !string.Equals(entry, payload, StringComparison.OrdinalIgnoreCase)
                    )
            )
                throw new IOException(
                    "Unexpected files in a legacy update directory. Retained: " + dir
                );
            if (delete)
                Directory.Delete(dir, false);
        }
    }

    internal static void CheckGlobalUsers()
    {
        using var here = Process.GetCurrentProcess();
        foreach (var other in Process.GetProcessesByName(here.ProcessName))
            using (other)
            {
                if (other.Id != here.Id && !other.HasExited)
                    throw new IOException(
                        "Another session or recovery helper is still running. Wait for it to close, then retry."
                    );
            }
        using var profiles = Registry.LocalMachine.OpenSubKey(
            @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList"
        ) ?? throw new IOException("Could not enumerate Windows profiles.");
        var current = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
        foreach (var sid in profiles.GetSubKeyNames())
        {
            if (sid == current || !sid.StartsWith("S-1-5-21-") && !sid.StartsWith("S-1-12-1-"))
                continue;
            using var profile = profiles.OpenSubKey(sid);
            if (profile?.GetValue("ProfileImagePath") is not string path)
                throw new IOException("Cannot verify profile " + sid);
            string root = Path.Combine(path, "AppData", "Local", "Singularity");
            try
            {
                if (
                    Link(root)
                    || Directory
                        .EnumerateFileSystemEntries(root)
                        .Any(item =>
                            !Path.GetFileName(item)
                                .Equals("TrialRollback", StringComparison.OrdinalIgnoreCase)
                        )
                )
                    throw new IOException(
                        "Another account still has Singularity data. Sign in to "
                            + Path.GetFileName(path)
                            + " and run the Start menu account cleanup before removing the global installation."
                    );
            }
            catch (DirectoryNotFoundException) { }
            catch (FileNotFoundException) { }
        }
    }

    internal static void Recover()
    {
        var root = Directory.GetParent(Program.DataRoot)!.FullName;
        foreach (var dir in new[] { root, Program.DataRoot, DesktopIntegration.Root })
            if (Directory.Exists(dir) && Link(dir))
                throw new IOException("Linked profile directory retained: " + dir);
        foreach (var file in RecoveryFiles.Select(relative => Path.Combine(root, relative)))
            if (File.Exists(file) && Link(file))
                throw new IOException("Linked recovery journal retained: " + file);
        DevourMuteLease.RestoreStale();
        RecycleVisibilityLease.RestoreStale();
        IconRecovery.Recover();
        DesktopIntegration.SetRecycle(false);
        DesktopIntegration.RestoreFallback();
        foreach (var relative in RecoveryFiles)
            if (File.Exists(Path.Combine(root, relative)))
                throw new IOException("Recovery pending: " + relative);
    }

    internal static void UnregisterStartup(bool validateOnly = false)
    {
        const string run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        using var key = Registry.CurrentUser.OpenSubKey(run, true);
        if (
            key?.GetValue(RunName) is string original
            && !string.Equals(
                original,
                "\"" + Environment.ProcessPath + "\" --startup",
                StringComparison.OrdinalIgnoreCase
            )
        )
            throw new IOException(
                "Startup belongs to another installation. Resolve that registration first."
            );
        DesktopIntegration.SyncStartupTask(false, validateOnly);
        if (validateOnly)
            return;
        key?.DeleteValue(RunName, false);
        using var approval = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run",
            true
        );
        approval?.DeleteValue(RunName, false);
    }
}
