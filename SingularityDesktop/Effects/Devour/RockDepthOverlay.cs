using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

// A conservative snapshot of opaque top-level application windows in z order.
// All coordinates are physical screen pixels. Fullscreen/maximized work area is
// treated as covered, including a taskbar-sized gap.
internal static class RockWindowCoverage
{
    internal readonly record struct Window(IntPtr Handle, Rectangle Bounds, uint Pid, uint Tid);

    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr h, int a, out Native.Rect r, int n);

    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr h, int a, out int r, int n);

    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr h);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    internal static Window[] Snapshot(Rectangle screen, IntPtr exclude = default)
    {
        var result = new List<Window>();
        var owner = Native.GetParent(Native.GetParent(Native.ListView()));
        Native.EnumWindows(
            (h, l) =>
            {
                if (h == owner && Native.IsWindowVisible(h))
                    return false;
                var cls = Native.Class(h);
                if (
                    h == exclude
                    || cls
                        is "Progman"
                            or "WorkerW"
                            or "SHELLDLL_DefView"
                            or "Shell_TrayWnd"
                            or "Shell_SecondaryTrayWnd"
                    || !Native.IsWindowVisible(h)
                    || IsIconic(h)
                )
                    return true;
                int ex = Native.GetWindowLong(h, -20);
                if ((ex & 0x20) != 0)
                    return true;
                if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0)
                    return true;
                Native.Rect r;
                if (
                    DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf<Native.Rect>()) != 0
                    && !Native.GetWindowRect(h, out r)
                )
                    return true;
                var b = Rectangle.Intersect(
                    screen,
                    Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)
                );
                if (b.Width <= 0 || b.Height <= 0)
                    return true;
                uint tid = GetWindowThreadProcessId(h, out uint pid);
                if (tid == 0)
                    return true;
                result.Add(new(h, b, pid, tid));
                return result.Count < 64;
            },
            IntPtr.Zero
        );
        return result.ToArray();
    }

    internal static bool Full(Rectangle screen, Rectangle work, IEnumerable<Window> windows)
    {
        var list = windows.Select(w => w.Bounds).ToArray();
        // Include maximized work-area windows, not only exclusive fullscreen.
        return PerformancePolicy.Covered(screen, list)
            || (!work.IsEmpty && PerformancePolicy.Covered(work, list));
    }

    internal static bool Full(Rectangle screen, Window[] windows) =>
        Full(
            screen,
            Screen.AllScreens.FirstOrDefault(s => s.Bounds == screen)?.WorkingArea ?? screen,
            windows
        );

    internal static object[] Local(Rectangle screen, Window[] windows) =>
        windows
            .Select(w =>
                (object)
                    new
                    {
                        x = (w.Bounds.X - screen.X) / (double)screen.Width,
                        y = (w.Bounds.Y - screen.Y) / (double)screen.Height,
                        w = w.Bounds.Width / (double)screen.Width,
                        h = w.Bounds.Height / (double)screen.Height,
                    }
            )
            .ToArray();
}

// Retain ONLY the rock pixels above the captured ordinary windows. No focus,
// hit testing, keyboard interception or screenshot pixels are retained.
internal sealed class RockDepthOverlay : Form
{
    readonly Rectangle screen;
    readonly RockWindowCoverage.Window[] windows;
    readonly Action release;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 35 };
    IntPtr memory,
        dib,
        old,
        pixels;
    Bitmap? frame;
    bool released,
        wasDown;
    IntPtr foreground;
    long lastCheck;

    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public uint Size;
        public int Width,
            Height;
        public ushort Planes,
            BitCount;
        public uint Compression,
            SizeImage;
        public int XPels,
            YPels;
        public uint ClrUsed,
            ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Info
    {
        public Header Header;
        public uint Colors;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend
    {
        public byte Op,
            Flags,
            Alpha,
            Format;
    }

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateDIBSection(
        IntPtr dc,
        ref Info info,
        uint usage,
        out IntPtr bits,
        IntPtr section,
        uint offset
    );

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UpdateLayeredWindow(
        IntPtr h,
        IntPtr dc,
        ref Point pos,
        ref Size size,
        IntPtr src,
        ref Point zero,
        uint key,
        ref Blend blend,
        uint flags
    );

    internal RockDepthOverlay(
        Rectangle screen,
        RockWindowCoverage.Window[] windows,
        Action onRelease
    )
    {
        this.screen = screen;
        this.windows = windows;
        release = onRelease;
        Bounds = screen;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        Text = "Singularity Rock Depth";
        timer.Tick += (s, e) =>
        {
            try
            {
                Check();
            }
            catch
            {
                Dismiss();
            }
        };
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80;
            return p;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84)
        {
            m.Result = (IntPtr)(-1);
            return;
        }
        base.WndProc(ref m);
    }

    internal bool Present(string png)
    {
        if (
            windows.Length == 0
            || screen.Width <= 0
            || screen.Height <= 0
            || (long)screen.Width * screen.Height > 16000000
        )
            return false;
        if (png.Length > 4000000)
            return false;
        using var stream = new MemoryStream(Convert.FromBase64String(png));
        using var image = Image.FromStream(stream, true, true);
        if (image.Width <= 0 || image.Height <= 0 || (long)image.Width * image.Height > 16000000)
            return false;
        memory = Native.CreateCompatibleDC(IntPtr.Zero);
        var info = new Info
        {
            Header = new()
            {
                Size = 40,
                Width = screen.Width,
                Height = -screen.Height,
                Planes = 1,
                BitCount = 32,
            },
        };
        dib = CreateDIBSection(memory, ref info, 0, out pixels, IntPtr.Zero, 0);
        if (memory == IntPtr.Zero || dib == IntPtr.Zero || pixels == IntPtr.Zero)
            return false;
        old = Native.SelectObject(memory, dib);
        frame = new Bitmap(
            screen.Width,
            screen.Height,
            screen.Width * 4,
            PixelFormat.Format32bppPArgb,
            pixels
        );
        using (var g = Graphics.FromImage(frame))
        {
            g.Clear(Color.Transparent);
            using var region = new Region();
            region.MakeEmpty();
            foreach (var w in windows)
            {
                var r = w.Bounds;
                r.Offset(-screen.X, -screen.Y);
                region.Union(r);
            }
            g.SetClip(region, CombineMode.Replace);
            g.DrawImage(image, new Rectangle(Point.Empty, screen.Size));
        }
        // Check nonzero alpha so an empty scene never leaves an invisible topmost window.
        unsafe
        {
            var p = (uint*)pixels;
            bool any = false;
            for (int i = 0; i < screen.Width * screen.Height; i++)
                if ((p[i] & 0xff000000) != 0)
                {
                    any = true;
                    break;
                }
            if (!any)
                return false;
        }
        var pos = screen.Location;
        var size = screen.Size;
        var zero = Point.Empty;
        var blend = new Blend { Alpha = 255, Format = 1 };
        if (
            !UpdateLayeredWindow(
                Handle,
                IntPtr.Zero,
                ref pos,
                ref size,
                memory,
                ref zero,
                0,
                ref blend,
                2
            )
        )
            return false;
        return true;
    }

    internal void ActivateLayer()
    {
        foreground = Native.GetForegroundWindow();
        wasDown = (Native.GetAsyncKeyState(1) & 0x8000) != 0;
        Show();
        timer.Start();
    }

    internal void OnPointerSelection(Point p)
    {
        if (windows.Any(w => w.Bounds.Contains(p)))
            Dismiss();
    }

    void Check()
    {
        bool down = (Native.GetAsyncKeyState(1) & 0x8000) != 0;
        if (down && !wasDown)
            OnPointerSelection(Cursor.Position);
        wasDown = down;
        if (released)
            return;
        var fg = Native.GetForegroundWindow();
        if (fg != foreground)
        {
            Dismiss();
            return;
        }
        long now = Environment.TickCount64;
        if (now - lastCheck < 100)
            return;
        lastCheck = now;
        if (!Screen.AllScreens.Any(s => s.Bounds == screen))
        {
            Dismiss();
            return;
        }
        var current = RockWindowCoverage.Snapshot(screen, Handle);
        if (RockWindowCoverage.Full(screen, current) || !windows.SequenceEqual(current))
        {
            Dismiss();
            return;
        }
    }

    internal void Dismiss()
    {
        if (released)
            return;
        released = true;
        timer.Stop();
        Hide();
        try
        {
            release();
        }
        finally
        {
            Dispose();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            frame?.Dispose();
            frame = null;
        }
        if (memory != IntPtr.Zero)
        {
            if (old != IntPtr.Zero)
                Native.SelectObject(memory, old);
            if (dib != IntPtr.Zero)
                Native.DeleteObject(dib);
            Native.DeleteDC(memory);
            memory = dib = IntPtr.Zero;
        }
        base.Dispose(disposing);
    }
}
