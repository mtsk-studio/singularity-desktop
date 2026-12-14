using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed class RingOverlay : Form
{
    [StructLayout(LayoutKind.Sequential)]
    struct P
    {
        public int X,
            Y;

        public P(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct B
    {
        public byte Op,
            Flags,
            Alpha,
            Format;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BI
    {
        public uint Size;
        public int Width,
            Height;
        public ushort Planes,
            Bits;
        public uint Compression,
            ImageSize;
        public int XP,
            YP;
        public uint Used,
            Important;
    }

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateDIBSection(
        IntPtr dc,
        ref BI info,
        uint usage,
        out IntPtr bits,
        IntPtr section,
        uint offset
    );

    [DllImport("gdi32.dll")]
    static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    static extern bool DeleteDC(IntPtr dc);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UpdateLayeredWindow(
        IntPtr h,
        IntPtr dst,
        ref P pos,
        ref P size,
        IntPtr src,
        ref P origin,
        uint key,
        ref B blend,
        uint flags
    );

    const int Max = 1020;
    readonly Rectangle screen;
    IntPtr dc,
        dib,
        old;
    Bitmap? bitmap;
    Graphics? graphics;
    PointF center;
    int radius = -1;
    bool ready;

    public RingOverlay(Rectangle bounds)
    {
        screen = bounds;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(bounds.X, bounds.Y, 1, 1);
        TopMost = true;
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x80000 | 0x08000000 | 0x80 | 0x20;
            return p;
        }
    }

    void EnsureSurface()
    {
        if (ready)
            return;
        dc = CreateCompatibleDC(IntPtr.Zero);
        var info = new BI
        {
            Size = 40,
            Width = Max,
            Height = -Max,
            Planes = 1,
            Bits = 32,
        };
        dib = CreateDIBSection(dc, ref info, 0, out var bits, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero || bits == IntPtr.Zero)
            throw new InvalidOperationException("Could not create capture ring surface.");
        old = SelectObject(dc, dib);
        bitmap = new Bitmap(Max, Max, Max * 4, PixelFormat.Format32bppPArgb, bits);
        graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        ready = true;
    }

    public void UpdateRing(PointF p, int r)
    {
        if (center == p && radius == r && ready)
            return;
        center = p;
        radius = r;
        EnsureSurface();
        var g = graphics!;
        int d = 2 * r + 12;
        g.CompositingMode = CompositingMode.SourceCopy;
        using (var clear = new SolidBrush(Color.Transparent))
            g.FillRectangle(clear, 0, 0, d, d);
        g.CompositingMode = CompositingMode.SourceOver;
        using (
            var pen = new Pen(Color.FromArgb(235, 211, 153), 1.7f)
            {
                DashStyle = DashStyle.Dash,
                DashCap = DashCap.Round,
            }
        )
            g.DrawEllipse(pen, 6, 6, 2 * r, 2 * r);
        g.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
        var pt = new P(
            screen.X + (int)Math.Round(p.X) - r - 6,
            screen.Y + (int)Math.Round(p.Y) - r - 6
        );
        var sz = new P(d, d);
        var zero = new P(0, 0);
        var blend = new B { Alpha = 255, Format = 1 };
        if (
            !UpdateLayeredWindow(Handle, IntPtr.Zero, ref pt, ref sz, dc, ref zero, 0, ref blend, 2)
        )
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            graphics?.Dispose();
            bitmap?.Dispose();
            if (dc != IntPtr.Zero)
            {
                SelectObject(dc, old);
                DeleteObject(dib);
                DeleteDC(dc);
            }
        }
        base.Dispose(disposing);
    }
}
