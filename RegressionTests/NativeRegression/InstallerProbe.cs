using System.Reflection;
using System.Text.RegularExpressions;
using SingularityDesktop;

// Entry point only for the disposable installer fixture. No Explorer, audio, startup
// registration, service access or real installation paths are used here.
internal static class InstallerProbe
{
    [STAThread]
    static int Main(string[] args)
    {
        var app = new DirectoryInfo(AppContext.BaseDirectory);
        var id = app.Name;
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!Regex.IsMatch(id, @"^SingularityQA[a-f0-9]{32}\z")
            || !string.Equals(app.Parent?.FullName, Path.Combine(local, "Programs"),
                StringComparison.OrdinalIgnoreCase))
            return 10;
        string root = Path.Combine(local, id);
        if (!File.Exists(Path.Combine(root, "fixture.txt")))
            return 11;
        string settings = Path.Combine(root, "Settings");
        typeof(SingularityDesktop.Program).GetProperty("DataRoot",
            BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, settings);
        void Log(string text) => File.AppendAllText(Path.Combine(root, "events.log"),
            Environment.ProcessId + " " + text + Environment.NewLine);
        try
        {
            if (args.Contains("--configure-startup-off"))
            {
                Directory.CreateDirectory(settings);
                var config = Config.Load();
                config.StartAtSignIn = false;
                config.Save();
                Log("configured");
                return 0;
            }
            if (args.Contains("--uninstall-cleanup"))
            {
                Log(args.Contains("--preflight") ? "preflight" : "cleanup");
                return File.Exists(Path.Combine(root, "deny.txt")) ? 12 : 0;
            }
            if (!args.Contains("--after-update-hidden"))
                return 13;
            using var gate = new Mutex(true, id + "-app", out bool fresh);
            if (!fresh)
                return 14;
            using var update = new EventWaitHandle(false, EventResetMode.AutoReset, id + "-update");
            using var remove = new EventWaitHandle(false, EventResetMode.AutoReset, id + "-remove");
            using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, id + "-quit");
            using var form = new Form { Text = id, ShowInTaskbar = false };
            _ = form.Handle;
            string? failure = null;
            var bounds = new Rectangle(0, 0, 1280, 720);
            using var host = new NativeWallpaperHost(
                Screen.PrimaryScreen!.DeviceName, bounds, Log, error => failure = error,
                () => false, _ => { }, Log, detached: true
            );
            var playback = Config.Load();
            playback.EdgeSpeed = 100;
            playback.BlackHoleRecycleIcon = false;
            host.Publish(new Scene(playback, bounds.Size).StateJson());
            host.StartAsync().GetAwaiter().GetResult();
            var startup = Environment.TickCount64 + 20000;
            while (!host.HasDecodedVideo && failure == null && Environment.TickCount64 < startup)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            if (failure != null || !host.HasDecodedVideo)
                throw new InvalidOperationException(failure ?? "No decoded frame");
            Log("hidden");
            var until = Environment.TickCount64 + 180000;
            while (Environment.TickCount64 < until)
            {
                Application.DoEvents();
                int signal = WaitHandle.WaitAny([update, remove, quit], 50);
                if (signal == WaitHandle.WaitTimeout)
                    continue;
                Log(signal == 0 ? "update" : signal == 1 ? "remove" : "quit");
                return 0;
            }
            return 15;
        }
        catch (Exception ex)
        {
            Log(ex.ToString());
            return 16;
        }
    }
}
