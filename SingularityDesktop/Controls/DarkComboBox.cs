using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

internal sealed class DarkComboBox : ComboBox
{
    [StructLayout(LayoutKind.Sequential)]
    struct BoxInfo
    {
        public int Size;
        public Rectangle Item,
            Button;
        public int State;
        public IntPtr Combo,
            Edit,
            List;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public int L,
            T,
            R,
            B;
    }

    [DllImport("user32.dll")]
    static extern bool GetComboBoxInfo(IntPtr h, ref BoxInfo info);

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr h, out Rect rect);

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);

    [DllImport("user32.dll")]
    static extern int SetWindowRgn(IntPtr h, IntPtr region, bool redraw);

    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr obj);

    bool hover;
    int committedIndex = -1;
    bool popupOpen;
    internal int CommittedIndex => popupOpen ? committedIndex : SelectedIndex;

    public DarkComboBox()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        BackColor = Theme.Field;
        ForeColor = Theme.Text;
        ItemHeight = 30;
        IntegralHeight = false;
        MaxDropDownItems = 8;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.DarkHandle(this);
        UpdateCorners();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateCorners();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        base.OnMouseEnter(e);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = false;
        base.OnMouseLeave(e);
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }

    protected override void OnDropDown(EventArgs e)
    {
        committedIndex = SelectedIndex;
        popupOpen = true;
        base.OnDropDown(e);
        Invalidate();
        if (!SystemInformation.HighContrast)
            BeginInvoke((Action)RoundPopup);
    }

    protected override void OnDropDownClosed(EventArgs e)
    {
        popupOpen = false;
        base.OnDropDownClosed(e);
        Invalidate();
    }

    void RoundPopup()
    {
        if (IsDisposed || !DroppedDown)
            return;
        var info = new BoxInfo { Size = Marshal.SizeOf<BoxInfo>() };
        if (
            !GetComboBoxInfo(Handle, ref info)
            || info.List == IntPtr.Zero
            || !GetWindowRect(info.List, out var r)
        )
            return;
        int rad = (int)Math.Round(16 * DeviceDpi / 96d);
        var region = CreateRoundRectRgn(0, 0, r.R - r.L + 1, r.B - r.T + 1, rad, rad);
        if (region != IntPtr.Zero && SetWindowRgn(info.List, region, true) == 0)
            DeleteObject(region);
    }

    void UpdateCorners()
    {
        if (!IsHandleCreated || Width < 12 || Height < 12)
            return;
        var previous = Region;
        if (SystemInformation.HighContrast)
            Region = null;
        else
        {
            using var p = Theme.Rounded(new RectangleF(0, 0, Width, Height), 9f * DeviceDpi / 96f);
            Region = new Region(p);
        }
        previous?.Dispose();
    }

    void PaintField(Graphics g)
    {
        if (Width < 12 || Height < 12)
            return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        float s = DeviceDpi / 96f;
        using var path = Theme.Rounded(new RectangleF(1, 1, Width - 3, Height - 3), 9 * s);
        using var brush = new SolidBrush(
            !Enabled ? Theme.Surface
            : hover ? Color.FromArgb(42, 46, 55)
            : Theme.Field
        );
        g.FillPath(brush, path);
        using var pen = new Pen(Focused || DroppedDown ? Theme.Gold : Theme.Line, 1);
        g.DrawPath(pen, path);
        int pad = (int)(12 * s),
            arrow = (int)(32 * s);
        TextRenderer.DrawText(
            g,
            CommittedIndex >= 0 && CommittedIndex < Items.Count
                ? GetItemText(Items[CommittedIndex])
                : Text,
            Font,
            new Rectangle(pad, 0, Math.Max(1, Width - pad - arrow), Height),
            Enabled ? Theme.Text : Theme.Muted,
            TextFormatFlags.VerticalCenter
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.SingleLine
                | TextFormatFlags.NoPrefix
        );
        float x = Width - 16 * s,
            y = Height / 2f,
            d = 4 * s;
        using var chevron = new Pen(DroppedDown ? Theme.Gold : Theme.Muted, 1.7f * s)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        g.DrawLines(
            chevron,
            new PointF[]
            {
                new(x - d, y + (DroppedDown ? 2 : -2) * s),
                new(x, y + (DroppedDown ? -2 : 2) * s),
                new(x + d, y + (DroppedDown ? 2 : -2) * s),
            }
        );
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (
            SystemInformation.HighContrast
            || DropDownStyle != ComboBoxStyle.DropDownList
            || !IsHandleCreated
            || IsDisposed
        )
            return;
        if (m.Msg == 0xf)
        {
            using var g = Graphics.FromHwnd(Handle);
            PaintField(g);
        }
        else if (m.Msg is 0x317 or 0x318 && m.WParam != IntPtr.Zero)
        {
            using var g = Graphics.FromHdc(m.WParam);
            PaintField(g);
        }
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count)
            return;
        if (SystemInformation.HighContrast)
        {
            e.DrawBackground();
            TextRenderer.DrawText(
                e.Graphics,
                GetItemText(Items[e.Index]),
                Font,
                e.Bounds,
                e.ForeColor,
                TextFormatFlags.VerticalCenter
            );
            e.DrawFocusRectangle();
            return;
        }
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool hot = (e.State & DrawItemState.Selected) != 0,
            chosen = e.Index == CommittedIndex;
        using var bg = new SolidBrush(Theme.Field);
        g.FillRectangle(bg, e.Bounds);
        if (hot)
        {
            var r = e.Bounds;
            r.Inflate(-4, -2);
            using var p = Theme.Rounded(r, 6);
            using var b = new SolidBrush(
                chosen ? Color.FromArgb(62, 50, 34) : Color.FromArgb(55, 58, 65)
            );
            g.FillPath(b, p);
        }
        TextRenderer.DrawText(
            g,
            GetItemText(Items[e.Index]),
            Font,
            new Rectangle(
                e.Bounds.X + 12,
                e.Bounds.Y,
                Math.Max(1, e.Bounds.Width - 36),
                e.Bounds.Height
            ),
            chosen ? Theme.Gold : Theme.Text,
            TextFormatFlags.VerticalCenter
                | TextFormatFlags.EndEllipsis
                | TextFormatFlags.SingleLine
                | TextFormatFlags.NoPrefix
        );
        if (chosen)
        {
            float x = e.Bounds.Right - 15,
                y = e.Bounds.Y + e.Bounds.Height / 2f;
            using var pen = new Pen(Theme.Gold, 1.7f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            g.DrawLines(pen, new PointF[] { new(x - 5, y), new(x - 2, y + 3), new(x + 4, y - 4) });
        }
    }
}
