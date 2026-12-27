using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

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
