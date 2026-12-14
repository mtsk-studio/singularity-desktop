using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed class CaptionCloseButton : Button
{
    bool hover,
        pressed;

    public CaptionCloseButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        SetStyle(
            ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer,
            true
        );
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover = pressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            pressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        pressed = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(
            pressed ? Color.FromArgb(188, 34, 43)
            : hover ? Color.FromArgb(232, 17, 35)
            : BackColor
        );
        g.SmoothingMode = SmoothingMode.None;
        float x = (Width - 1) / 2f,
            y = (Height - 1) / 2f;
        using var p = new Pen(Color.FromArgb(246, 246, 246), 1f);
        g.DrawLine(p, x - 5, y - 5, x + 5, y + 5);
        g.DrawLine(p, x + 5, y - 5, x - 5, y + 5);
    }
}

sealed class DockArrowButton : Button
{
    public bool PointRight;
    bool hover,
        pressed;

    public DockArrowButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        SetStyle(
            ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer,
            true
        );
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover = pressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            pressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        pressed = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(
            pressed ? Color.FromArgb(62, 65, 72)
            : hover ? Color.FromArgb(47, 50, 57)
            : BackColor
        );
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float x = Width / 2f,
            y = Height / 2f,
            d = PointRight ? 1 : -1;
        using var p = new Pen(Color.FromArgb(232, 226, 214), 1.5f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        g.DrawLine(p, x - 6, y, x + 6, y);
        g.DrawLines(
            p,
            [new PointF(x + d * 1, y - 5), new PointF(x + d * 6, y), new PointF(x + d * 1, y + 5)]
        );
    }
}
