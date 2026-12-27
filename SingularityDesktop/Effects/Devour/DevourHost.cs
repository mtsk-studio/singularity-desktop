using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SingularityDesktop;

internal sealed partial class DevourHost : Form
{
    WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
    NativeDevourSurface? native;
    bool disableNative;
    readonly System.Windows.Forms.Timer guard = new() { Interval = 200 };
    DevourMuteLease? muteLease;
    Func<string?, Task>? returnRocks;
    string? returnedRocks,
        frontRocks;
    bool finishingRocks;
    RockDepthOverlay? rockDepth;
    RockWindowCoverage.Window[] rockWindows = [];
    Func<Task>? unpinRocks;
    bool suppressRocks;
    readonly Action<string> report;
    readonly Action changed;
    readonly bool testMode;
    readonly DevourAudio? nativeAudio;
    bool nativeAudioRun,
        currentSoundEnabled = true;
    int currentSoundVolume = 65;
    bool sessionNotifications,
        windowsLocked;
    IntPtr displayNotification;
    ShutdownIntent shutdownIntent;
    int shutdownSeconds = 8;
    Action? shutdownCompleted;
    string phase = "loading";
    bool ready,
        disposed,
        restorePending;
    long retryRendererAt;
    bool initializing,
        configured;
    int captureGeneration,
        sessionSpeed = 100,
        sessionBlast = 1;
    double deadline;
    IntPtr priorForeground;
    Rectangle originalScreen;
    readonly Stopwatch clock = Stopwatch.StartNew();
    public string Phase => phase;
    public bool Busy =>
        phase
            is "preparing"
                or "absorb"
                or "void"
                or "restore"
                or "shutdown-final"
                or "shutdown-wait";
    public DevourMode ActiveMode =>
        shutdownIntent == ShutdownIntent.None ? DevourMode.Classic : DevourMode.Shutdown;
    public bool Ready => ready && !disposed;
    public bool OwnsForeground => IsHandleCreated && Native.GetForegroundWindow() == Handle;

    public void ConfigureAudio(Config cfg)
    {
        currentSoundEnabled = cfg.SoundEnabled;
        currentSoundVolume = cfg.SoundVolume;
        nativeAudio?.Configure(cfg.SoundEnabled, cfg.SoundVolume);
        if (Busy)
            try
            {
                Send(
                    new
                    {
                        type = "audio-config",
                        soundEnabled = cfg.SoundEnabled,
                        soundVolume = cfg.SoundVolume,
                    }
                );
            }
            catch { }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WinRect
    {
        public int Left,
            Top,
            Right,
            Bottom;
    }

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hwnd, out WinRect rect);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    static bool LargeForegroundWindow(IntPtr hwnd, Rectangle screen)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (
            hwnd == IntPtr.Zero
            || pid == Environment.ProcessId
            || Native.Class(hwnd) is "Progman" or "WorkerW" or "Shell_TrayWnd"
        )
            return false;
        if (!GetWindowRect(hwnd, out var r))
            return false;
        var overlap = Rectangle.Intersect(
            screen,
            Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)
        );
        return (long)overlap.Width * overlap.Height >= (long)screen.Width * screen.Height * .12;
    }

    static bool CoversCenter(IntPtr hwnd, Rectangle screen)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (
            pid == Environment.ProcessId
            || Native.Class(hwnd) is "Progman" or "WorkerW" or "Shell_TrayWnd"
        )
            return false;
        if (!GetWindowRect(hwnd, out var r))
            return false;
        return Rectangle
            .FromLTRB(r.Left, r.Top, r.Right, r.Bottom)
            .Contains(screen.X + screen.Width / 2, screen.Y + screen.Height / 2);
    }

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr h);

    [DllImport("user32.dll")]
    static extern IntPtr GetDC(IntPtr h);

    [DllImport("user32.dll")]
    static extern int ReleaseDC(IntPtr h, IntPtr dc);

    [DllImport("gdi32.dll", SetLastError = true)]
    static extern bool BitBlt(
        IntPtr dst,
        int x,
        int y,
        int w,
        int h,
        IntPtr src,
        int sx,
        int sy,
        uint rop
    );

    static void CaptureDesktop(Bitmap bmp, Rectangle b)
    {
        using var g = Graphics.FromImage(bmp);
        var src = GetDC(IntPtr.Zero);
        if (src == IntPtr.Zero)
            throw new InvalidOperationException("Desktop capture unavailable.");
        try
        {
            var dst = g.GetHdc();
            try
            {
                if (!BitBlt(dst, 0, 0, b.Width, b.Height, src, b.X, b.Y, 0x40CC0020))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            finally
            {
                g.ReleaseHdc(dst);
            }
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, src);
        }
    }

    public DevourHost(Action<string> log, Action onChanged, bool isolatedTest = false)
    {
        testMode = isolatedTest;
        report = log;
        changed = onChanged;
        Text = "Singularity Devour";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(
            -10000,
            -10000,
            Screen.PrimaryScreen!.Bounds.Width,
            Screen.PrimaryScreen.Bounds.Height
        );
        BackColor = Color.Black;
        KeyPreview = true;
        Controls.Add(web);
        if (!testMode)
        {
            _ = Handle;
            sessionNotifications = DevourModes.WTSRegisterSessionNotification(Handle, 0);
            var guid = DevourModes.ConsoleDisplayState;
            displayNotification = DevourModes.RegisterPowerSettingNotification(Handle, ref guid, 0);
            nativeAudio = new DevourAudio(message =>
            {
                try
                {
                    if (!disposed && IsHandleCreated)
                        BeginInvoke((Action)(() => report(message)));
                }
                catch { }
            });
        }
        guard.Tick += (s, e) =>
        {
            try
            {
                if (!Busy)
                {
                    if (
                        !Ready
                        && !initializing
                        && phase == "loading"
                        && Environment.TickCount64 >= retryRendererAt
                    )
                    {
                        RecreateRenderer();
                    }
                    return;
                }
                if (muteLease != null && !muteLease.Healthy)
                {
                    End("Devour audio guard stopped; desktop restored.");
                    return;
                }
                if (nativeAudioRun && nativeAudio?.Ready != true && phase != "preparing")
                {
                    nativeAudioRun = false;
                    try
                    {
                        Send(
                            new
                            {
                                type = "audio-fallback",
                                soundEnabled = currentSoundEnabled,
                                soundVolume = currentSoundVolume,
                            }
                        );
                        report("Devour switched to Web Audio fallback.");
                    }
                    catch { }
                }
                if (!Screen.AllScreens.Any(s => s.Bounds == originalScreen))
                {
                    End("Devour exited after display geometry changed.");
                    return;
                }
                if (phase != "void" && clock.Elapsed.TotalSeconds > deadline)
                {
                    End("Devour interrupted: renderer timeout; desktop restored.");
                    return;
                }
                if (!testMode && phase != "preparing" && Native.GetForegroundWindow() != Handle)
                {
                    End("Devour exited after focus changed.");
                }
            }
            catch (Exception ex)
            {
                report("Devour watchdog: " + ex.Message);
                try
                {
                    End("Devour safely interrupted after an error.");
                }
                catch (Exception cleanup)
                {
                    report("Devour cleanup: " + cleanup.Message);
                    Hide();
                    phase = "loading";
                    ready = false;
                    retryRendererAt = Environment.TickCount64 + 3000;
                }
            }
        };
        guard.Start();
    }

    protected override bool ShowWithoutActivation => testMode || phase == "loading";
}
