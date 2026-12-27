using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SingularityDesktop;

internal sealed class WindowCloseAnimation : IDisposable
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

    void Prepare(IntPtr h, Point? clicked, int timeout)
    {
        if (
            h == IntPtr.Zero
            || h == GetShellWindow()
            || h == GetDesktopWindow()
            || !IsWindowVisible(h)
            || IsIconic(h)
        )
            return;
        uint thread = GetWindowThreadProcessId(h, out uint pid);
        if (pid == Environment.ProcessId || thread == 0 || pid == 0)
            return;
        if (GetWindowDisplayAffinity(h, out uint affinity) && affinity != 0)
            return;
        ObservePending();
        if (
            pending.Any(c =>
                c.ConfirmedAt < 0 && c.Window == h && c.Process == pid && c.Thread == thread
            )
        )
            return;
        if (
            pending.Count >= MaxWaiting
            || (overlay?.RetainedClothCount ?? 0) + pending.Count >= MaxWaiting + 1
        )
            return;
        Rectangle original = WindowBounds(h);
        Rectangle bounds = Rectangle.Intersect(original, Screen.FromHandle(h).Bounds);
        if (
            bounds.Width < 100
            || bounds.Height < 70
            || (long)bounds.Width * bounds.Height > 18000000
        )
            return;
        Point anchor = CloseAnchor(h, original, clicked);
        if (
            !bounds.Contains(anchor)
            || (long)bounds.Width * bounds.Height * 4
                > MaxWaitingBytes - waitingBytes - (overlay?.RetainedBytes ?? 0)
        )
            return;
        Bitmap? bmp = null;
        try
        {
            bool obscured = overlay != null && overlay.Bounds.IntersectsWith(bounds);
            bool foreground = GetForegroundWindow() == h;
            var cls = new System.Text.StringBuilder(96);
            GetClassName(h, cls, cls.Capacity);
            bool explorer = cls.ToString() is "CabinetWClass" or "ExploreWClass";
            // Explorer can render its exact contents even behind the active layered surface.
            // Use the target capture for every Explorer, occluded, or nonforeground window.
            if (explorer || obscured || !foreground)
                bmp = CaptureWindowBehindOverlay(h, pid, thread, bounds);
            if (bmp == null)
            {
                if (obscured || !foreground)
                    return; // never substitute another app's pixels
                bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
                using (var g = Graphics.FromImage(bmp))
                    g.CopyFromScreen(
                        bounds.Location,
                        Point.Empty,
                        bounds.Size,
                        CopyPixelOperation.SourceCopy
                    );
            }
            var capture = new Capture(
                h,
                pid,
                thread,
                bounds,
                anchor,
                bmp,
                Environment.TickCount64 + timeout
            )
            {
                Maximized = IsMaximizedLike(IsZoomed(h), bounds, Screen.FromHandle(h).WorkingArea),
            };
            pending.Add(capture);
            waitingBytes += capture.Bytes;
            bmp = null;
        }
        finally
        {
            bmp?.Dispose();
        }
    }

    Bitmap? CaptureWindowBehindOverlay(IntPtr h, uint pid, uint thread, Rectangle bounds)
    {
        if (Interlocked.CompareExchange(ref windowCaptureInFlight, 1, 0) != 0)
            return null;
        Task<Bitmap?> task;
        try
        {
            task = Task.Run(() =>
            {
                try
                {
                    if (
                        GetWindowThreadProcessId(h, out uint current) != thread
                        || current != pid
                        || !GetWindowRect(h, out var wr)
                    )
                        return null;
                    var rawBounds = Rectangle.FromLTRB(wr.L, wr.T, wr.R, wr.B);
                    if (
                        !rawBounds.Contains(bounds)
                        || rawBounds.Width <= 0
                        || rawBounds.Height <= 0
                        || (long)rawBounds.Width * rawBounds.Height > 18000000
                    )
                        return null;
                    using var raw = new Bitmap(
                        rawBounds.Width,
                        rawBounds.Height,
                        PixelFormat.Format32bppRgb
                    );
                    using (var g = Graphics.FromImage(raw))
                    {
                        var dc = g.GetHdc();
                        try
                        {
                            if (!PrintWindow(h, dc, 2))
                                return null;
                        }
                        finally
                        {
                            g.ReleaseHdc(dc);
                        }
                    }
                    if (GetWindowThreadProcessId(h, out current) != thread || current != pid)
                        return null;
                    var crop = new Rectangle(
                        bounds.X - rawBounds.X,
                        bounds.Y - rawBounds.Y,
                        bounds.Width,
                        bounds.Height
                    );
                    return raw.Clone(crop, PixelFormat.Format32bppRgb);
                }
                catch
                {
                    return null;
                }
                finally
                {
                    Interlocked.Exchange(ref windowCaptureInFlight, 0);
                }
            });
        }
        catch
        {
            Interlocked.Exchange(ref windowCaptureInFlight, 0);
            return null;
        }
        // A hung foreign window must never hold a system-wide input hook.
        // Only one native capture may be outstanding; a late bitmap is disposed.
        if (task.Wait(80))
            return task.Result;
        _ = task.ContinueWith(
            t =>
            {
                if (t.Status == TaskStatus.RanToCompletion)
                    t.Result?.Dispose();
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        return null;
    }

    // On a close-button release, hold an exact click-through snapshot over the
    // closing window before Windows paints the uncovered desktop. Never intercept
    // or suppress the actual close, and remove the hold immediately on a veto.
    void PrimeHandoff(IntPtr hwnd)
    {
        if (overlay != null || primed != null || holeFrames == null)
            return;
        var c = pending.FirstOrDefault(x => x.Window == hwnd && x.ConfirmedAt < 0);
        if (c == null)
            return;
        try
        {
            var clone = c.Image.Clone(
                new Rectangle(Point.Empty, c.Image.Size),
                PixelFormat.Format32bppRgb
            );
            primed = new ClothOverlay(
                clone,
                c.Bounds,
                c.Anchor,
                SelectedSpeed(c),
                holeFrames,
                c.Maximized,
                centralHoleVisible
            );
            primed.Prime();
            primedCapture = c;
            primeUntil = Environment.TickCount64 + 100;
        }
        catch
        {
            CancelPrime();
        }
    }

    void CancelPrime()
    {
        primed?.Dispose();
        primed = null;
        primedCapture = null;
    }

    void Tick()
    {
        if (!enabled || !allowed())
        {
            if (!suspended)
            {
                suspended = true;
                Clear();
                audio.Stop();
                overlay?.Dispose();
                overlay = null;
            }
            return;
        }
        suspended = false;
        ObservePending();
        if (
            primed != null
            && (
                primedCapture == null
                || !pending.Contains(primedCapture)
                || primedCapture.ConfirmedAt < 0 && Environment.TickCount64 >= primeUntil
            )
        )
            CancelPrime();
        if (overlay?.Finished == true)
        {
            if (!overlay.ClothAbsorbed)
                audio.Stop();
            overlay.Dispose();
            overlay = null;
        }
        // No delayed animation queue. Every confirmed window is admitted on this tick.
        // A vetoed close does not block an unrelated successful close.
        for (int i = 0; i < pending.Count; )
        {
            if (pending[i].ConfirmedAt < 0)
            {
                i++;
                continue;
            }
            var capture = RemoveAt(i, false);
            try
            {
                if (overlay != null && !overlay.ClothAbsorbed)
                {
                    if (!capture.Maximized && overlay.TryAdd(capture.Image, capture.Bounds))
                    {
                        audio.Extend(overlay.SessionDeadline);
                        continue;
                    }
                    // A different monitor, capture cap, or expired session fails open.
                    capture.Image.Dispose();
                    continue;
                }
                // Once the prior cloth group is gone, a new close starts immediately.
                // The audio worker cancels and drains any old completion cue first.
                if (overlay != null)
                {
                    overlay.Dispose();
                    overlay = null;
                }
                int selectedSpeed = SelectedSpeed(capture);
                if (primed != null && ReferenceEquals(primedCapture, capture))
                {
                    overlay = primed;
                    primed = null;
                    primedCapture = null;
                    capture.Image.Dispose();
                    overlay.Absorbed += audio.Complete;
                    overlay.StartMotion();
                }
                else
                {
                    CancelPrime();
                    overlay = new ClothOverlay(
                        capture.Image,
                        capture.Bounds,
                        capture.Anchor,
                        selectedSpeed,
                        holeFrames,
                        capture.Maximized,
                        centralHoleVisible
                    );
                    overlay.Absorbed += audio.Complete;
                    overlay.Begin();
                }
                var monitor = Screen.FromPoint(capture.Anchor).Bounds;
                double pan = 0;
                log(
                    "Window close animation: "
                        + (capture.Maximized ? "centered Devour fragments" : "corner cloth")
                        + " | "
                        + selectedSpeed
                        + "% | "
                        + overlay.SessionDeadline.ToString(
                            "F2",
                            System.Globalization.CultureInfo.InvariantCulture
                        )
                        + "s | "
                        + capture.Bounds.Width
                        + "x"
                        + capture.Bounds.Height
                );
                audio.Play(overlay.SessionDeadline, pan, absorptionSpeed());
            }
            catch (Exception ex)
            {
                audio.Stop();
                if (overlay != null)
                    overlay.Dispose();
                overlay = null;
                // Bitmap.Dispose is idempotent; ownership may have transferred before rendering failed.
                capture.Image.Dispose();
                log("Window absorption skipped: " + ex.Message);
            }
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        Stop();
        audio.Dispose();
        timer.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public int L,
            T,
            R,
            B;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MouseInfo
    {
        public Point Point;
        public uint Data,
            Flags,
            Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyInfo
    {
        public uint Key,
            Scan,
            Flags,
            Time;
        public UIntPtr Extra;
    }

    delegate IntPtr Hook(int code, IntPtr w, IntPtr l);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int id, Hook fn, IntPtr module, uint thread);

    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? module);

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern IntPtr GetShellWindow();

    [DllImport("user32.dll")]
    static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(Point p);

    [DllImport("user32.dll")]
    static extern IntPtr GetAncestor(IntPtr h, uint flags);

    [DllImport("user32.dll")]
    static extern bool IsWindow(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool IsZoomed(IntPtr h);

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int k);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    [DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr h, out Rect r);

    [DllImport("user32.dll")]
    static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, System.Text.StringBuilder name, int maxCount);

    [DllImport("user32.dll")]
    static extern bool GetWindowDisplayAffinity(IntPtr h, out uint affinity);

    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr h, int attr, out Rect r, int size);

    [DllImport("user32.dll")]
    static extern IntPtr SendMessageTimeout(
        IntPtr h,
        uint msg,
        IntPtr w,
        IntPtr l,
        uint flags,
        uint timeout,
        out IntPtr result
    );
}
