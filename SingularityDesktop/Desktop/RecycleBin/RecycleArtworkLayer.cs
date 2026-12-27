using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

// Enlarged desktop widget. Explorer's real Bin icon is temporarily hidden on the
// desktop only; its configured ICO stays intact throughout the rest of Windows.
// The widget uses genuine premultiplied alpha and the Shell's own drop target/menu.
internal sealed class RecycleArtworkLayer : NativeWindow, IDisposable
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

    Rectangle Area()
    {
        if (parent == IntPtr.Zero || !Native.IsWindow(parent))
            return Rectangle.Empty;
        var p = new Native.Pt(0, 0);
        if (!GetClientRect(parent, out var cr) || !Native.ClientToScreen(parent, ref p))
            return Rectangle.Empty;
        return Rectangle.Intersect(
            Screen
                .FromPoint(
                    new Point(
                        anchorRect.Left + anchorRect.Width / 2,
                        anchorRect.Top + anchorRect.Height / 2
                    )
                )
                .WorkingArea,
            new Rectangle(p.X, p.Y, cr.Right - cr.Left, cr.Bottom - cr.Top)
        );
    }

    bool Render()
    {
        if (art == null || Handle == IntPtr.Zero)
            return false;
        uint dpi = GetDpiForWindow(parent);
        if (dpi == 0)
            dpi = 96;
        using var font = new Font(
            "Segoe UI",
            12f * dpi / 96f,
            FontStyle.Regular,
            GraphicsUnit.Pixel
        );
        var label = TextRenderer.MeasureText(title, font);
        int lh = Math.Max(17, label.Height + 1);
        var next = FindPlacement(
            anchorRect,
            Area(),
            neighbors,
            art.Size,
            requested,
            label.Width,
            lh
        );
        if (next.IsEmpty)
            return false;
        var key = $"{parent}:{requested}:{offset}:{rotation}:{next}:{title}";
        if (visible && last == key)
            return true;
        using var image = Compose(art, next, lh, title, font, offset, rotation);
        var p = new Native.Pt(next.X, next.Y);
        if (!Native.ScreenToClient(parent, ref p))
            return false;
        if (
            !Native.SetWindowPos(Handle, IntPtr.Zero, p.X, p.Y, next.Width, next.Height, 0x10)
            || !PresentAlpha(Handle, image)
        )
            return false;
        placed = next;
        last = key;
        ShowWindow(Handle, 8);
        visible = true;
        return true;
    }

    public void Sync(Config cfg, IReadOnlyList<Native.DesktopItem> items, bool allowed)
    {
        if (disposed)
            return;
        if (!cfg.BlackHoleRecycleIcon || cfg.RecycleArtworkSize <= 50)
        {
            Hide();
            return;
        }
        if (!allowed || animating)
        {
            Suspend();
            return;
        }
        var list = Native.ListView();
        var view = Native.GetParent(list);
        if (
            list == IntPtr.Zero
            || view == IntPtr.Zero
            || !Native.IsWindowVisible(view)
            || !DesktopIntegration.DesktopIconsEnabled
        )
        {
            if (lease != null)
                Hide();
            return;
        }
        if (
            lease != null
            && (
                !lease.OwnsVisibility()
                || parent != view
                || !Native.IsWindow(Handle)
                || Native.Spacing() != desktopSpacing
            )
        )
        {
            Hide();
            retryAt = Environment.TickCount64 + 3000;
            return;
        }
        requested = cfg.RecycleArtworkSize;
        offset = cfg.RecycleArtworkOffset;
        rotation = cfg.RecycleArtworkRotation;
        neighbors = items
            .Where(i => !IsBin(i) && !i.Bounds.IsEmpty)
            .Select(i => i.Bounds)
            .ToArray();
        if (lease == null)
        {
            if (Environment.TickCount64 < retryAt)
                return;
            var bin = items.FirstOrDefault(IsBin);
            if (bin == null || bin.IconBounds.IsEmpty)
                return;
            art ??= DesktopIntegration.LoadArtwork();
            desktopSpacing = Native.Spacing();
            original = bin;
            nativeRect = anchorRect = bin.IconBounds;
            var savedAnchor = RecycleVisibilityLease.ResolveAnchor(bin);
            anchorRect.Offset(savedAnchor.X - bin.Position.X, savedAnchor.Y - bin.Position.Y);
            title = bin.Name;
            parent = view;
            try
            {
                CreateHandle(
                    new CreateParams
                    {
                        Caption = "Singularity Recycle Artwork",
                        Style = unchecked((int)0x80000000),
                        ExStyle = 0x80000 | 0x08000000 | 0x80,
                        X = -10000,
                        Y = -10000,
                        Width = 1,
                        Height = 1,
                    }
                );
                Native.SetWindowLong(Handle, -16, unchecked((int)0x40000000));
                Native.SetParent(Handle, view);
                if (Native.GetParent(Handle) != view)
                    throw new InvalidOperationException(
                        "Could not attach Recycle Bin widget to desktop."
                    );
                // Validate graphics and Shell drop target before hiding anything.
                RecycleShell.RegisterDrop(Handle);
                dropRegistered = true;
                if (!Render())
                    throw new InvalidOperationException(
                        "No safe space for the complete Recycle Bin artwork."
                    );
                Suspend();
                lease = new RecycleVisibilityLease(bin, savedAnchor);
            }
            catch
            {
                Hide();
                retryAt = Environment.TickCount64 + 10000;
                throw;
            }
        }
        if (!Render() && !dragging)
        {
            Hide();
            retryAt = Environment.TickCount64 + 3000;
        }
    }

    void MoveAnchor(Point center)
    {
        if (original == null || lease == null)
            return;
        var prior = anchorRect;
        anchorRect = new Rectangle(
            center.X - anchorRect.Width / 2,
            center.Y - anchorRect.Height / 2,
            anchorRect.Width,
            anchorRect.Height
        );
        if (!Render())
        {
            anchorRect = prior;
            Render();
            return;
        }
    }

    long lastClick;
    Point lastClickPoint;

    void CommitPosition()
    {
        if (original == null || lease == null)
            return;
        lease.SetPosition(
            new Point(
                original.Position.X + anchorRect.X - nativeRect.X,
                original.Position.Y + anchorRect.Y - nativeRect.Y
            )
        );
    }

    protected override void WndProc(ref Message m)
    {
        if (menu?.Forward(ref m) == true)
            return;
        if (m.Msg == 0x21)
        {
            m.Result = (IntPtr)3;
            return;
        }
        try
        {
            if (m.Msg == 0x201)
            {
                var now = Environment.TickCount64;
                var pt = Cursor.Position;
                if (
                    lastClick != 0
                    && now - lastClick <= SystemInformation.DoubleClickTime
                    && Math.Abs(pt.X - lastClickPoint.X) <= SystemInformation.DoubleClickSize.Width
                    && Math.Abs(pt.Y - lastClickPoint.Y) <= SystemInformation.DoubleClickSize.Height
                )
                {
                    lastClick = 0;
                    RecycleShell.Open();
                    return;
                }
                dragging = true;
                moved = false;
                pointerStart = previous = Cursor.Position;
                anchorStart = new(
                    anchorRect.Left + anchorRect.Width / 2,
                    anchorRect.Top + anchorRect.Height / 2
                );
                SetCapture(Handle);
                return;
            }
            if (m.Msg == 0x200 && dragging)
            {
                var p = Cursor.Position;
                int dx = p.X - pointerStart.X,
                    dy = p.Y - pointerStart.Y;
                if (Math.Abs(dx) + Math.Abs(dy) > 5)
                    moved = true;
                if (moved)
                {
                    var center = new Point(anchorStart.X + dx, anchorStart.Y + dy);
                    if (Capture?.Invoke(anchorStart, previous, p, destination =>
                        {
                            if (disposed || lease == null)
                                return;
                            animating = false;
                            MoveAnchor(destination);
                            CommitPosition();
                        }) == true)
                    {
                        dragging = false;
                        animating = true;
                        ReleaseCapture();
                        Suspend();
                        return;
                    }
                    MoveAnchor(center);
                }
                previous = p;
                return;
            }
            if (m.Msg == 0x202)
            {
                if (dragging)
                {
                    dragging = false;
                    ReleaseCapture();
                    if (moved)
                    {
                        lastClick = 0;
                        CommitPosition();
                    }
                    else
                    {
                        lastClick = Environment.TickCount64;
                        lastClickPoint = Cursor.Position;
                    }
                }
                return;
            }
            if (m.Msg == 0x203)
            {
                dragging = false;
                ReleaseCapture();
                RecycleShell.Open();
                return;
            }
            if (m.Msg == 0x205 || m.Msg == 0x7b)
            {
                using var session = new RecycleShell.MenuSession(Handle);
                menu = session;
                try
                {
                    session.Show(Cursor.Position);
                }
                finally
                {
                    menu = null;
                }
                return;
            }
            if (m.Msg == 0x215)
            {
                dragging = false;
                return;
            }
        }
        catch (Exception ex)
        {
            try
            {
                File.AppendAllText(
                    Path.Combine(Program.DataRoot, "activity.log"),
                    "Recycle widget: " + ex.Message + Environment.NewLine
                );
            }
            catch { }
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        Hide();
        art?.Dispose();
        art = null;
    }
}
