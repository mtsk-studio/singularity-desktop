using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

static class Program
{
    // All application data belongs to one profile, including recovery and WebView.
    // A separate validation host can use its own working directory without loading user data.
    internal static string ProfileRoot { get; private set; } = AppContext.BaseDirectory;
    internal static string DataRoot => Path.Combine(ProfileRoot, "Settings");

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint RegisterWindowMessage(string name);

    internal static readonly uint SetupCloseMessage = RegisterWindowMessage(
        "SingularityDesktop.GracefulUpdate.v1"
    );

    internal static void LogUnhandled(string source, Exception? error)
    {
        try
        {
            File.AppendAllText(
                Path.Combine(DataRoot, "activity.log"),
                DateTime.Now.ToString("HH:mm:ss")
                    + " "
                    + source
                    + ": "
                    + error
                    + Environment.NewLine
            );
        }
        catch { }
    }

    [STAThread]
    static void Main(string[] args)
    {
        ProfileRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Singularity"
        );
        // Guard processes must finish recovery even during maintenance. Other launches
        // must not recreate settings or logs while the uninstaller is deleting them.
        if (
            !args.Contains("--uninstall-cleanup")
            && !args.Contains("--devour-mute-guard")
            && !args.Contains("--recycle-widget-guard")
            && Mutex.TryOpenExisting(@"Global\SingularityDesktop-Removing-v1", out var removalLock)
        )
        {
            removalLock.Dispose();
            if (args.Contains("--remove-account"))
                Environment.ExitCode = 1;
            return;
        }
        if (!args.Contains("--uninstall-cleanup") && !args.Contains("--remove-account"))
            Directory.CreateDirectory(DataRoot);
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            LogUnhandled("Unhandled runtime failure", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (s, e) =>
        {
            LogUnhandled("Unobserved background task failure", e.Exception);
            e.SetObserved();
        };
        if (args.Contains("--startup"))
            LogUnhandled("Automatic startup: managed entry reached", null);
        ApplicationConfiguration.Initialize();
        if (args.Length == 2 && args[0] == "--audit-native-cinematic")
        {
            Environment.ExitCode = NativeDevourAudit.Run(args[1]);
            return;
        }
        if (args.Length == 2 && args[0] == "--devour-mute-guard")
        {
            try
            {
                DevourMuteLease.RunGuard(args[1]);
            }
            catch { }
            return;
        }
        if (args.Length == 2 && args[0] == "--recycle-widget-guard")
        {
            try
            {
                RecycleVisibilityLease.RunGuard(args[1]);
            }
            catch { }
            return;
        }
        Config? initialConfig = null;
        if (
            !args.Contains("--after-update")
            && !args.Contains("--after-update-hidden")
            && !args.Contains("--uninstall-cleanup")
            && !args.Contains("--configure-startup-on")
            && !args.Contains("--configure-startup-off")
            && Mutex.TryOpenExisting("SingularityDesktop-Setup-v1", out var setup)
        )
        {
            setup.Dispose();
            return;
        }
        if (args.Contains("--startup"))
            LogUnhandled("Automatic startup process entered", null);
        using var mutex = new Mutex(true, "SingularityInteractiveDesktop-v3", out bool fresh);
        if (!fresh)
        {
            if (args.Contains("--startup"))
                LogUnhandled("Automatic startup skipped: existing instance", null);
            if (args.Contains("--remove-account"))
                MessageBox.Show(
                    "Exit Singularity from the tray before removing this account's data."
                );
            if (
                args.Contains("--remove-account")
                || args.Contains("--uninstall-cleanup")
                || args.Contains("--configure-startup-on")
                || args.Contains("--configure-startup-off")
            )
                Environment.ExitCode = 1;
            return;
        }
        if (args.Contains("--uninstall-cleanup") || args.Contains("--remove-account"))
        {
            bool account = args.Contains("--remove-account");
            bool purge =
                account || (args.Contains("--purge-confirmed") && !args.Contains("--quiet"));
            if (!account && purge)
            {
                if (
                    !Mutex.TryOpenExisting(
                        @"Global\SingularityDesktop-Removing-v1",
                        out var removing
                    )
                )
                {
                    Environment.ExitCode = 1;
                    return;
                }
                removing.Dispose();
            }
            if (
                account
                && MessageBox.Show(
                    "Remove this account's Singularity settings, presets, cache and startup registration? Other accounts and the application will be kept.",
                    "Remove my Singularity data",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2
                ) != DialogResult.Yes
            )
                return;
            try
            {
                if (args.Contains("--all-users"))
                    Removal.CheckGlobalUsers();
                Removal.Recover();
                if (purge)
                {
                    Removal.ValidatePurge(Directory.GetParent(DataRoot)!.FullName);
                    Removal.CleanLegacyDownloads(Path.GetTempPath(), false);
                }
                bool preflight = args.Contains("--preflight");
                Removal.UnregisterStartup(preflight);
                if (preflight)
                    return;
                if (purge)
                {
                    Removal.CleanLegacyDownloads(Path.GetTempPath(), true);
                    var root = Directory.GetParent(DataRoot)!.FullName;
                    Removal.Purge(root);
                    if (Directory.Exists(Path.Combine(root, "TrialRollback")))
                        MessageBox.Show(
                            "Developer rollback backups were retained in "
                                + Path.Combine(root, "TrialRollback")
                        );
                }
                if (account)
                    MessageBox.Show(
                        "Account cleanup completed. Do not reopen Singularity before global removal."
                    );
            }
            catch (Exception ex)
            {
                Environment.ExitCode = 1;
                if (!args.Contains("--quiet"))
                    MessageBox.Show(
                        ex.Message,
                        "Singularity cleanup stopped",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );
            }
            return;
        }
        if (args.Contains("--startup"))
        {
            try
            {
                if (
                    !DesktopIntegration.StartupAllowed
                    || !(initialConfig = Config.Load()).StartAtSignIn
                )
                {
                    LogUnhandled(
                        "Automatic startup skipped: opt-in or Windows approval absent",
                        null
                    );
                    return;
                }
                LogUnhandled("Automatic startup accepted", null);
            }
            catch (Exception ex)
            {
                LogUnhandled("Automatic startup permission check failed", ex);
                return;
            }
        }
        if (args.Contains("--startup") && initialConfig != null)
        {
            EarlyWallpaper.Start(initialConfig);
            WallpaperCompetition.Start();
        }
        try
        {
            DevourMuteLease.RestoreStale();
        }
        catch (Exception ex)
        {
            try
            {
                File.AppendAllText(
                    Path.Combine(DataRoot, "activity.log"),
                    "Devour audio recovery: " + ex.Message + Environment.NewLine
                );
            }
            catch { }
        }
        try
        {
            RecycleVisibilityLease.RestoreStale();
        }
        catch (Exception ex)
        {
            try
            {
                File.AppendAllText(
                    Path.Combine(DataRoot, "activity.log"),
                    "Recycle widget recovery: " + ex.Message + Environment.NewLine
                );
            }
            catch { }
        }
        if (args.Contains("--configure-startup-on") || args.Contains("--configure-startup-off"))
        {
            // Setup has already obtained the user's explicit consent and stopped the prior process.
            bool enabled = args.Contains("--configure-startup-on"),
                previous = DesktopIntegration.StartupEnabled;
            try
            {
                var c = Config.Load();
                DesktopIntegration.SetStartup(enabled);
                c.StartAtSignIn = enabled;
                c.Save();
                File.AppendAllText(
                    Path.Combine(DataRoot, "activity.log"),
                    "Installer startup preference: "
                        + (enabled ? "enabled" : "disabled")
                        + Environment.NewLine
                );
            }
            catch (Exception ex)
            {
                try
                {
                    DesktopIntegration.SetStartup(previous);
                }
                catch { }
                try
                {
                    File.AppendAllText(
                        Path.Combine(DataRoot, "activity.log"),
                        "Startup configuration failed: " + ex.Message + Environment.NewLine
                    );
                }
                catch { }
                Environment.ExitCode = 1;
            }
            return;
        }
        using var signal = new EventWaitHandle(
            false,
            EventResetMode.AutoReset,
            "SingularityDesktop.UpdateRequest.v2"
        );
        using var remove = new EventWaitHandle(
            false,
            EventResetMode.AutoReset,
            "SingularityDesktop.RemoveRequest.v1"
        );
        try
        {
            using var form = new MainForm(
                startup: args.Contains("--startup") || args.Contains("--after-update-hidden"),
                initial: initialConfig
            );
            using var requests = new SetupRequests(form, signal, remove, form.RequestUpdateShutdown);
            form.SetupListener = requests;
            Application.Run(form);
        }
        catch (Exception ex)
        {
            EarlyWallpaper.Cancel();
            WallpaperCompetition.Stop(true);
            try
            {
                File.AppendAllText(
                    Path.Combine(DataRoot, "activity.log"),
                    "Startup failed: " + ex.Message + Environment.NewLine
                );
            }
            catch { }
            MessageBox.Show(
                "Singularity could not start safely. " + ex.Message,
                "Singularity",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error
            );
            Environment.ExitCode = 1;
        }
    }
}
