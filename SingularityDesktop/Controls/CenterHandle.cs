using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed class CenterHandle : Form
{
    readonly Action<Point, bool> move;
    bool follow,
        drag,
        lockClick;
    Point start;
    public bool Moving => follow || drag;

    public CenterHandle(Action<Point, bool> callback)
    {
        SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true);
        move = callback;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        Size = new(22, 22);
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;
        DoubleBuffered = true;
        Cursor = Cursors.SizeAll;
        using var p = new GraphicsPath();
        p.AddEllipse(0, 0, 22, 22);
        Region = new Region(p);
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x80;
            return p;
        }
    }

    public void Place(Point p)
    {
        var next = new Point(p.X - Width / 2, p.Y - Height / 2);
        if (Location != next)
            Location = next;
    }

    public void Follow()
    {
        if (follow)
            move(Cursor.Position, false);
    }

    public void Stop()
    {
        follow = drag = lockClick = false;
        Capture = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right)
            return;
        if (follow)
        {
            follow = false;
            lockClick = true;
            move(Cursor.Position, true);
            Invalidate();
            return;
        }
        drag = true;
        start = Cursor.Position;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left)
            return;
        drag = false;
        lockClick = false;
        Capture = false;
        follow = !follow;
        move(Cursor.Position, !follow);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (drag)
            move(Cursor.Position, false);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right)
            return;
        if (lockClick)
        {
            lockClick = false;
            return;
        }
        if (!drag)
            return;
        drag = false;
        Capture = false;
        var p = Cursor.Position;
        if (Math.Abs(start.X - p.X) + Math.Abs(start.Y - p.Y) < 4)
        {
            follow = true;
            move(p, false);
        }
        else
            move(p, true);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.None;
        using var b = new SolidBrush(
            Moving ? Color.FromArgb(244, 198, 101) : Color.FromArgb(32, 34, 38)
        );
        using var p = new Pen(Color.FromArgb(242, 213, 156), 2);
        e.Graphics.FillEllipse(b, 2, 2, 18, 18);
        e.Graphics.DrawEllipse(p, 2, 2, 18, 18);
        using var d = new SolidBrush(Moving ? Color.Black : Color.FromArgb(242, 213, 156));
        e.Graphics.FillEllipse(d, 8, 8, 6, 6);
    }
}
