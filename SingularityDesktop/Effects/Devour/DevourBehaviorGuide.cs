using System.Drawing.Drawing2D;

namespace SingularityDesktop;

// Informational static labels, not disabled buttons or selectable mode controls.
internal sealed class DevourBehaviorGuide : Panel
{
    internal DevourBehaviorGuide()
    {
        AccessibleName = "Devour behavior guide";
        TabStop = false;
        BackColor = Theme.Surface;
        Controls.Add(new BehaviorCard(DevourMode.Classic));
        Controls.Add(new BehaviorCard(DevourMode.Shutdown));
        Arrange();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Arrange();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Arrange();
    }

    void Arrange()
    {
        if (Controls.Count == 0)
            return;
        int gap = Math.Max(4, 7 * DeviceDpi / 96),
            y = 0;
        foreach (Control card in Controls)
        {
            int height = card is BehaviorCard info
                ? info.MeasureHeight(Math.Max(100, Width))
                : Math.Max(36, 36 * DeviceDpi / 96);
            card.SetBounds(0, y, Width, height);
            y += height + gap;
        }
        int total = y - gap;
        if (Height != total)
            Height = total;
    }

    internal sealed class BehaviorCard : Label
    {
        internal DevourMode Mode { get; }
        readonly string title,
            body;

        internal BehaviorCard(DevourMode mode)
        {
            Mode = mode;
            title = DevourModes.Label(mode);
            body = DevourModes.Description(mode);
            Text = title + " - " + body;
            AccessibleName = title;
            AccessibleDescription = body;
            AccessibleRole = AccessibleRole.StaticText;
            TabStop = false;
            AutoSize = false;
            Cursor = Cursors.Default;
            SetStyle(
                ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                true
            );
        }

        int S(int n) => Math.Max(1, (int)Math.Round(n * DeviceDpi / 96f));

        internal int MeasureHeight(int width)
        {
            using var f = new Font("Segoe UI", 8.5f);
            var size = TextRenderer.MeasureText(
                body,
                f,
                new Size(Math.Max(1, width - S(24)), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding
            );
            return S(34) + size.Height;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast)
                base.OnPaintBackground(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (!SystemInformation.HighContrast)
            {
                using var path = Theme.Rounded(
                    new RectangleF(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3)),
                    S(10)
                );
                using var brush = new SolidBrush(Theme.Field);
                g.FillPath(brush, path);
                using var pen = new Pen(Theme.Line);
                g.DrawPath(pen, path);
            }
            using var heading = new Font("Segoe UI Semibold", 10);
            using var detail = new Font("Segoe UI", 8.5f);
            TextRenderer.DrawText(
                g,
                title,
                heading,
                new Rectangle(S(12), S(6), Width - S(24), S(20)),
                SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Text,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
            );
            TextRenderer.DrawText(
                g,
                body,
                detail,
                new Rectangle(S(12), S(27), Width - S(24), Height - S(32)),
                SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Muted,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak
            );
        }
    }
}
