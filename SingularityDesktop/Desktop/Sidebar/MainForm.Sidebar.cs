using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm : Form
{
    readonly DarkFlowPanel side;
    readonly Dictionary<TrackBar, Label> sliderLabels = new();

    (DarkFlowPanel, TableLayoutPanel) BuildSidebar()
    {
        var side = new DarkFlowPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = Color.FromArgb(26, 29, 35),
        };
        Controls.Add(side);
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 60,
            BackColor = side.BackColor,
        };
        var title = new Label
        {
            Text = "SINGULARITY",
            Font = new Font("Segoe UI Semibold", 15),
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Bounds = new Rectangle(54, 10, 178, 25),
            ForeColor = Theme.Text,
        };
        var subtitle = new Label
        {
            Text = "INTERACTIVE DESKTOP",
            Font = new Font("Segoe UI", 8),
            AutoSize = false,
            Bounds = new Rectangle(55, 37, 190, 17),
            ForeColor = Theme.Muted,
        };
        header.Controls.Add(subtitle);
        var logo = new PictureBox
        {
            Bounds = new Rectangle(9, 8, 42, 44),
            SizeMode = PictureBoxSizeMode.Zoom,
        };
        var iconPath = Path.Combine(AppContext.BaseDirectory, "WebWallpaper", "app-icon.png");
        if (File.Exists(iconPath))
        {
            using var img = Image.FromFile(iconPath);
            logo.Image = new Bitmap(img);
            logo.Disposed += (_, _) => logo.Image?.Dispose();
        }
        header.Controls.Add(logo);
        header.Controls.Add(title);
        var cross = new CaptionCloseButton
        {
            Location = new Point(0, 0),
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            Size = new Size(46, 32),
            BackColor = header.BackColor,
            AccessibleName = "Close settings",
            TabStop = false,
        };
        cross.Click += (s, e) => Hide();
        header.Controls.Add(cross);
        cross.BringToFront();
        var dockButton = new DockArrowButton
        {
            Size = new Size(36, 32),
            BackColor = header.BackColor,
            TabStop = false,
        };
        header.Controls.Add(dockButton);
        dockButton.BringToFront();
        void UpdateDock()
        {
            var a = Screen.PrimaryScreen!.WorkingArea;
            Bounds = new Rectangle(
                auditMode ? -4000
                    : cfg.DockLeft ? a.Left
                    : a.Right - 320,
                auditMode ? -4000 : a.Top,
                320,
                a.Height
            );
            dockButton.PointRight = cfg.DockLeft;
            dockButton.AccessibleName = cfg.DockLeft ? "Dock sidebar right" : "Dock sidebar left";
            dockButton.Invalidate();
        }
        updateDock = UpdateDock;
        dockButton.Click += (s, e) =>
        {
            cfg.DockLeft = !cfg.DockLeft;
            UpdateDock();
            save.Stop();
            save.Start();
        };
        Controls.Remove(side);
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));
        header.Dock = DockStyle.Fill;
        header.Margin = Padding.Empty;
        side.Margin = Padding.Empty;
        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(side, 0, 1);
        Controls.Add(layout);
        void PositionCaptionButtons()
        {
            cross.Location = new Point(header.ClientSize.Width - cross.Width, 0);
            dockButton.Location = new Point(cross.Left - dockButton.Width, 0);
        }
        header.SizeChanged += (s, e) => PositionCaptionButtons();
        PositionCaptionButtons();
        UpdateDock();
        return (side, layout);
    }

    Label LabelFor(string t) =>
        new()
        {
            Text = t,
            AutoSize = false,
            Width = 275,
            Height = 34,
            Font = new Font("Segoe UI Semibold", 10),
            ForeColor = Color.FromArgb(226, 222, 211),
            Margin = new Padding(0, 7, 0, 3),
        };

    Button ButtonFor(string t, Action f)
    {
        var b = new DarkButton
        {
            Name =
                t == "Auto Align" ? "AutoAlign"
                : t == "Reset to defaults" ? "ResetDefaults"
                : "",
            Text = t,
            Width = 275,
            Height = 33,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(43, 47, 55),
            ForeColor = Color.White,
            Margin = new Padding(0, 5, 0, 0),
        };
        b.Click += (s, e) =>
        {
            try
            {
                f();
            }
            catch (Exception ex)
            {
                Report(ex.Message);
            }
        };
        return b;
    }

    void WireSlider(TrackBar b)
    {
        if (b is SmoothTrackBar smooth)
            sliders.Add(smooth);
        b.MouseDown += (s, e) =>
        {
            sliderDragging = true;
            lastSliderChange = watch.Elapsed.TotalSeconds;
        };
        b.MouseUp += (s, e) =>
        {
            sliderDragging = false;
            lastSliderChange = watch.Elapsed.TotalSeconds;
            nextClearance = lastSliderChange + .22;
        };
        b.MouseCaptureChanged += (s, e) =>
        {
            if (!b.Capture)
                sliderDragging = false;
        };
    }

    TrackBar Slider(
        string name,
        int min,
        int max,
        int val,
        Action<int> set,
        string suffix = "",
        bool affectsWallpaper = true
    )
    {
        var label = LabelFor(name + "  " + val + suffix);
        label.AutoSize = false;
        label.Size = new Size(275, 23);
        label.Margin = new Padding(0, 9, 0, 2);
        var bar = new SmoothTrackBar
        {
            AccessibleName = name,
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(val, min, max),
            TickStyle = TickStyle.None,
            Width = 275,
            Height = 29,
            Margin = new Padding(0, 0, 0, 5),
        };
        WireSlider(bar);
        bar.ValueChanged += (s, e) =>
        {
            lastSliderChange = watch.Elapsed.TotalSeconds;
            set(bar.Value);
            label.Text = name + "  " + bar.Value + suffix;
            Changed(affectsWallpaper);
        };
        side.Controls.Add(label);
        side.Controls.Add(bar);
        sliderLabels.Add(bar, label);
        return bar;
    }
}
