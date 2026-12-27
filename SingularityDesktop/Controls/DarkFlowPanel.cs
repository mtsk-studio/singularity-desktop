using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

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
