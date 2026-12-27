namespace SingularityDesktop;

internal sealed class ViewTiles : FlowLayoutPanel
{
    readonly Button[] buttons;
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
            if (value < 0 || value > 1 || value == selected)
                return;
            selected = value;
            for (int i = 0; i < 2; i++)
            {
                if (buttons[i] is DarkButton d)
                {
                    d.Selected = i == selected;
                    d.Invalidate();
                }
                buttons[i].AccessibleDescription =
                    ContextHelp.Describe(buttons[i])
                    + (i == selected ? "; selected" : "; not selected");
            }
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ViewTiles()
    {
        Width = 275;
        Height = 47;
        WrapContents = false;
        FlowDirection = FlowDirection.LeftToRight;
        Margin = new Padding(0, 2, 0, 8);
        AccessibleName = "Black hole view";
        buttons = [new DarkButton { Text = "Edge View" }, new DarkButton { Text = "Top View" }];
        for (int i = 0; i < 2; i++)
        {
            var b = buttons[i];
            int n = i;
            b.Width = 134;
            b.Height = 43;
            b.Margin = new Padding(0, 0, 5, 0);
            b.BackColor = Color.Black;
            b.ForeColor = Color.White;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(25, 25, 25);
            b.Click += (s, e) => SelectedIndex = n;
            Controls.Add(b);
        }
        SelectedIndex = 0;
    }
}
