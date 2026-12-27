using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

// Enlarged desktop widget. Explorer's real Bin icon is temporarily hidden on the
// desktop only; its configured ICO stays intact throughout the rest of Windows.
// The widget uses genuine premultiplied alpha and the Shell's own drop target/menu.
internal sealed partial class RecycleArtworkLayer : NativeWindow, IDisposable
{
    Bitmap? art;
    IntPtr parent;
    string last = "";
    bool visible,
        dropRegistered,
        dragging,
        moved,
        disposed,
        animating;
    RecycleVisibilityLease? lease;
    Native.DesktopItem? original;
    Rectangle nativeRect,
        anchorRect,
        placed;
    Rectangle[] neighbors = [];
    string title = "Recycle Bin";
    int requested,
        offset,
        rotation;
    Point pointerStart,
        previous,
        anchorStart,
        desktopSpacing;
    long retryAt;
    RecycleShell.MenuSession? menu;
    internal Func<Point, Point, Point, Action<Point>, bool>? Capture;
    internal bool Dragging => dragging;

    [DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr h, int cmd);

    [DllImport("user32.dll")]
    static extern bool GetClientRect(IntPtr h, out Native.Rect r);

    [DllImport("user32.dll")]
    static extern IntPtr SetCapture(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool ReleaseCapture();

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateDIBSection(
        IntPtr hdc,
        ref DibHeader info,
        uint usage,
        out IntPtr bits,
        IntPtr section,
        uint offset
    );

    [StructLayout(LayoutKind.Sequential)]
    struct DibHeader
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
        public uint Used,
            Important;
    }

    public static double Scale(int size) =>
        size <= 50 ? 1 : (100.0 + Math.Clamp(size, 50, 150)) / 150.0;

    public static bool IsBin(Native.DesktopItem i) => Native.IsRecycleBinKey(i.Path);

    internal static bool PresentAlpha(IntPtr hwnd, Bitmap bitmap)
    {
        var dc = Native.GetDC(IntPtr.Zero);
        var mem = Native.CreateCompatibleDC(dc);
        var header = new DibHeader
        {
            Size = 40,
            Width = bitmap.Width,
            Height = -bitmap.Height,
            Planes = 1,
            BitCount = 32,
        };
        IntPtr dib = CreateDIBSection(dc, ref header, 0, out var bits, IntPtr.Zero, 0),
            old = IntPtr.Zero;
        try
        {
            if (dib == IntPtr.Zero || bits == IntPtr.Zero || mem == IntPtr.Zero)
                return false;
            var data = bitmap.LockBits(
                new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppPArgb
            );
            try
            {
                int bytes = bitmap.Width * 4;
                var row = new byte[bytes];
                for (int y = 0; y < bitmap.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, bytes);
                    Marshal.Copy(row, 0, IntPtr.Add(bits, y * bytes), bytes);
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
            old = Native.SelectObject(mem, dib);
            var sz = new Native.Sz(bitmap.Width, bitmap.Height);
            var origin = new Native.Pt(0, 0);
            var blend = new Native.Blend { Alpha = 255, Format = 1 };
            return Native.UpdateLayeredWindow(
                hwnd,
                dc,
                IntPtr.Zero,
                ref sz,
                mem,
                ref origin,
                0,
                ref blend,
                2
            );
        }
        finally
        {
            if (old != IntPtr.Zero)
                Native.SelectObject(mem, old);
            if (dib != IntPtr.Zero)
                Native.DeleteObject(dib);
            if (mem != IntPtr.Zero)
                Native.DeleteDC(mem);
            Native.ReleaseDC(IntPtr.Zero, dc);
        }
    }

    internal static Rectangle FindPlacement(
        Rectangle anchor,
        Rectangle area,
        IReadOnlyList<Rectangle> obstacles,
        Size source,
        int size,
        int labelWidth,
        int labelHeight
    )
    {
        if (anchor.IsEmpty || area.IsEmpty || size <= 50 || source.Width <= 0 || source.Height <= 0)
            return Rectangle.Empty;
        var center = new Point(anchor.Left + anchor.Width / 2, anchor.Top + anchor.Height / 2);
        int normal = Math.Max(1, (int)Math.Round(Math.Max(anchor.Width, anchor.Height) * .985)),
            target = Math.Max(
                normal + 1,
                (int)Math.Round(Math.Max(anchor.Width, anchor.Height) * .985 * Scale(size))
            );
        for (int w = Math.Min(target, area.Width); w > normal; w--)
        {
            int h = Math.Max(1, (int)Math.Round(w * (double)source.Height / source.Width)),
                bw = Math.Max(w, labelWidth + 8),
                bh = h + 4 + labelHeight;
            if (bw > area.Width || bh > area.Height)
                continue;
            int x = Math.Clamp(center.X - bw / 2, area.Left, area.Right - bw),
                y = Math.Clamp(center.Y - h / 2, area.Top, area.Bottom - bh);
            var xs = new HashSet<int> { x };
            var ys = new HashSet<int> { y };
            foreach (
                var o in obstacles.Where(o =>
                    o.IntersectsWith(new Rectangle(center.X - bw, center.Y - bh, bw * 2, bh * 2))
                )
            )
            {
                xs.Add(Math.Clamp(o.Left - bw, area.Left, area.Right - bw));
                xs.Add(Math.Clamp(o.Right, area.Left, area.Right - bw));
                ys.Add(Math.Clamp(o.Top - bh, area.Top, area.Bottom - bh));
                ys.Add(Math.Clamp(o.Bottom, area.Top, area.Bottom - bh));
            }
            Rectangle best = Rectangle.Empty;
            long cost = long.MaxValue;
            foreach (int xx in xs)
            foreach (int yy in ys)
            {
                var candidate = new Rectangle(xx, yy, bw, bh);
                if (obstacles.Any(o => o.IntersectsWith(candidate)))
                    continue;
                long dx = xx - x,
                    dy = yy - y,
                    score = dx * dx + dy * dy;
                if (score < cost && Math.Abs(dx) <= bw && Math.Abs(dy) <= bh)
                {
                    best = candidate;
                    cost = score;
                }
            }
            if (!best.IsEmpty)
                return best;
        }
        return Rectangle.Empty;
    }

    internal static Bitmap Compose(
        Bitmap art,
        Rectangle layer,
        int labelHeight,
        string name,
        Font font,
        int offset = 0,
        int rotation = 0
    )
    {
        var bm = new Bitmap(layer.Width, layer.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bm);
        g.Clear(Color.Transparent);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        int ah = layer.Height - labelHeight - 4;
        DesktopIntegration.DrawArtwork(
            g,
            art,
            new RectangleF(0, 0, layer.Width, ah),
            1,
            offset,
            rotation
        );
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
        };
        var text = new RectangleF(1, ah + 4, layer.Width - 2, labelHeight);
        using var shadow = new SolidBrush(Color.FromArgb(205, 0, 0, 0));
        g.DrawString(
            name,
            font,
            shadow,
            new RectangleF(text.X + 1, text.Y + 1, text.Width, text.Height),
            sf
        );
        g.DrawString(name, font, Brushes.White, text, sf);
        return bm;
    }

    internal void Suspend()
    {
        if (Handle != IntPtr.Zero && visible)
            ShowWindow(Handle, 0);
        visible = false;
        last = "";
    }

    public void Hide()
    {
        Suspend();
        dragging = false;
        moved = false;
        animating = false;
        if (dropRegistered)
        {
            RecycleShell.UnregisterDrop(Handle);
            dropRegistered = false;
        }
        if (Handle != IntPtr.Zero)
            DestroyHandle();
        parent = IntPtr.Zero;
        var current = lease;
        lease = null;
        original = null;
        current?.Dispose();
        last = "";
    }
}
