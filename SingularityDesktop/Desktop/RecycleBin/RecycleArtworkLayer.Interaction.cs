using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

internal sealed partial class RecycleArtworkLayer
{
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
