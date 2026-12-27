using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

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
