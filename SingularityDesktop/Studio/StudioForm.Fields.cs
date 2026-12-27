namespace SingularityDesktop;

internal sealed partial class StudioForm
{
    void RefreshEngine()
    {
        if (engineLabel == null || engineLabel.IsDisposed || display.SelectedIndex < 0)
            return;
        var key = displays[display.SelectedIndex].Key;
        var active = getStatus?.Invoke(key) ?? "";
        if (qualityStatus != null && !qualityStatus.IsDisposed)
        {
            qualityStatus.Text = getQualityStatus?.Invoke(key) ?? "";
            qualityStatus.Visible = qualityStatus.Text.Length > 0;
        }
        engineLabel.Visible = !string.IsNullOrEmpty(active);
        engineLabel.Text = "GPU: " + active;
    }

    void Slider(
        string name,
        int value,
        int lo,
        int hi,
        Action<int> set,
        string suffix,
        int tick,
        string description
    )
    {
        var panel = new Panel
        {
            Width = 592,
            Height = 88,
            Margin = new Padding(0, 0, 0, 6),
        };
        var label = new Label
        {
            Text = name,
            Left = 0,
            Top = 2,
            Width = 400,
            Height = 24,
        };
        var desc = new Label
        {
            Text = description,
            Left = 0,
            Top = 26,
            Width = 580,
            Height = 23,
            ForeColor = Color.Silver,
            Font = new Font("Segoe UI", 9),
        };
        var number = new Label
        {
            Text = value + suffix,
            TextAlign = ContentAlignment.MiddleRight,
            Left = 445,
            Top = 2,
            Width = 136,
            Height = 24,
            ForeColor = Color.FromArgb(240, 217, 177),
        };
        var bar = new SmoothTrackBar
        {
            AccessibleName = name,
            Minimum = lo,
            Maximum = hi,
            Value = Math.Clamp(value, lo, hi),
            TickStyle = TickStyle.None,
            SmallChange = tick,
            LargeChange = tick * 4,
            Left = 0,
            Top = 49,
            Width = 580,
            Height = 35,
            AutoSize = false,
        };
        bar.ValueChanged += (s, e) =>
        {
            number.Text = bar.Value + suffix;
            set(bar.Value);
            QueuePreview();
        };
        panel.Controls.Add(label);
        panel.Controls.Add(number);
        panel.Controls.Add(desc);
        panel.Controls.Add(bar);
        fields.Controls.Add(panel);
    }

    void Number(string name, int value, int lo, int hi, Action<int> set, int step = 1)
    {
        var row = new FlowLayoutPanel
        {
            Width = 462,
            Height = 37,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, 4),
        };
        row.Controls.Add(
            new Label
            {
                Text = name,
                Width = 280,
                Height = 30,
                TextAlign = ContentAlignment.MiddleLeft,
            }
        );
        var n = new NumericUpDown
        {
            Minimum = lo,
            Maximum = hi,
            Increment = step,
            Value = Math.Clamp(value, lo, hi),
            Width = 146,
            BackColor = Color.FromArgb(38, 42, 49),
            ForeColor = Color.White,
        };
        n.ValueChanged += (s, e) =>
        {
            set((int)n.Value);
            QueuePreview();
        };
        row.Controls.Add(n);
        fields.Controls.Add(row);
    }

    void Choose(
        string name,
        string value,
        string[] values,
        Action<string> set,
        string[]? labels = null,
        bool enabled = true
    )
    {
        if (values.Length is >= 2 and <= 4 && name != "Graphics adapter")
        {
            fields.Controls.Add(
                new Label
                {
                    Text = name,
                    Width = 592,
                    Height = 25,
                    Margin = new Padding(0, 7, 0, 2),
                }
            );
            var choices = new RoundedChoices(labels ?? values)
            {
                Width = 592,
                AccessibleName = name,
                Enabled = enabled,
            };
            choices.SelectedIndex = Math.Max(0, Array.IndexOf(values, value));
            choices.SelectedIndexChanged += (s, e) =>
            {
                set(values[choices.SelectedIndex]);
                QueuePreview();
            };
            fields.Controls.Add(choices);
            return;
        }
        var row = new FlowLayoutPanel
        {
            Width = 592,
            Height = 45,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, 6),
        };
        row.Controls.Add(
            new Label
            {
                Text = name,
                Width = 200,
                Height = 36,
                TextAlign = ContentAlignment.MiddleLeft,
            }
        );
        var c = new DarkComboBox
        {
            Width = 365,
            AccessibleName = name,
            Enabled = enabled,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Color.FromArgb(38, 42, 49),
            ForeColor = Color.White,
        };
        c.Items.AddRange((labels ?? values).Cast<object>().ToArray());
        if (name == "GPU quality")
        {
            qualityBox = c;
            // An adaptive result can arrive while the list is open. Wait for the
            // user to commit or cancel before synchronizing the closed field.
            c.DropDownClosed += (_, _) =>
            {
                if (!c.IsDisposed && c.IsHandleCreated)
                    c.BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (!c.IsDisposed && !c.DroppedDown && c == qualityBox)
                                    c.SelectedIndex = Array.IndexOf(values, current.Quality);
                            }
                        )
                    );
            };
        }
        c.SelectedIndex = Math.Max(0, Array.IndexOf(values, value));
        c.SelectionChangeCommitted += (s, e) =>
        {
            if (c.SelectedIndex >= 0)
            {
                set(values[c.SelectedIndex]);
                QueuePreview();
            }
        };
        row.Controls.Add(c);
        fields.Controls.Add(row);
    }

    void Check(string name, bool value, Action<bool> set)
    {
        var c = new PremiumSwitch
        {
            Text = name,
            Checked = value,
            Width = 580,
            Height = 36,
            ForeColor = Color.White,
        };
        c.CheckedChanged += (s, e) =>
        {
            set(c.Checked);
            QueuePreview();
        };
        fields.Controls.Add(c);
    }
}
