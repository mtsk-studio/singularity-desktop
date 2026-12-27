using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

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
