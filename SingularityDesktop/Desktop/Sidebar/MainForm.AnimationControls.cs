namespace SingularityDesktop;

sealed partial class MainForm
{
    sealed record AnimationControls(
        Control DevourPanel,
        Control WindowCloseCheck,
        Action RefreshDevour,
        Action RefreshWindowClose
    );

    AnimationControls BuildAnimationControls()
    {
        var devourPanel = new Panel
        {
            Width = 275,
            Height = 126,
            BackColor = Color.FromArgb(38, 41, 48),
            Visible = true,
            Margin = new Padding(0, 3, 0, 3),
        };
        var devourCheck = new PremiumSwitch
        {
            Text = "Enable Devour",
            Checked = cfg.DevourEnabled,
            AutoSize = false,
            Width = 255,
            Height = 28,
            Location = new Point(10, 3),
            ForeColor = Color.FromArgb(226, 222, 211),
            AccessibleName = "Enable Devour shortcut",
        };
        devourPanel.Controls.Add(devourCheck);
        devourPanel.Height = 36;
        side.Controls.Add(devourPanel);
        var shortcutModes = ButtonFor("Behavior shortcuts", EditModeShortcuts);
        side.Controls.Add(shortcutModes);
        devourCheck.CheckedChanged += (s, e) =>
        {
            cfg.DevourEnabled = devourCheck.Checked;
            UpdateDevourHotkey(true);
            Changed();
        };
        var devourSpeed = Slider(
            "Classic animation speed",
            50,
            200,
            cfg.DevourSpeed,
            v => cfg.DevourSpeed = Config.NormalizeDevourSpeed(v),
            "%",
            false
        );
        ((SmoothTrackBar)devourSpeed).PointerStep = 25;
        devourSpeed.SmallChange = 25;
        devourSpeed.LargeChange = 25;
        devourSpeed.AccessibleName = "Devour animation speed";
        devourSpeed.ValueChanged += (s, e) =>
        {
            int normalized = Config.NormalizeDevourSpeed(devourSpeed.Value);
            if (devourSpeed.Value != normalized)
                devourSpeed.Value = normalized;
        };
        var behaviorLabel = LabelFor("Devour behavior");
        side.Controls.Add(behaviorLabel);
        var behavior = new DevourBehaviorGuide() { Width = 275 };
        side.Controls.Add(behavior);
        int behaviorAt = side.Controls.GetChildIndex(sliderLabels[devourSpeed]);
        side.Controls.SetChildIndex(behaviorLabel, behaviorAt);
        side.Controls.SetChildIndex(behavior, behaviorAt + 1);

        var shutdownDuration = Slider(
            "Shutdown absorption duration",
            4,
            15,
            cfg.ShutdownDevourSeconds,
            v => cfg.ShutdownDevourSeconds = v,
            " sec",
            false
        );
        void RefreshDevourMode()
        {
            shortcutModes.Enabled = true;
            devourSpeed.Enabled = cfg.DevourEnabled;
            behavior.Enabled = true;
            shutdownDuration.Enabled = true;
        }
        devourCheck.CheckedChanged += (s, e) =>
        {
            if (!cfg.DevourEnabled)
            {
                devourQueued = false;
                if (devour?.Busy == true && devour.ActiveMode == DevourMode.Classic)
                    devour.End("Classic Devour disabled.");
                if (!cfg.DevourModeBindings.ContainsKey(DevourMode.Shutdown))
                {
                    var previous = devour;
                    devour = null;
                    previous?.Dispose();
                }
            }
            RefreshDevourMode();
        };
        RefreshDevourMode();
        var windowCloseCheck = new PremiumSwitch
        {
            Text = "Black hole window closing",
            AccessibleName = "Black hole window closing",
            Checked = cfg.WindowCloseEnabled,
            AutoSize = false,
            Width = 275,
            Height = 36,
            Margin = new Padding(0, 7, 0, 3),
        };
        side.Controls.Add(windowCloseCheck);
        var windowCloseSpeed = Slider(
            "Normal window speed",
            1,
            200,
            cfg.WindowCloseSpeed,
            v =>
            {
                cfg.WindowCloseSpeed = v;
                cfg.WindowCloseCurveVersion = 1;
            },
            "%",
            false
        );
        windowCloseSpeed.Enabled = cfg.WindowCloseEnabled;
        var maximizedCloseSpeed = Slider(
            "Maximized Devour speed",
            35,
            200,
            Math.Clamp(cfg.MaximizedCloseSpeed, 35, 200),
            v => cfg.MaximizedCloseSpeed = v,
            "%",
            false
        );
        maximizedCloseSpeed.Enabled = cfg.WindowCloseEnabled;
        bool windowCloseSync = false;
        void ApplyWindowClose(bool requested, CloseFrameStore? prepared = null)
        {
            if (windowCloseSync || windowClose == null)
            {
                prepared?.Dispose();
                return;
            }
            windowCloseSync = true;
            try
            {
                bool active = windowClose.SetEnabled(EffectsActive && requested, prepared);
                if (!EffectsActive)
                    active = requested;
                cfg.WindowCloseEnabled = active;
                windowCloseCheck.Checked = active;
                windowCloseCheck.Invalidate();
                windowCloseSpeed.Enabled = active;
                maximizedCloseSpeed.Enabled = active;
                if (requested && !active)
                    Report("Window closing animation could not start; check the activity log.");
                else
                    Report(
                        active
                            ? "Black hole window closing enabled."
                            : "Black hole window closing disabled."
                    );
                Changed();
            }
            finally
            {
                windowCloseSync = false;
            }
        }
        windowCloseCheck.CheckedChanged += (s, e) => ApplyWindowClose(windowCloseCheck.Checked);

        void RefreshDevour()
        {
            devourCheck.Checked = cfg.DevourEnabled;
            devourSpeed.Value = cfg.DevourSpeed;
            shutdownDuration.Value = cfg.ShutdownDevourSeconds;
            RefreshDevourMode();
        }

        void RefreshWindowClose()
        {
            windowCloseCheck.Checked = cfg.WindowCloseEnabled;
            windowCloseSpeed.Value = cfg.WindowCloseSpeed;
            maximizedCloseSpeed.Value = Math.Clamp(cfg.MaximizedCloseSpeed, 35, 200);
        }

        return new(devourPanel, windowCloseCheck, RefreshDevour, RefreshWindowClose);
    }
}
