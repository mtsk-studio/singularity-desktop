using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

// Each settings group owns its expansion state; no selection or focus event changes it.
internal sealed class SettingsSection : FlowLayoutPanel
{
    readonly SectionHeader header;
    readonly FlowLayoutPanel body;
    internal bool Expanded { get; private set; }

    internal SettingsSection(
        string title,
        string description,
        int width,
        IEnumerable<Control> members
    )
    {
        Width = width;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FlowDirection = FlowDirection.TopDown;
        WrapContents = false;
        Margin = new Padding(0, 0, 0, 7);
        Padding = Padding.Empty;
        BackColor = Theme.Surface;
        header = new SectionHeader(title, description)
        {
            Width = width,
            Height = 54,
            Margin = Padding.Empty,
        };
        body = new FlowLayoutPanel
        {
            Width = width,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = new Padding(0, 5, 0, 3),
            Padding = Padding.Empty,
            Visible = false,
        };
        foreach (var control in members)
        {
            var margin = control.Margin;
            control.Margin = new Padding(0, margin.Top, 0, margin.Bottom);
            body.Controls.Add(control);
        }
        Controls.Add(header);
        Controls.Add(body);
        header.Click += (s, e) => SetExpanded(!Expanded);
        SetExpanded(false);
    }

    internal void SetExpanded(bool expanded)
    {
        if (Expanded == expanded && header.Expanded == expanded)
            return;
        SuspendLayout();
        try
        {
            Expanded = expanded;
            header.SetExpanded(expanded);
            body.Visible = expanded;
        }
        finally
        {
            ResumeLayout(true);
        }
    }

    internal Button Header => header;
    internal Control Body => body;
}
