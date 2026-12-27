namespace SingularityDesktop;

sealed partial class MainForm
{
    sealed record SoundControls(
        Control First,
        Action RefreshVolumes,
        Action RefreshWindow,
        Action RefreshBlast
    );

    SoundControls BuildSoundControls()
    {
        var soundCheck = new PremiumSwitch
        {
            Text = "Devour sound effects",
            Checked = cfg.SoundEnabled,
            AutoSize = false,
            Width = 275,
            Height = 34,
            ForeColor = Color.FromArgb(226, 222, 211),
            Margin = new Padding(0, 7, 0, 3),
        };
        soundCheck.CheckedChanged += (s, e) =>
        {
            cfg.SoundEnabled = soundCheck.Checked;
            devour?.ConfigureAudio(cfg);
            Changed();
        };
        side.Controls.Add(soundCheck);
        var soundVolume = Slider(
            "Devour volume",
            0,
            100,
            cfg.SoundVolume,
            v =>
            {
                cfg.SoundVolume = v;
                devour?.ConfigureAudio(cfg);
            },
            "%",
            false
        );
        side.Controls.Add(LabelFor("Restoration explosion"));
        var blastChoice = new RoundedChoices(
            ["Sound 1", "Sound 2"],
            ["Explosion FX", "Large Realistic Explosion 08"]
        )
        {
            Width = 275,
            AccessibleName = "Restoration explosion sound",
        };
        blastChoice.SelectedIndex = cfg.DevourBlast == 2 ? 1 : 0;
        blastChoice.SelectedIndexChanged += (s, e) =>
        {
            cfg.DevourBlast = blastChoice.SelectedIndex == 1 ? 2 : 1;
            Changed();
        };
        side.Controls.Add(blastChoice);
        soundVolume.Enabled = blastChoice.Enabled = soundCheck.Checked;
        soundCheck.CheckedChanged += (s, e) =>
            soundVolume.Enabled = blastChoice.Enabled = soundCheck.Checked;
        var iconSoundCheck = new PremiumSwitch
        {
            Text = "Icon interaction sounds",
            Checked = cfg.IconSoundEnabled,
            AutoSize = false,
            Width = 275,
            Height = 34,
            ForeColor = Color.FromArgb(226, 222, 211),
            Margin = new Padding(0, 7, 0, 3),
        };
        iconSoundCheck.CheckedChanged += (s, e) =>
        {
            cfg.IconSoundEnabled = iconSoundCheck.Checked;
            SyncIconAudio();
            Changed();
        };
        side.Controls.Add(iconSoundCheck);
        var iconSoundVolume = Slider(
            "Icon interaction volume",
            0,
            100,
            cfg.IconSoundVolume,
            v =>
            {
                cfg.IconSoundVolume = v;
                SyncIconAudio();
            },
            "%"
        );
        iconSoundVolume.Enabled = iconSoundCheck.Checked;
        iconSoundCheck.CheckedChanged += (s, e) => iconSoundVolume.Enabled = iconSoundCheck.Checked;
        var windowSoundCheck = new PremiumSwitch
        {
            Text = "Window closing sound",
            AccessibleName = "Window closing sound",
            Checked = cfg.WindowCloseSoundEnabled,
            AutoSize = false,
            Width = 275,
            Height = 36,
            Margin = new Padding(0, 7, 0, 3),
        };
        side.Controls.Add(windowSoundCheck);
        var windowSoundVolume = Slider(
            "Window closing volume",
            0,
            100,
            cfg.WindowCloseSoundVolume,
            v =>
            {
                cfg.WindowCloseSoundVolume = v;
                windowClose?.ConfigureAudio(cfg.WindowCloseSoundEnabled, v);
            },
            "%",
            false
        );
        windowSoundVolume.Enabled = cfg.WindowCloseSoundEnabled;
        windowSoundCheck.CheckedChanged += (s, e) =>
        {
            cfg.WindowCloseSoundEnabled = windowSoundCheck.Checked;
            windowSoundVolume.Enabled = cfg.WindowCloseSoundEnabled;
            windowClose?.ConfigureAudio(cfg.WindowCloseSoundEnabled, cfg.WindowCloseSoundVolume);
            Changed();
        };

        void RefreshVolumes()
        {
            soundCheck.Checked = cfg.SoundEnabled;
            soundVolume.Value = cfg.SoundVolume;
            iconSoundCheck.Checked = cfg.IconSoundEnabled;
            iconSoundVolume.Value = cfg.IconSoundVolume;
        }

        void RefreshWindow()
        {
            windowSoundCheck.Checked = cfg.WindowCloseSoundEnabled;
            windowSoundVolume.Value = cfg.WindowCloseSoundVolume;
        }

        void RefreshBlast() => blastChoice.SelectedIndex = cfg.DevourBlast == 2 ? 1 : 0;

        return new(soundCheck, RefreshVolumes, RefreshWindow, RefreshBlast);
    }
}
