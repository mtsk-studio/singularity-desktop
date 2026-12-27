using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SingularityDesktop;

internal sealed partial class WindowCloseAnimation : IDisposable
{
    readonly Func<bool> allowed;
    readonly Func<int> speed,
        devourSpeed,
        absorptionSpeed;
    readonly Func<Rectangle, bool> centralHoleVisible;
    readonly Action<string> log;
    readonly WindowCloseAudio audio;
    readonly Hook mouseHook,
        keyHook;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    IntPtr mouse,
        keyboard;
    internal const int MaxWaiting = 6;
    internal const long MaxWaitingBytes = 128L * 1024 * 1024,
        MaxQueueAge = 250;
    readonly List<Capture> pending = new();
    ClothOverlay? overlay,
        primed;
    Capture? primedCapture;
    long primeUntil;
    CloseFrameStore? holeFrames;
    bool disposed,
        enabled,
        suspended;
    long waitingBytes;
    int windowCaptureInFlight;

    sealed record Capture(
        IntPtr Window,
        uint Process,
        uint Thread,
        Rectangle Bounds,
        Point Anchor,
        Bitmap Image,
        long Expires
    )
    {
        internal long ConfirmedAt = -1;
        internal bool Maximized;
        internal long Bytes => (long)Bounds.Width * Bounds.Height * 4;
    }

    public WindowCloseAnimation(
        Func<bool> allowed,
        Func<int> speed,
        Action<string> log,
        Func<int>? devourSpeed = null,
        Func<Rectangle, bool>? centralHoleVisible = null,
        Func<int>? absorptionSpeed = null
    )
    {
        this.allowed = allowed;
        this.speed = speed;
        this.log = log;
        this.devourSpeed = devourSpeed ?? speed;
        this.centralHoleVisible = centralHoleVisible ?? (_ => false);
        this.absorptionSpeed = absorptionSpeed ?? (() => 100);
        var context = SynchronizationContext.Current;
        audio = new WindowCloseAudio(message =>
        {
            if (context != null)
                context.Post(
                    _ =>
                    {
                        if (!disposed)
                            log(message);
                    },
                    null
                );
            else if (!disposed)
                log(message);
        });
        mouseHook = Mouse;
        keyHook = Keyboard;
        timer.Tick += (_, _) => Tick();
    }

    public void ConfigureAudio(bool on, int level) => audio.Configure(on, level);

    public bool SetEnabled(bool value) => SetEnabled(value, null);

    internal bool SetEnabled(bool value, CloseFrameStore? prepared)
    {
        if (disposed || enabled == value || !value)
        {
            prepared?.Dispose();
            if (disposed)
                return false;
            if (enabled == value)
                return enabled;
            enabled = false;
            Stop();
            return false;
        }
        enabled = true;
        try
        {
            holeFrames = prepared ?? ClothOverlay.LoadHoleFrames();
        }
        catch (Exception ex)
        {
            enabled = false;
            log("Window absorption disabled: " + ex.Message);
            return false;
        }
        var module = GetModuleHandle(null);
        mouse = SetWindowsHookEx(14, mouseHook, module, 0);
        keyboard = SetWindowsHookEx(13, keyHook, module, 0);
        if (mouse == IntPtr.Zero || keyboard == IntPtr.Zero)
        {
            Stop();
            enabled = false;
            log("Window absorption: input monitoring unavailable; normal closing retained.");
        }
        else
            timer.Start();
        return enabled;
    }

    void Stop()
    {
        timer.Stop();
        audio.Stop();
        if (mouse != IntPtr.Zero)
            UnhookWindowsHookEx(mouse);
        if (keyboard != IntPtr.Zero)
            UnhookWindowsHookEx(keyboard);
        mouse = keyboard = IntPtr.Zero;
        Clear();
        suspended = false;
        overlay?.Dispose();
        overlay = null;
        holeFrames?.Dispose();
        holeFrames = null;
    }

    void Clear()
    {
        foreach (var capture in pending)
            capture.Image.Dispose();
        pending.Clear();
        waitingBytes = 0;
        CancelPrime();
    }

    Capture RemoveAt(int i, bool dispose)
    {
        var capture = pending[i];
        pending.RemoveAt(i);
        waitingBytes -= capture.Bytes;
        if (dispose)
            capture.Image.Dispose();
        return capture;
    }

    // Poll every candidate even while another overlay or its completion cue is active.
    // A pending head preserves gesture order; cancelled/expired entries never animate.
    void ObservePending()
    {
        long now = Environment.TickCount64;
        for (int i = 0; i < pending.Count; )
        {
            var c = pending[i];
            if (c.ConfirmedAt >= 0)
            {
                if (now - c.ConfirmedAt > MaxQueueAge)
                {
                    RemoveAt(i, true);
                    continue;
                }
                i++;
                continue;
            }
            if (now >= c.Expires)
            {
                RemoveAt(i, true);
                continue;
            }
            if (!IsWindow(c.Window))
            {
                c.ConfirmedAt = now;
                i++;
                continue;
            }
            uint thread = GetWindowThreadProcessId(c.Window, out uint pid);
            if (thread != c.Thread || pid != c.Process || IsIconic(c.Window))
            {
                RemoveAt(i, true);
                continue;
            }
            if (!IsWindowVisible(c.Window))
                c.ConfirmedAt = now;
            i++;
        }
    }

    bool Ready => enabled && allowed();

    IntPtr Mouse(int n, IntPtr msg, IntPtr data)
    {
        try
        {
            if (n >= 0 && Ready && (msg.ToInt64() == 0x201 || msg.ToInt64() == 0x202))
            {
                var pt = Marshal.PtrToStructure<MouseInfo>(data);
                // Accessibility and desktop automation clicks follow the same confirmed-close safeguards.
                if ((pt.Flags & 2) == 0)
                {
                    var h = GetAncestor(WindowFromPoint(pt.Point), 2);
                    var foreground = GetForegroundWindow();
                    // A click-through layered overlay may be reported by WindowFromPoint.
                    // Only use the underlying foreground target for our own overlay.
                    if (
                        (overlay != null && overlay.IsHandleCreated && h == overlay.Handle)
                        || (primed != null && primed.IsHandleCreated && h == primed.Handle)
                    )
                        h = foreground;
                    if (h != IntPtr.Zero && h == foreground)
                    {
                        GetWindowThreadProcessId(h, out uint owner);
                        if (owner != Environment.ProcessId && IsCloseButton(h, pt.Point))
                        {
                            Prepare(h, pt.Point, 1500);
                            if (msg.ToInt64() == 0x202)
                                PrimeHandoff(h);
                        }
                    }
                }
            }
        }
        catch { }
        return CallNextHookEx(IntPtr.Zero, n, msg, data);
    }

    IntPtr Keyboard(int n, IntPtr msg, IntPtr data)
    {
        try
        {
            if (n >= 0 && Ready && (msg.ToInt64() == 0x100 || msg.ToInt64() == 0x104))
            {
                var k = Marshal.PtrToStructure<KeyInfo>(data);
                if ((k.Flags & 16) == 0)
                {
                    bool alt = (k.Flags & 32) != 0,
                        ctrl = (GetAsyncKeyState(0x11) & 0x8000) != 0;
                    if (
                        (alt && k.Key == 0x73)
                        || (ctrl && (k.Key == 0x57 || k.Key == 0x73))
                        || (alt && k.Key == 0x20)
                    )
                        Prepare(GetForegroundWindow(), null, alt && k.Key == 0x20 ? 3500 : 1600);
                }
            }
        }
        catch { }
        return CallNextHookEx(IntPtr.Zero, n, msg, data);
    }

    static bool IsCloseButton(IntPtr h, Point p)
    {
        var lp = (IntPtr)((p.X & 0xffff) | ((p.Y & 0xffff) << 16));
        if (
            SendMessageTimeout(h, 0x84, IntPtr.Zero, lp, 2, 25, out var result) != IntPtr.Zero
            && result.ToInt64() == 20
        )
            return true;
        // Custom title bars sometimes expose HTCLIENT rather than HTCLOSE.
        // Only speculate inside the close-button zone; the real close must still occur.
        var b = WindowBounds(h);
        int dpi = (int)GetDpiForWindow(h);
        int zone = Math.Clamp(56 * Math.Max(96, dpi) / 96, 56, 140);
        return !b.IsEmpty
            && p.X >= b.Right - zone
            && p.X < b.Right
            && p.Y >= b.Top
            && p.Y < b.Top + zone;
    }

    static Rectangle WindowBounds(IntPtr h)
    {
        if (DwmGetWindowAttribute(h, 9, out var r, 16) != 0 && !GetWindowRect(h, out r))
            return Rectangle.Empty;
        return Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
    }

    static Point CloseAnchor(IntPtr h, Rectangle b, Point? clicked)
    {
        if (clicked is Point c)
            return c;
        if (
            GetWindowRect(h, out var wr)
            && DwmGetWindowAttribute(h, 5, out var buttons, 16) == 0
            && buttons.R > buttons.L
        )
        {
            int buttonWidth = Math.Clamp((buttons.R - buttons.L) / 3, 20, 100);
            return new(wr.L + buttons.R - buttonWidth / 2, wr.T + (buttons.T + buttons.B) / 2);
        }
        return new(b.Right - Math.Min(24, b.Width / 3), b.Top + Math.Min(16, b.Height / 3));
    }

    // Standard maximization plus borderless/custom title bars covering the work area.
    internal static bool IsMaximizedLike(bool zoomed, Rectangle bounds, Rectangle work)
    {
        // A restored window can be almost full-screen: only the Windows
        // maximized state selects the wallpaper Devour path.
        return zoomed;
    }

    int SelectedSpeed(Capture c) => c.Maximized ? devourSpeed() : speed();
}
