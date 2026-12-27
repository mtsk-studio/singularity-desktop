using System.Drawing.Drawing2D;

namespace SingularityDesktop;

internal sealed class RadiusHandle : Form
{
    const int HandleSize = 28,
        Gap = 17;
    readonly Action<int, bool> change;
    Point center,
        start;
    int radius,
        startRadius;
    double ux = .70710678,
        uy = .70710678,
        dragX,
        dragY;
    public bool Moving { get; private set; }

    public RadiusHandle(Action<int, bool> change)
    {
        this.change = change;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        Size = new(HandleSize, HandleSize);
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;
        DoubleBuffered = true;
        Cursor = Cursors.SizeNWSE;
        AccessibleName = "Resize effect radius";
        using var p = new GraphicsPath();
        p.AddEllipse(0, 0, HandleSize, HandleSize);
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

    internal static int RadiusFromDrag(int initial, Point start, Point end, double x, double y) =>
        Math.Clamp(
            initial + (int)Math.Round((end.X - start.X) * x + (end.Y - start.Y) * y),
            35,
            500
        );

    public void Place(Point c, int r, Rectangle area)
    {
        center = c;
        radius = r;
        if (!Moving)
        {
            double a = .7071067811865476;
            var candidates = new (double x, double y)[]
            {
                (a, a),
                (-a, a),
                (a, -a),
                (-a, -a),
                (1, 0),
                (-1, 0),
                (0, 1),
                (0, -1),
            };
            foreach (var v in candidates)
            {
                var p = At(c, r, v.x, v.y);
                if (area.Contains(new Rectangle(p, new Size(HandleSize, HandleSize))))
                {
                    ux = v.x;
                    uy = v.y;
                    break;
                }
            }
            Cursor =
                ux == 0 ? Cursors.SizeNS
                : uy == 0 ? Cursors.SizeWE
                : ux * uy > 0 ? Cursors.SizeNWSE
                : Cursors.SizeNESW;
        }
        var next = At(c, r, ux, uy);
        next.X = Math.Clamp(next.X, area.Left, Math.Max(area.Left, area.Right - HandleSize));
        next.Y = Math.Clamp(next.Y, area.Top, Math.Max(area.Top, area.Bottom - HandleSize));
        if (Location != next)
            Location = next;
    }

    static Point At(Point c, int r, double x, double y) =>
        new(
            c.X + (int)Math.Round((r + Gap) * x) - HandleSize / 2,
            c.Y + (int)Math.Round((r + Gap) * y) - HandleSize / 2
        );

    public void Stop()
    {
        if (!Moving)
            return;
        Moving = false;
        Capture = false;
        Invalidate();
        change(radius, true);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
            return;
        start = Cursor.Position;
        startRadius = radius;
        dragX = ux;
        dragY = uy;
        Moving = true;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Moving)
            change(RadiusFromDrag(startRadius, start, Cursor.Position, dragX, dragY), false);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || !Moving)
            return;
        var value = RadiusFromDrag(startRadius, start, Cursor.Position, dragX, dragY);
        Moving = false;
        Capture = false;
        change(value, true);
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (Moving && !Capture)
            Stop();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var gold = Color.FromArgb(242, 213, 156);
        using var fill = new SolidBrush(Moving ? gold : Color.FromArgb(32, 34, 38));
        using var border = new Pen(gold, 1.7f);
        g.FillEllipse(fill, 2, 2, 24, 24);
        g.DrawEllipse(border, 2, 2, 24, 24);
        using var pen = new Pen(Moving ? Color.FromArgb(24, 26, 30) : gold, 1.7f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        g.TranslateTransform(14, 14);
        g.RotateTransform((float)(Math.Atan2(uy, ux) * 180 / Math.PI));
        g.DrawLine(pen, -7, 0, 7, 0);
        g.DrawLines(pen, new PointF[] { new(-3, -4), new(-7, 0), new(-3, 4) });
        g.DrawLines(pen, new PointF[] { new(3, -4), new(7, 0), new(3, 4) });
    }
}
