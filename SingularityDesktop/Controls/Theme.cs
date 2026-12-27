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
