using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

// Native button choices: a single selected value, with original settings event wiring.
internal sealed class RoundedChoices : Panel
{
    readonly DarkButton[] buttons;
    readonly string[] descriptions;
    int selected = -1;
    public event EventHandler? SelectedIndexChanged;

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden
    )]
    public int SelectedIndex
    {
        get => selected;
        set
        {
            if (value < 0 || value >= buttons.Length || value == selected)
                return;
            selected = value;
            for (int i = 0; i < buttons.Length; i++)
            {
                var b = buttons[i];
                b.Selected = i == selected;
                b.AccessibleDescription =
                    ContextHelp.Describe(b) + (b.Selected ? "; selected" : "; not selected");
                b.Invalidate();
            }
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public RoundedChoices(string[] labels, string[]? detail = null)
    {
        if (labels.Length < 2 || labels.Length > 5)
            throw new ArgumentOutOfRangeException(nameof(labels));
        descriptions = detail ?? labels;
        buttons = new DarkButton[labels.Length];
        Width = 275;
        Margin = new Padding(0, 3, 0, 8);
        BackColor = Theme.Surface;
        TabStop = false;
        AccessibleRole = AccessibleRole.Grouping;
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            var b = new DarkButton
            {
                Text = labels[i],
                AccessibleName = descriptions[i],
                Font = new Font("Segoe UI", 9),
                Margin = Padding.Empty,
            };
            buttons[i] = b;
            b.Click += (s, e) => SelectedIndex = index;
            Controls.Add(b);
        }
        Arrange();
        SelectedIndex = 0;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (buttons != null)
            Arrange();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        if (buttons != null)
            Arrange();
    }

    void Arrange()
    {
        int gap = Math.Max(4, (int)Math.Round(7 * DeviceDpi / 96f)),
            height = Math.Max(32, (int)Math.Round(38 * DeviceDpi / 96f)),
            w = Math.Max(1, (Width - gap) / 2);
        int rows = (buttons.Length + 1) / 2;
        int total = rows * height + (rows - 1) * gap;
        if (Height != total)
            Height = total;
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i] == null)
                continue;
            int column = i % 2,
                row = i / 2;
            buttons[i]
                .SetBounds(
                    column == 0 ? 0 : w + gap,
                    row * (height + gap),
                    i == buttons.Length - 1 && buttons.Length == 5 ? Width
                        : column == 0 ? w
                        : Math.Max(1, Width - w - gap),
                    height
                );
        }
    }
}
