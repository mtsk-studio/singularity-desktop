using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SingularityDesktop;

internal static class InstalledCopy
{
    const string Key =
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{A78224D5-254D-467A-9E7E-FD9971564A09}_is1";

    static string? Registered(RegistryKey hive, string root)
    {
        using var key = hive.OpenSubKey(Key);
        if (
            key?.GetValue("UninstallString") is not string command
            || key.GetValue("InstallLocation") is not string location
            || !SamePath(location, root)
        )
            return null;
        return ValidateCommand(command, root);
    }

    static bool SamePath(string first, string second) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(first)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(second)),
            StringComparison.OrdinalIgnoreCase
        );

    internal static string? ValidateCommand(string command, string root)
    {
        string path = command.Trim();
        if (path.Length >= 2 && path[0] == '"' && path[^1] == '"')
            path = path[1..^1];
        if (
            !Path.IsPathFullyQualified(path)
            || path.Contains('"')
            || !Regex.IsMatch(
                Path.GetFileName(path),
                @"^unins[0-9]{3}\.exe$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
            )
            || !SamePath(Path.GetDirectoryName(path)!, root)
        )
            return null;
        return path;
    }

    internal static string ScopeArgument(string root)
    {
        if (Registered(Registry.LocalMachine, root) != null)
            return "/ALLUSERS";
        if (Registered(Registry.CurrentUser, root) != null)
            return "/CURRENTUSER";
        throw new InvalidOperationException(
            "This copy is not registered. Use the official installer to update it."
        );
    }

    internal static void Remove(Func<bool> confirm)
    {
        if (!confirm())
            return;
        string root = AppContext.BaseDirectory;
        string? path = Registered(Registry.LocalMachine, root)
            ?? Registered(Registry.CurrentUser, root);
        if (
            path == null
            || !File.Exists(path)
            || !File.Exists(Path.ChangeExtension(path, ".dat"))
            || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)
        )
            throw new InvalidOperationException(
                "The registered Singularity uninstaller is missing or invalid. Repair this installation first."
            );
        // The uninstaller owns the shutdown handshake. Cancellation must leave the app running.
        using var process = Process.Start(
            new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = root }
        ) ?? throw new IOException("Windows could not launch the uninstaller.");
    }
}
