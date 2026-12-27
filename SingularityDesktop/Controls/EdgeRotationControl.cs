namespace SingularityDesktop;

internal sealed class EdgeRotationControl : Panel
{
    internal SmoothTrackBar Slider { get; }

    internal EdgeRotationControl(int rotation, Func<string, Label> createLabel)
    {
        Width = 275;
        Height = 56;
        Margin = new Padding(0, 4, 0, 0);

        static string Caption(int value) => "Edge rotation  " + value + " degrees";
        var label = createLabel(Caption(rotation));
        label.AutoSize = false;
        label.Size = new Size(275, 23);
        label.Location = new Point(0, 0);
        Controls.Add(label);

        Slider = new SmoothTrackBar
        {
            AccessibleName = "Edge rotation",
            Minimum = 0,
            Maximum = 360,
            Value = rotation,
            TickStyle = TickStyle.None,
            Width = 275,
            Height = 29,
            Location = new Point(0, 23),
            SmallChange = 1,
            LargeChange = 15,
        };
        Slider.ValueChanged += (_, _) => label.Text = Caption(Slider.Value);
        Controls.Add(Slider);
    }
}
