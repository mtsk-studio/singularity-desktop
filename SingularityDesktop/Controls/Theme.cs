using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

internal static class Theme
{
    internal static readonly Color Background = Color.FromArgb(19, 21, 26),
        Surface = Color.FromArgb(28, 31, 38),
        Field = Color.FromArgb(36, 40, 48),
        Line = Color.FromArgb(65, 70, 79),
        Text = Color.FromArgb(235, 235, 231),
        Muted = Color.FromArgb(170, 177, 189),
        Gold = Color.FromArgb(224, 183, 111);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr h, string? app, string? id);

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

    internal static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0)
        {
            p.AddRectangle(r);
            return p;
        }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    internal static void RoundWindow(Form f)
    {
        if (SystemInformation.HighContrast || !f.IsHandleCreated)
            return;
        try
        {
            int corner = 2;
            DwmSetWindowAttribute(f.Handle, 33, ref corner, 4);
        }
        catch { }
    }

    internal static void DarkHandle(Control c)
    {
        if (SystemInformation.HighContrast)
            return;
        try
        {
            SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
            if (c is Form)
            {
                int yes = 1;
                if (DwmSetWindowAttribute(c.Handle, 20, ref yes, 4) != 0)
                    DwmSetWindowAttribute(c.Handle, 19, ref yes, 4);
            }
        }
        catch { }
    }

    internal static void Apply(Control root)
    {
        if (SystemInformation.HighContrast)
        {
            ContextHelp.AttachTree(root);
            return;
        }
        ContextHelp.Attach(root);
        if (root is Form)
            ContextHelp.AttachTree(root);
        if (
            root is Form
            || root is DarkFlowPanel
            || root is NumericUpDown
            || root is CheckBox
            || root is ComboBox
            || root is RichTextBox
        )
        {
            if (root.IsHandleCreated)
                DarkHandle(root);
            else
                root.HandleCreated += HandleCreated;
        }
        if (root is Form)
        {
            root.BackColor = Background;
            root.ForeColor = Text;
        }
        if (root is FlowLayoutPanel || root is TableLayoutPanel || root is Panel)
        {
            if (root.BackColor != Color.Transparent && root.BackColor != Background)
                root.BackColor = Surface;
        }
        if (root is Label)
        {
            if (
                root.ForeColor == Color.White
                || root.ForeColor == Color.Black
                || root.ForeColor == SystemColors.ControlText
            )
                root.ForeColor = Text;
        }
        if (root is ComboBox || root is NumericUpDown)
        {
            root.BackColor = Field;
            root.ForeColor = Text;
        }
        if (root is CheckBox cb)
        {
            cb.FlatStyle = FlatStyle.Flat;
            cb.FlatAppearance.BorderColor = Line;
            cb.FlatAppearance.CheckedBackColor = Field;
            cb.ForeColor = Text;
        }
        if (root is RichTextBox rt)
        {
            rt.BackColor = Background;
            rt.ForeColor = Muted;
            rt.BorderStyle = BorderStyle.None;
        }
        if (root is TrackBar tr)
        {
            tr.BackColor = root.Parent?.BackColor ?? Surface;
            tr.ForeColor = Gold;
        }
        foreach (Control c in root.Controls)
            Apply(c);
    }

    static void HandleCreated(object? sender, EventArgs e)
    {
        if (sender is Control c)
            DarkHandle(c);
    }

    internal static void DrawSlider(Graphics g, TrackBar bar)
    {
        if (SystemInformation.HighContrast)
            return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(bar.Parent?.BackColor ?? Surface);
        int x = 12,
            y = bar.Height / 2,
            w = Math.Max(1, bar.Width - 25);
        float ratio = (bar.Value - bar.Minimum) / (float)Math.Max(1, bar.Maximum - bar.Minimum);
        using var track = new Pen(Line, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(track, x, y, x + w, y);
        using var fill = new Pen(bar.Enabled ? Gold : Muted, 4)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        if (ratio > 0)
            g.DrawLine(fill, x, y, x + w * ratio, y);
        using var thumb = new SolidBrush(bar.Enabled ? Gold : Muted);
        g.FillEllipse(thumb, x + w * ratio - 6, y - 6, 12, 12);
        if (bar.Focused)
        {
            using var p = new Pen(Color.FromArgb(130, Gold), 1);
            g.DrawEllipse(p, x + w * ratio - 9, y - 9, 18, 18);
        }
    }

    [DllImport("user32.dll")]
    static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);

    internal static Panel TitleBar(Form owner, string title, bool showClose = true)
    {
        var panel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = Background,
        };
        var label = new Label
        {
            Text = title,
            Font = new Font("Segoe UI Semibold", 14),
            ForeColor = Gold,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(18, 0, 0, 0),
        };

        void Drag(object? s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(owner.Handle, 0xa1, (IntPtr)2, IntPtr.Zero);
            }
        }
        panel.MouseDown += Drag;
        label.MouseDown += Drag;
        panel.Controls.Add(label);
        if (showClose)
        {
            var close = new DarkButton
            {
                Text = "×",
                AccessibleName = "Close window",
                Dock = DockStyle.Right,
                Width = 48,
                Font = new Font("Segoe UI", 17),
            };
            close.Click += (s, e) => owner.Close();
            panel.Controls.Add(close);
        }
        return panel;
    }

    internal static bool Confirm(IWin32Window owner, string title, string message)
    {
        using var f = new Form
        {
            Text = "Singularity",
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.CenterParent,
            ShowInTaskbar = false,
            MaximizeBox = false,
            MinimizeBox = false,
            ClientSize = new Size(450, 210),
            Font = new Font("Segoe UI", 10),
            BackColor = Background,
            ForeColor = Text,
        };
        var heading = new Label
        {
            Text = title,
            Font = new Font("Segoe UI Semibold", 16),
            ForeColor = Gold,
            Location = new Point(22, 18),
            Size = new Size(406, 35),
        };
        var body = new Label
        {
            Text = message,
            Location = new Point(22, 61),
            Size = new Size(406, 88),
            ForeColor = Text,
        };
        var cancel = new DarkButton
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            Location = new Point(188, 159),
            Size = new Size(110, 36),
        };
        var yes = new DarkButton
        {
            Text = title.StartsWith("Reset", StringComparison.OrdinalIgnoreCase)
                ? "Reset all"
                : "Continue",
            DialogResult = DialogResult.Yes,
            Location = new Point(310, 159),
            Size = new Size(118, 36),
            Accent = true,
        };
        f.Controls.AddRange([heading, body, cancel, yes]);
        f.Paint += (s, e) =>
        {
            using var pen = new Pen(Line);
            e.Graphics.DrawRectangle(pen, 0, 0, f.Width - 1, f.Height - 1);
        };
        f.AcceptButton = cancel;
        f.CancelButton = cancel;
        Apply(f);
        f.Shown += (s, e) => cancel.Focus();
        return f.ShowDialog(owner) == DialogResult.Yes;
    }
}

internal sealed class DarkButton : Button
{
    bool hover,
        down;
    internal bool Accent,
        Selected;

    public DarkButton()
    {
        SetStyle(
            ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
            true
        );
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = down = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        down = true;
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        down = false;
        Invalidate();
        base.OnMouseUp(e);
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

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var m = TextRenderer.MeasureText(Text, Font);
        return new Size(
            Math.Max(MinimumSize.Width, m.Width + 28),
            Math.Max(MinimumSize.Height, m.Height + 14)
        );
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast)
        {
            base.OnPaint(e);
            return;
        }
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        bool accent =
            Accent || Text == "Apply" || Text == "Activate" || Text.StartsWith("Apply optimized");
        bool black = Name == "WallpaperActivation" && Text == "Deactivate";
        var bg =
            !Enabled ? Theme.Surface
            : black ? Color.Black
            : Selected ? Color.FromArgb(62, 50, 34)
            : accent
                ? (
                    down ? Color.FromArgb(186, 144, 82)
                    : hover ? Color.FromArgb(242, 205, 142)
                    : Theme.Gold
                )
            : down ? Theme.Background
            : hover ? Color.FromArgb(48, 53, 63)
            : Theme.Field;
        using var path = Theme.Rounded(new RectangleF(1, 1, Width - 3, Height - 3), 11);
        using var brush = new SolidBrush(bg);
        g.FillPath(brush, path);
        using var border = new Pen(
            Focused || Selected ? Theme.Gold
            : black ? Color.FromArgb(71, 73, 79)
            : accent ? bg
            : Theme.Line
        );
        g.DrawPath(border, path);
        var color =
            !Enabled ? Theme.Muted
            : accent ? Theme.Background
            : Name == "CheckForUpdates" ? ForeColor
            : Theme.Text;
        var flags =
            TextFormatFlags.VerticalCenter
            | TextFormatFlags.EndEllipsis
            | TextFormatFlags.SingleLine
            | TextFormatFlags.NoPrefix;
        flags |=
            TextAlign == ContentAlignment.MiddleLeft
                ? TextFormatFlags.Left
                : TextFormatFlags.HorizontalCenter;
        TextRenderer.DrawText(
            g,
            Text,
            Font,
            Text == "×" ? ClientRectangle : new Rectangle(10, 0, Math.Max(1, Width - 20), Height),
            color,
            flags | TextFormatFlags.NoPadding
        );
    }
}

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

internal sealed class DarkTabs : TabControl
{
    public DarkTabs()
    {
        DrawMode = TabDrawMode.OwnerDrawFixed;
        DoubleBuffered = true;
    }

    void PaintTabs(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Surface);
        for (int i = 0; i < TabCount; i++)
        {
            var r = GetTabRect(i);
            r.Inflate(-3, -2);
            bool selected = i == SelectedIndex;
            using var path = Theme.Rounded(r, 7);
            using var b = new SolidBrush(selected ? Theme.Field : Theme.Surface);
            g.FillPath(b, path);
            if (selected)
            {
                using var pen = new Pen(Theme.Gold, 2);
                g.DrawLine(pen, r.Left + 12, r.Bottom - 2, r.Right - 12, r.Bottom - 2);
            }
            TextRenderer.DrawText(
                g,
                TabPages[i].Text,
                Font,
                r,
                selected ? Theme.Gold : Theme.Muted,
                TextFormatFlags.HorizontalCenter
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
            );
        }
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (!SystemInformation.HighContrast)
            PaintTabs(e.Graphics);
        else
            base.OnDrawItem(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (!SystemInformation.HighContrast && m.Msg is 0x317 or 0x318 && m.WParam != IntPtr.Zero)
        {
            using var g = Graphics.FromHdc(m.WParam);
            PaintTabs(g);
            return;
        }
        base.WndProc(ref m);
        if (m.Msg == 0xf && IsHandleCreated && TabCount > 0 && !SystemInformation.HighContrast)
        {
            using var g = Graphics.FromHwnd(Handle);
            PaintTabs(g);
        }
    }
}

// Client-area scrollbar: no native nonclient scroll bar or competing paint.
// The flow content moves inside a clipped viewport on every drag event.
internal sealed class DarkFlowPanel : Panel, IMessageFilter
{
    readonly Panel viewport = new()
    {
        Dock = DockStyle.Fill,
        AutoScroll = false,
        Margin = Padding.Empty,
    };
    readonly FlowLayoutPanel content = new()
    {
        AutoSize = false,
        AutoScroll = false,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        Margin = Padding.Empty,
    };
    readonly ScrollRail rail;
    bool arranging,
        layoutQueued;
    int offset;

    public DarkFlowPanel()
    {
        DoubleBuffered = true;
        rail = new ScrollRail(this)
        {
            Dock = DockStyle.Right,
            Width = 16,
            Margin = Padding.Empty,
            AccessibleName = "Vertical scroll bar",
        };
        base.Controls.Add(viewport);
        base.Controls.Add(rail);
        viewport.Controls.Add(content);
        content.Layout += (s, e) => QueueLayout();
        viewport.SizeChanged += (s, e) => QueueLayout();
        content.ControlAdded += (s, e) =>
        {
            if (e.Control != null)
                Watch(e.Control);
            QueueLayout();
        };
        content.ControlRemoved += (s, e) =>
        {
            if (e.Control != null)
                Unwatch(e.Control);
            QueueLayout();
        };
    }

    public new Control.ControlCollection Controls => content.Controls;

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden
    )]
    public new Padding Padding
    {
        get => content.Padding;
        set
        {
            content.Padding = value;
            QueueLayout();
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden
    )]
    public FlowDirection FlowDirection
    {
        get => content.FlowDirection;
        set => content.FlowDirection = value;
    }

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden
    )]
    public bool WrapContents
    {
        get => content.WrapContents;
        set => content.WrapContents = value;
    }

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden
    )]
    public new bool AutoScroll
    {
        get => true;
        set { }
    }
    public new Size ClientSize => viewport.ClientSize;
    public new Rectangle DisplayRectangle => new(0, -offset, content.Width, content.Height);

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden
    )]
    public new Point AutoScrollPosition
    {
        get => new(0, -offset);
        set => ScrollTo(value.Y);
    }

    public new void SuspendLayout()
    {
        content.SuspendLayout();
        base.SuspendLayout();
    }

    public new void ResumeLayout(bool performLayout)
    {
        content.ResumeLayout(performLayout);
        base.ResumeLayout(performLayout);
        Arrange();
    }

    internal int ScrollRange => Math.Max(0, content.Height - viewport.ClientSize.Height);
    internal bool HasVerticalScroll => ScrollRange > 0;
    internal Control ScrollControl => rail;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Application.AddMessageFilter(this);
        QueueLayout();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        Application.RemoveMessageFilter(this);
        base.OnHandleDestroyed(e);
    }

    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        if (viewport != null)
            viewport.BackColor = BackColor;
        if (content != null)
            content.BackColor = BackColor;
        if (rail != null)
            rail.Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        QueueLayout();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        QueueLayout();
    }

    void Watch(Control c)
    {
        c.Enter += ChildEnter;
        c.ControlAdded += ChildAdded;
        c.ControlRemoved += ChildRemoved;
        foreach (Control child in c.Controls)
            Watch(child);
    }

    void Unwatch(Control c)
    {
        c.Enter -= ChildEnter;
        c.ControlAdded -= ChildAdded;
        c.ControlRemoved -= ChildRemoved;
        foreach (Control child in c.Controls)
            Unwatch(child);
    }

    void ChildAdded(object? s, ControlEventArgs e)
    {
        if (e.Control != null)
            Watch(e.Control);
        QueueLayout();
    }

    void ChildRemoved(object? s, ControlEventArgs e)
    {
        if (e.Control != null)
            Unwatch(e.Control);
        QueueLayout();
    }

    void ChildEnter(object? s, EventArgs e)
    {
        if (s is Control c)
        {
            if (
                !c.CanSelect
                || c is Panel
                || c is GroupBox
                || Control.MouseButtons != MouseButtons.None
            )
                return;
            ScrollControlIntoView(c);
        }
    }

    public new void ScrollControlIntoView(Control c)
    {
        if (!c.IsHandleCreated || !viewport.IsHandleCreated || !c.Visible)
            return;
        var p = viewport.PointToClient(c.PointToScreen(Point.Empty));
        if (p.Y < 0)
            ScrollTo(offset + p.Y);
        else if (p.Y + c.Height > viewport.Height)
            ScrollTo(offset + p.Y + c.Height - viewport.Height);
    }

    void QueueLayout()
    {
        if (arranging || layoutQueued || !IsHandleCreated || IsDisposed)
            return;
        layoutQueued = true;
        try
        {
            BeginInvoke(
                (Action)(
                    () =>
                    {
                        layoutQueued = false;
                        Arrange();
                    }
                )
            );
        }
        catch (InvalidOperationException)
        {
            layoutQueued = false;
        }
    }

    void Arrange()
    {
        if (arranging || IsDisposed || viewport == null || content == null)
            return;
        arranging = true;
        try
        {
            int w = Math.Max(1, viewport.ClientSize.Width),
                h = Math.Max(1, viewport.ClientSize.Height);
            if (content.Width != w)
                content.Width = w;
            content.PerformLayout();
            int preferred = content.GetPreferredSize(new Size(w, 0)).Height;
            // FlowLayoutPanel.GetPreferredSize and actual child bounds agree for
            // non-wrapping vertical layout. Include bottom padding and margins.
            int bottom = content
                .Controls.Cast<Control>()
                .Where(c => c.Visible)
                .Select(c => c.Bottom + c.Margin.Bottom + content.Padding.Bottom)
                .DefaultIfEmpty(0)
                .Max();
            int height = Math.Max(h, Math.Max(preferred, bottom));
            if (content.Height != height)
                content.Height = height;
            ScrollTo(offset);
            rail.Invalidate();
        }
        finally
        {
            arranging = false;
        }
    }

    internal void ScrollTo(int y)
    {
        int next = Math.Clamp(y, 0, ScrollRange);
        if (next != offset || content.Top != -next)
        {
            offset = next;
            content.Location = new Point(0, -offset);
        }
        rail.Invalidate();
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (
            m.Msg != 0x20a
            || !Visible
            || !IsHandleCreated
            || !RectangleToScreen(new Rectangle(Point.Empty, base.ClientSize))
                .Contains(Cursor.Position)
        )
            return false;
        // Do not steal scrolling from an open combo popup.
        if (FindForm()?.ActiveControl is ComboBox combo && combo.DroppedDown)
            return false;
        int delta = unchecked((short)((long)m.WParam >> 16));
        if (delta == 0 || !HasVerticalScroll)
            return false;
        ScrollTo(offset - (int)Math.Round(delta / 120.0 * 72));
        return true;
    }

    internal static Rectangle Thumb(Rectangle track, int viewport, int content, int value)
    {
        int h = Math.Min(
            track.Height,
            Math.Max(24, (int)Math.Round(track.Height * (double)viewport / Math.Max(1, content)))
        );
        int travel = Math.Max(0, track.Height - h),
            range = Math.Max(1, content - viewport);
        return new Rectangle(
            track.X,
            track.Y + (int)Math.Round(travel * (double)Math.Clamp(value, 0, range) / range),
            track.Width,
            h
        );
    }

    sealed class ScrollRail : Control
    {
        readonly DarkFlowPanel owner;
        bool dragging;
        int grab;

        internal ScrollRail(DarkFlowPanel parent)
        {
            owner = parent;
            SetStyle(
                ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw
                    | ControlStyles.Selectable,
                true
            );
            TabStop = true;
            AccessibleRole = AccessibleRole.ScrollBar;
        }

        Rectangle Track => new(0, 4, Width, Math.Max(0, Height - 8));
        Rectangle Current =>
            Thumb(Track, owner.viewport.Height, owner.content.Height, owner.offset);

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(owner.BackColor);
            if (!owner.HasVerticalScroll || Height < 10)
                return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var t = Current;
            int w = Math.Min(7, Math.Max(1, Width - 4));
            using var path = Theme.Rounded(new RectangleF((Width - w) / 2f, t.Y, w, t.Height), 4);
            using var brush = new SolidBrush(
                SystemInformation.HighContrast
                    ? SystemColors.ControlText
                    : Color.FromArgb(94, 100, 111)
            );
            e.Graphics.FillPath(brush, path);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !owner.HasVerticalScroll)
                return;
            Focus();
            var t = Current;
            grab = t.Contains(e.Location) ? e.Y - t.Y : t.Height / 2;
            dragging = true;
            Capture = true;
            Drag(e.Y);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging)
                Drag(e.Y);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragging)
                return;
            Drag(e.Y);
            dragging = false;
            Capture = false;
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
                dragging = false;
        }

        void Drag(int y)
        {
            int travel = Math.Max(1, Track.Height - Current.Height);
            owner.ScrollTo(
                (int)Math.Round((y - Track.Top - grab) / (double)travel * owner.ScrollRange)
            );
        }

        protected override bool IsInputKey(Keys k) =>
            (k & Keys.KeyCode)
                is Keys.Up
                    or Keys.Down
                    or Keys.PageUp
                    or Keys.PageDown
                    or Keys.Home
                    or Keys.End
            || base.IsInputKey(k);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int y = owner.offset;
            switch (e.KeyCode)
            {
                case Keys.Up:
                    y -= 32;
                    break;
                case Keys.Down:
                    y += 32;
                    break;
                case Keys.PageUp:
                    y -= owner.viewport.Height;
                    break;
                case Keys.PageDown:
                    y += owner.viewport.Height;
                    break;
                case Keys.Home:
                    y = 0;
                    break;
                case Keys.End:
                    y = owner.ScrollRange;
                    break;
                default:
                    return;
            }
            owner.ScrollTo(y);
            e.Handled = true;
        }
    }
}

// Full-row toggle with an explicit visible state; native checkbox semantics,
// tab navigation and UI Automation TogglePattern remain available.
// Native CheckBox semantics with an original rounded switch face. No animation timer.
internal class PremiumSwitch : CheckBox
{
    bool hover,
        pressed,
        helpPressed;
    internal Rectangle HelpBounds
    {
        get
        {
            float scale = DeviceDpi / 96f;
            int d = Math.Max(16, (int)Math.Round(17 * scale));
            return new Rectangle((int)Math.Round(Width - 69 * scale), (Height - d) / 2, d, d);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg is 0x201 or 0x203)
        {
            helpPressed = false;
            var p = new Point(
                unchecked((short)((long)m.LParam & 65535)),
                unchecked((short)((long)m.LParam >> 16))
            );
            if (!SystemInformation.HighContrast && HelpBounds.Contains(p))
            {
                helpPressed = true;
                ContextHelp.ShowNow(this);
                return;
            }
        }
        if (m.Msg == 0x202 && helpPressed)
        {
            helpPressed = false;
            return;
        }
        base.WndProc(ref m);
    }

    public PremiumSwitch()
    {
        AutoSize = false;
        Width = 275;
        Height = 34;
        Margin = new Padding(0, 4, 0, 3);
        AutoCheck = true;
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
        SetStyle(
            ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
            true
        );
    }

    protected override void OnCheckedChanged(EventArgs e)
    {
        base.OnCheckedChanged(e);
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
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

    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        pressed = true;
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast)
        {
            base.OnPaint(e);
            return;
        }
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        var rect = new RectangleF(1, 1, Width - 3, Height - 3);
        using var row = Theme.Rounded(rect, 10);
        using var fill = new SolidBrush(
            !Enabled ? Theme.Surface
            : pressed ? Theme.Background
            : hover ? Color.FromArgb(43, 47, 55)
            : Theme.Field
        );
        g.FillPath(fill, row);
        using var border = new Pen(Focused ? Theme.Gold : Theme.Line);
        g.DrawPath(border, row);
        float scale = DeviceDpi / 96f,
            sw = 34 * scale,
            sh = 18 * scale;
        float sx = Width - sw - 9 * scale,
            sy = (Height - sh) / 2;
        var sr = new RectangleF(sx, sy, sw, sh);
        using var track = Theme.Rounded(sr, sh / 2);
        using var trackBrush = new SolidBrush(
            Checked && Enabled ? Theme.Gold : Color.FromArgb(62, 68, 79)
        );
        g.FillPath(trackBrush, track);
        using var trackPen = new Pen(Checked && Enabled ? Theme.Gold : Theme.Muted);
        g.DrawPath(trackPen, track);
        float d = sh - 6 * scale;
        using var knob = new SolidBrush(Checked && Enabled ? Theme.Background : Theme.Text);
        g.FillEllipse(
            knob,
            Checked ? sr.Right - d - 3 * scale : sr.Left + 3 * scale,
            sy + 3 * scale,
            d,
            d
        );
        var flags =
            TextFormatFlags.Left
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.EndEllipsis
            | TextFormatFlags.SingleLine
            | TextFormatFlags.NoPrefix;
        var help = HelpBounds;
        var textRect = new Rectangle(10, 0, Math.Max(1, help.Left - 15), Height);
        using var compact = new Font(Font.FontFamily, Math.Min(Font.Size, 9f), Font.Style);
        var labelFont =
            TextRenderer
                .MeasureText(
                    Text,
                    Font,
                    new Size(int.MaxValue, Height),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
                )
                .Width > textRect.Width
                ? compact
                : Font;
        TextRenderer.DrawText(
            g,
            Text,
            labelFont,
            textRect,
            Enabled ? Theme.Text : Theme.Muted,
            flags
        );
        // Lucide question-mark.svg (ISC): native rendering of the original 24x24 paths.
        var saved = g.Save();
        g.TranslateTransform(help.Left, help.Top);
        g.ScaleTransform(help.Width / 24f, help.Height / 24f);
        using (
            var ink = new Pen(Theme.Muted, 2)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            }
        )
        using (var path = new GraphicsPath())
        {
            path.AddBezier(12, 15, 12, 12.52f, 17, 12.01f, 17, 8.5f);
            path.AddArc(7, 4, 10, 9, 0, -180);
            g.DrawPath(ink, path);
            g.DrawLine(ink, 12, 20, 12.01f, 20);
        }
        g.Restore(saved);
    }
}

internal sealed class WindowCloseToggle : PremiumSwitch { }

// Each settings group owns its expansion state; no selection or focus event changes it.
internal sealed class SettingsSection : FlowLayoutPanel
{
    readonly SectionHeader header;
    readonly FlowLayoutPanel body;
    internal bool Expanded { get; private set; }

    internal SettingsSection(
        string title,
        string description,
        int width,
        IEnumerable<Control> members
    )
    {
        Width = width;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FlowDirection = FlowDirection.TopDown;
        WrapContents = false;
        Margin = new Padding(0, 0, 0, 7);
        Padding = Padding.Empty;
        BackColor = Theme.Surface;
        header = new SectionHeader(title, description)
        {
            Width = width,
            Height = 54,
            Margin = Padding.Empty,
        };
        body = new FlowLayoutPanel
        {
            Width = width,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = new Padding(0, 5, 0, 3),
            Padding = Padding.Empty,
            Visible = false,
        };
        foreach (var control in members)
        {
            var margin = control.Margin;
            control.Margin = new Padding(0, margin.Top, 0, margin.Bottom);
            body.Controls.Add(control);
        }
        Controls.Add(header);
        Controls.Add(body);
        header.Click += (s, e) => SetExpanded(!Expanded);
        SetExpanded(false);
    }

    internal void SetExpanded(bool expanded)
    {
        if (Expanded == expanded && header.Expanded == expanded)
            return;
        SuspendLayout();
        try
        {
            Expanded = expanded;
            header.SetExpanded(expanded);
            body.Visible = expanded;
        }
        finally
        {
            ResumeLayout(true);
        }
    }

    internal Button Header => header;
    internal Control Body => body;
}

internal sealed class SectionHeader : Button
{
    readonly string section,
        description;
    bool hover,
        pressed;
    internal bool Expanded { get; private set; }

    internal SectionHeader(string title, string detail)
    {
        section = title;
        description = detail;
        Text = title;
        AccessibleName = title;
        AccessibleDescription = detail + "; collapsed. Press to expand.";
        AccessibleRole = AccessibleRole.PushButton;
        Cursor = Cursors.Hand;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        SetStyle(
            ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
            true
        );
    }

    internal void SetExpanded(bool value)
    {
        Expanded = value;
        AccessibleDescription =
            description
            + (value ? "; expanded. Press to collapse." : "; collapsed. Press to expand.");
        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        pressed = true;
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        pressed = false;
        Invalidate();
        base.OnMouseUp(e);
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

    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast)
        {
            base.OnPaint(e);
            return;
        }
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        using var path = Theme.Rounded(new RectangleF(1, 1, Width - 3, Height - 3), 12);
        using var fill = new SolidBrush(
            pressed ? Theme.Background
            : hover ? Color.FromArgb(45, 50, 59)
            : Theme.Field
        );
        g.FillPath(fill, path);
        using var border = new Pen(Focused || Expanded ? Theme.Gold : Theme.Line);
        g.DrawPath(border, path);
        using var titleFont = new Font("Segoe UI Semibold", 10);
        using var detailFont = new Font("Segoe UI", 8.5f);
        var flags =
            TextFormatFlags.Left
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPrefix
            | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(
            g,
            section,
            titleFont,
            new Rectangle(13, 5, Width - 48, 24),
            Expanded ? Theme.Gold : Theme.Text,
            flags
        );
        TextRenderer.DrawText(
            g,
            description,
            detailFont,
            new Rectangle(13, 28, Width - 48, 17),
            Theme.Muted,
            flags
        );
        using var pen = new Pen(Expanded ? Theme.Gold : Theme.Muted, 1.7f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        int x = Width - 22,
            y = Height / 2;
        g.DrawLines(
            pen,
            Expanded
                ? new Point[] { new(x - 5, y + 2), new(x, y - 3), new(x + 5, y + 2) }
                : new Point[] { new(x - 5, y - 2), new(x, y + 3), new(x + 5, y - 2) }
        );
    }
}

// Native button choices: a single selected value, with original settings event wiring.
internal sealed class RoundedChoices : Panel
{
    readonly DarkButton[] buttons;
    readonly string[] descriptions;
    int selected = -1;
    public event EventHandler? SelectedIndexChanged;

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden
    )]
    public int SelectedIndex
    {
        get => selected;
        set
        {
            if (value < 0 || value >= buttons.Length || value == selected)
                return;
            selected = value;
            for (int i = 0; i < buttons.Length; i++)
            {
                var b = buttons[i];
                b.Selected = i == selected;
                b.AccessibleDescription =
                    ContextHelp.Describe(b) + (b.Selected ? "; selected" : "; not selected");
                b.Invalidate();
            }
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public RoundedChoices(string[] labels, string[]? detail = null)
    {
        if (labels.Length < 2 || labels.Length > 5)
            throw new ArgumentOutOfRangeException(nameof(labels));
        descriptions = detail ?? labels;
        buttons = new DarkButton[labels.Length];
        Width = 275;
        Margin = new Padding(0, 3, 0, 8);
        BackColor = Theme.Surface;
        TabStop = false;
        AccessibleRole = AccessibleRole.Grouping;
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            var b = new DarkButton
            {
                Text = labels[i],
                AccessibleName = descriptions[i],
                Font = new Font("Segoe UI", 9),
                Margin = Padding.Empty,
            };
            buttons[i] = b;
            b.Click += (s, e) => SelectedIndex = index;
            Controls.Add(b);
        }
        Arrange();
        SelectedIndex = 0;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (buttons != null)
            Arrange();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        if (buttons != null)
            Arrange();
    }

    void Arrange()
    {
        int gap = Math.Max(4, (int)Math.Round(7 * DeviceDpi / 96f)),
            height = Math.Max(32, (int)Math.Round(38 * DeviceDpi / 96f)),
            w = Math.Max(1, (Width - gap) / 2);
        int rows = (buttons.Length + 1) / 2;
        int total = rows * height + (rows - 1) * gap;
        if (Height != total)
            Height = total;
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i] == null)
                continue;
            int column = i % 2,
                row = i / 2;
            buttons[i]
                .SetBounds(
                    column == 0 ? 0 : w + gap,
                    row * (height + gap),
                    i == buttons.Length - 1 && buttons.Length == 5 ? Width
                        : column == 0 ? w
                        : Math.Max(1, Width - w - gap),
                    height
                );
        }
    }
}
