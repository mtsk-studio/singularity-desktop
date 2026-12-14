using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm : Form
{
    UpdateController ArrangeSections(
        TableLayoutPanel layout,
        Control soundCheck,
        Control devourPanel,
        Control windowCloseCheck,
        Control binCheck,
        Control resetDefaults
    )
    {
        var controls = side.Controls.Cast<Control>().ToList();
        int At(Control c) => controls.IndexOf(c);
        int auto = At(controls.First(c => c is Button b && b.Text == "Auto Align")),
            sound = At(soundCheck),
            devour = At(devourPanel),
            window = At(windowCloseCheck),
            bin = At(binCheck),
            advanced = At(
                controls.First(c => c is Button b && b.Text.StartsWith("Performance & Graphics"))
            ),
            active = At(activation);
        var groups = new List<SettingsSection>();
        IEnumerable<Control> Slice(int from, int to) => controls.Skip(from).Take(to - from);
        side.SuspendLayout();
        side.Controls.Clear();
        var overview = new Label
        {
            Text = "Make space yours.",
            Width = 275,
            Height = 25,
            Font = new Font("Segoe UI Semibold", 12),
            ForeColor = Theme.Text,
            Margin = new Padding(0, 0, 0, 2),
        };
        var overviewHint = new Label
        {
            Text = "Choose a category to customize your desktop.",
            Width = 275,
            Height = 35,
            Font = new Font("Segoe UI", 9),
            ForeColor = Theme.Muted,
            Margin = new Padding(0, 0, 0, 9),
        };
        side.Controls.Add(overview);
        side.Controls.Add(overviewHint);
        void Group(string name, string description, IEnumerable<Control> members)
        {
            var group = new SettingsSection(name, description, 275, members);
            groups.Add(group);
            side.Controls.Add(group);
        }
        Group("Appearance", "View, size, stars and motion", Slice(0, auto));
        Group("Gravity & Capture", "Effect area and icon behavior", Slice(auto, sound));
        Group("Devour", "Desktop absorption and shortcut", Slice(devour, window));
        Group("Window effects", "Black-hole window closing", Slice(window, bin));
        Group("Sound", "Independent audio and volume", Slice(sound, devour));
        Group("Recycle Bin", "Artwork and placement", Slice(bin, advanced));
        Group(
            "Advanced",
            "Performance, displays and system",
            Slice(advanced, active)
                .Concat(controls.Skip(active + 1).Where(c => c != resetDefaults))
                .Append(resetDefaults)
        );
        collapseSettings = () =>
        {
            side.SuspendLayout();
            try
            {
                foreach (var group in groups)
                    group.SetExpanded(false);
            }
            finally
            {
                side.ResumeLayout(true);
                side.ScrollTo(0);
            }
        };
        side.ResumeLayout(true);
        var footer = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = new Padding(14, 5, 30, 10),
            BackColor = Theme.Surface,
        };
        activation.Dock = DockStyle.Fill;
        activation.Margin = Padding.Empty;
        activation.Height = 42;
        activation.Name = "WallpaperActivation";
        resetDefaults.AccessibleDescription = "Confirm before restoring all application settings";
        var buttons = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        var updateButton = new DarkButton
        {
            Text = "Check for updates",
            Name = "CheckForUpdates",
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 6),
            AccessibleName = "Check for updates",
        };
        var updater = new UpdateController(
            updateButton,
            Report,
            () =>
                !closing
                && !updating
                && studioWindow == null
                && this.devour?.Busy != true
                && captures.Count == 0
                && !radiusHandle.Moving
                && !sliderDragging
                && Surfaces().All(w => !w.View.Playing),
            auditMode
        );
        buttons.Controls.Add(updateButton, 0, 0);
        buttons.Controls.Add(activation, 0, 1);
        footer.Controls.Add(buttons);
        layout.Controls.Add(footer, 0, 2);
        return updater;
    }
}
