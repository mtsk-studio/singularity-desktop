namespace SingularityDesktop;

sealed partial class MainForm
{
    sealed record AppearanceControls(
        Action ResetValues,
        Action RefreshView,
        Action RefreshMotion,
        Action RefreshVibration,
        Action RefreshRadius,
        Action UpdateVisibility
    );

    AppearanceControls BuildAppearanceControls(Action<int> openStudio)
    {
        side.Controls.Add(LabelFor("Black hole view"));
        var style = new ViewTiles();
        style.SelectedIndex = cfg.Style == "top" ? 1 : 0;
        side.Controls.Add(style);
        var radiusLabel = LabelFor("Effect radius");
        radiusLabel.AutoSize = false;
        radiusLabel.Size = new Size(275, 23);
        var radiusBar = new SmoothTrackBar
        {
            AccessibleName = "Effect radius",
            Minimum = 35,
            Maximum = 500,
            TickStyle = TickStyle.None,
            Width = 275,
            Height = 29,
        };
        bool refresh = false;
        void RefreshRadius()
        {
            refresh = true;
            var r = cfg.EffectiveRadius(screen.Width);
            if (radiusBar.Value != r)
                radiusBar.Value = r;
            radiusBar.Enabled = true;
            var label = "Effect radius  " + r + " px";
            if (radiusLabel.Text != label)
                radiusLabel.Text = label;
            refresh = false;
        }
        refreshRadiusControl = RefreshRadius;
        var zoomBar = Slider(
            "Black hole size",
            100,
            250,
            cfg.Zoom,
            v =>
            {
                cfg.Zoom = v;
            },
            "%"
        );
        var rotationGroup = new EdgeRotationControl(cfg.Rotation, LabelFor)
        {
            Visible = cfg.Style == "edge",
        };
        var rotationBar = rotationGroup.Slider;
        WireSlider(rotationBar);
        rotationBar.ValueChanged += (s, e) =>
        {
            lastSliderChange = watch.Elapsed.TotalSeconds;
            cfg.Rotation = rotationBar.Value;
            Changed();
        };
        side.Controls.Add(rotationGroup);
        var starsBar = Slider("Star count", 0, 10000, cfg.Stars, v => cfg.Stars = v);
        var orbitCheck = new PremiumSwitch
        {
            Text = "Animate stars",
            Checked = cfg.OrbitStars,
            AutoSize = false,
            Width = 275,
            Height = 34,
            ForeColor = Color.FromArgb(226, 222, 211),
        };
        orbitCheck.CheckedChanged += (s, e) =>
        {
            cfg.OrbitStars = orbitCheck.Checked;
            Changed();
        };
        side.Controls.Add(orbitCheck);
        var realisticCheck = new PremiumSwitch
        {
            Text = "Nebula",
            Checked = cfg.RealisticSpace,
            AutoSize = false,
            Width = 275,
            Height = 34,
            ForeColor = Color.FromArgb(226, 222, 211),
        };
        var debrisCheck = new PremiumSwitch
        {
            Text = "Debris",
            Checked = cfg.SpaceDebris,
            AutoSize = false,
            Width = 275,
            Height = 34,
            ForeColor = Color.FromArgb(226, 222, 211),
        };
        realisticCheck.CheckedChanged += (s, e) =>
        {
            if (rebindingDefaults)
                return;
            cfg.RealisticSpace = realisticCheck.Checked;
            Changed();
        };
        debrisCheck.CheckedChanged += (s, e) =>
        {
            if (rebindingDefaults)
                return;
            cfg.SpaceDebris = debrisCheck.Checked;
            Changed();
        };
        side.Controls.Add(realisticCheck);
        side.Controls.Add(debrisCheck);
        var topStarSpeedBar = Slider(
            "Top view star speed",
            0,
            300,
            cfg.TopStarSpeed,
            v => cfg.TopStarSpeed = v,
            "%"
        );
        var edgeStarSpeedBar = Slider(
            "Edge view star speed",
            0,
            300,
            cfg.EdgeStarSpeed,
            v => cfg.EdgeStarSpeed = v,
            "%"
        );
        var topSpeedBar = Slider(
            "Top view disc speed",
            25,
            200,
            cfg.TopSpeed,
            v => cfg.TopSpeed = v,
            "%"
        );
        var edgeSpeedBar = Slider(
            "Edge view light-bending speed",
            25,
            200,
            cfg.EdgeSpeed,
            v => cfg.EdgeSpeed = v,
            "%"
        );
        var visualStudio = ButtonFor("Visual customization", () => openStudio(0));
        side.Controls.Add(visualStudio);
        side.Controls.Add(ButtonFor("Auto Align", () =>
            {
                dot.Stop();
                cfg.Align();
                RefreshRadius();
                Changed();
                cfg.Save();
                Report("Capture centered at 50% / 50%; radius unchanged: " + cfg.Radius + " px.");
            }));
        WireSlider(radiusBar);
        radiusBar.ValueChanged += (s, e) =>
        {
            if (refresh)
                return;
            lastSliderChange = watch.Elapsed.TotalSeconds;
            cfg.Radius = radiusBar.Value;
            radiusLabel.Text = "Effect radius  " + cfg.Radius + " px";
            Changed();
        };

        var note = new Panel
        {
            Width = 275,
            Height = 66,
            BackColor = Color.FromArgb(38, 36, 32),
            Margin = new Padding(0, 7, 0, 3),
        };
        note.Paint += (s, e) =>
        {
            using var br = new SolidBrush(Color.FromArgb(214, 178, 111));
            e.Graphics.FillRectangle(br, 0, 0, 3, note.Height);
        };
        note.Controls.Add(
            new Label
            {
                Text = "MOVE THE EFFECT CIRCLE",
                Bounds = new Rectangle(10, 5, 258, 17),
                ForeColor = Color.FromArgb(242, 208, 146),
                Font = new Font("Segoe UI Semibold", 8.5f),
            }
        );
        note.Controls.Add(
            new Label
            {
                Text =
                    "Right-click or double-click the center dot to move. Repeat either action to lock.",
                Bounds = new Rectangle(10, 23, 258, 40),
                ForeColor = Color.FromArgb(233, 223, 204),
                Font = new Font("Segoe UI", 9),
            }
        );
        side.Controls.Add(note);
        side.Controls.Add(radiusLabel);
        side.Controls.Add(radiusBar);
        RefreshRadius();
        side.Controls.Add(LabelFor("Effect color"));
        var effectColor = new RoundedChoices(["White", "Icon-based color"])
        {
            Width = 275,
            AccessibleName = "Effect color",
        };
        effectColor.SelectedIndex = cfg.WhiteEffect ? 0 : 1;
        effectColor.SelectedIndexChanged += (s, e) =>
        {
            cfg.WhiteEffect = effectColor.SelectedIndex == 0;
            Changed();
        };
        side.Controls.Add(effectColor);
        void UpdateViewControls()
        {
            side.SuspendLayout();
            bool top = cfg.Style == "top";
            rotationGroup.Visible = !top;
            topSpeedBar.Visible = sliderLabels[topSpeedBar].Visible = top;
            edgeSpeedBar.Visible = sliderLabels[edgeSpeedBar].Visible = !top;
            topStarSpeedBar.Visible = sliderLabels[topStarSpeedBar].Visible = top;
            edgeStarSpeedBar.Visible = sliderLabels[edgeStarSpeedBar].Visible = !top;
            side.ResumeLayout(true);
        }
        UpdateViewControls();
        void RefreshAppearanceControls()
        {
            var prior = rebindingDefaults;
            rebindingDefaults = true;
            try
            {
                style.SelectedIndex = cfg.Style == "top" ? 1 : 0;
                zoomBar.Value = cfg.Zoom;
                rotationBar.Value = cfg.Rotation;
                starsBar.Value = cfg.Stars;
                orbitCheck.Checked = cfg.OrbitStars;
                realisticCheck.Checked = cfg.RealisticSpace;
                debrisCheck.Checked = cfg.SpaceDebris;
                UpdateViewControls();
                RefreshRadius();
            }
            finally
            {
                rebindingDefaults = prior;
            }
        }
        style.SelectedIndexChanged += (s, e) =>
        {
            if (rebindingDefaults)
                return;
            var next = style.SelectedIndex == 1 ? "top" : "edge";
            if (next == cfg.Style)
                return;
            if (
                devour?.Busy == true
                || captures.Count != 0
                || Surfaces().Any(w => w.View.Playing || w.View.Hold)
            )
            {
                RefreshAppearanceControls();
                Report("Finish the current animation before switching views.");
                return;
            }
            Reset();
            if (cfg.PreviewBaseline != null && studioWindow != null)
            {
                ViewAppearance.Switch(cfg.PreviewBaseline, next);
                if (studioRuntime != null)
                    ViewAppearance.Switch(studioRuntime, next);
                studioWindow.SwitchSidebarView(next);
            }
            ViewAppearance.Switch(cfg, next);
            RefreshAppearanceControls();
            Changed();
            cfg.Save();
        };
        var vibrationButton = new PremiumSwitch
        {
            Text = "Black hole vibration",
            Checked = cfg.Vibration,
            AccessibleName = "Toggle black hole vibration",
            Width = 275,
            Height = 34,
            Margin = new Padding(0, 4, 0, 3),
        };
        void UpdateVibration()
        {
            vibrationButton.Checked = cfg.Vibration;
        }
        vibrationButton.CheckedChanged += (s, e) =>
        {
            cfg.Vibration = vibrationButton.Checked;
            Changed();
        };
        side.Controls.Add(vibrationButton);

        void ResetValues()
        {
            orbitCheck.Checked = cfg.OrbitStars;
            topSpeedBar.Value = cfg.TopSpeed;
            edgeSpeedBar.Value = cfg.EdgeSpeed;
            topStarSpeedBar.Value = cfg.TopStarSpeed;
            edgeStarSpeedBar.Value = cfg.EdgeStarSpeed;
            style.SelectedIndex = 0;
            zoomBar.Value = cfg.Zoom;
            rotationBar.Value = cfg.Rotation;
            starsBar.Value = cfg.Stars;
            realisticCheck.Checked = cfg.RealisticSpace;
            debrisCheck.Checked = cfg.SpaceDebris;
            effectColor.SelectedIndex = cfg.WhiteEffect ? 0 : 1;
        }

        void RefreshMotion()
        {
            topSpeedBar.Value = cfg.TopSpeed;
            edgeSpeedBar.Value = cfg.EdgeSpeed;
            topStarSpeedBar.Value = cfg.TopStarSpeed;
            edgeStarSpeedBar.Value = cfg.EdgeStarSpeed;
            effectColor.SelectedIndex = cfg.WhiteEffect ? 0 : 1;
        }

        return new(
            ResetValues,
            RefreshAppearanceControls,
            RefreshMotion,
            UpdateVibration,
            RefreshRadius,
            UpdateViewControls
        );
    }
}
