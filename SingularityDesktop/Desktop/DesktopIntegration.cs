using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace SingularityDesktop;

internal static partial class DesktopIntegration
{
    internal static string Root =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Singularity",
            "DesktopIntegration"
        );
    const string BinKey =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\CLSID\{645FF040-5081-101B-9F08-00AA002F954E}\DefaultIcon";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run",
        RunName = "SingularityInteractiveDesktop";
    const string BackgroundKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers";
    static string IconPath => Path.Combine(Root, "black-hole.ico");
    static string BinJournal => Path.Combine(Root, "recycle-original.json");
    static string WallpaperJournal => Path.Combine(Root, "wallpaper-original.json");
    static readonly string[] Names = ["", "empty", "full"];

    record IconValue(string Name, string? Value, int Kind);

    record WallpaperBackup(
        string Monitor,
        string Original,
        string? Applied,
        bool Solid = false,
        uint Color = 0,
        int? BackgroundType = null
    );

    static void Write<T>(string p, T v)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(v));
        File.Move(p + ".tmp", p, true);
    }

    static T? Read<T>(string p) =>
        File.Exists(p) ? JsonSerializer.Deserialize<T>(File.ReadAllText(p)) : default;

    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int ev, uint flags, IntPtr a, IntPtr b);

    internal static bool DesktopIconsEnabled =>
        Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced",
            "HideIcons",
            0
        )
            is not int n
        || n == 0;

    internal static void RefreshIcons() => SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);

    public static bool StartupEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunName) is string;
        }
    }
    public static bool StartupAllowed
    {
        get
        {
            if (!StartupEnabled)
                return false;
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"
            );
            var approval = key?.GetValue(RunName) as byte[];
            return approval == null
                || approval.Length > 0 && (approval[0] == 2 || approval[0] == 6);
        }
    }

    public static void OpenStartupSettings() =>
        System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo("ms-settings:startupapps")
            {
                UseShellExecute = true,
            }
        );

    // Secondary, one-shot, current-user logon route. No elevation, service, or relaunch
    // after explicit Exit. The process checks both opt-in and Windows startup approval.
    static string StartupTaskName =>
        "SingularityInteractiveDesktop-"
        + System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;

    internal static void SyncStartupTask(bool enabled, bool validateOnly = false)
    {
        var type = Type.GetTypeFromProgID("Schedule.Service")
            ?? throw new InvalidOperationException("Task Scheduler unavailable.");
        dynamic service = Activator.CreateInstance(type)!;
        service.Connect();
        dynamic folder = service.GetFolder("\\");
        if (!enabled)
        {
            try
            {
                dynamic task = folder.GetTask(StartupTaskName);
                dynamic actions = task.Definition.Actions;
                if (
                    (int)actions.Count != 1
                    || !string.Equals(
                        (string)actions.Item(1).Path,
                        Environment.ProcessPath,
                        StringComparison.OrdinalIgnoreCase
                    )
                    || (string)actions.Item(1).Arguments != "--startup"
                )
                    throw new IOException(
                        "A different task uses the Singularity startup name. It was retained."
                    );
                if (!validateOnly)
                    folder.DeleteTask(StartupTaskName, 0);
            }
            catch (Exception ex) when (unchecked((uint)ex.HResult) == 0x80070002) { }
            return;
        }
        var exe = Environment.ProcessPath
            ?? throw new InvalidOperationException("Executable path unavailable.");
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
        try
        {
            dynamic old = folder.GetTask(StartupTaskName);
            dynamic oldDef = old.Definition;
            dynamic oldAction = oldDef.Actions.Item(1);
            if (
                (bool)old.Enabled
                && string.Equals((string)oldAction.Path, exe, StringComparison.OrdinalIgnoreCase)
                && (string)oldAction.Arguments == "--startup"
                && (int)oldDef.Principal.RunLevel == 0
                && (int)oldDef.Settings.Priority == 4
                && ((string)oldDef.Triggers.Item(1).Delay is "" or "PT0S")
            )
                return;
        }
        catch (Exception ex) when (unchecked((uint)ex.HResult) == 0x80070002) { }
        dynamic def = service.NewTask(0);
        def.RegistrationInfo.Description =
            "Singularity: immediate per-user logon startup, honoring Startup Apps.";
        def.Principal.UserId = user;
        def.Principal.LogonType = 3;
        def.Principal.RunLevel = 0;
        dynamic trigger = def.Triggers.Create(9);
        trigger.UserId = user;
        trigger.Delay = "PT0S";
        dynamic action = def.Actions.Create(0);
        action.Path = exe;
        action.Arguments = "--startup";
        action.WorkingDirectory = Path.GetDirectoryName(exe);
        def.Settings.Enabled = true;
        def.Settings.Priority = 4;
        def.Settings.StartWhenAvailable = false;
        def.Settings.DisallowStartIfOnBatteries = false;
        def.Settings.StopIfGoingOnBatteries = false;
        def.Settings.ExecutionTimeLimit = "PT0S";
        def.Settings.MultipleInstances = 2;
        folder.RegisterTaskDefinition(StartupTaskName, def, 6, user, null, 3, null);
    }

    public static void SetStartup(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
        {
            var exe = Environment.ProcessPath
                ?? throw new InvalidOperationException("Executable path unavailable");
            var command = "\"" + exe + "\" --startup";
            key.SetValue(RunName, command, RegistryValueKind.String);
            if (!Equals(key.GetValue(RunName), command))
                throw new IOException("Startup registration did not persist");
        }
        else
            key.DeleteValue(RunName, false);
        try
        {
            SyncStartupTask(enabled);
        }
        catch (Exception ex)
        {
            Program.LogUnhandled("Startup fallback registration", ex);
        }
    }
}
