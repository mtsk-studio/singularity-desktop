namespace SingularityDesktop;

internal sealed partial class StudioForm
{
    string? PresetName(string initial)
    {
        using var dialog = new Form
        {
            Text = "Personal preset",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            ClientSize = new Size(360, 138),
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
        };
        var label = new Label
        {
            Text = "Preset name",
            Location = new Point(15, 12),
            AutoSize = true,
        };
        var input = new TextBox
        {
            Text = initial,
            MaxLength = 60,
            Location = new Point(15, 38),
            Width = 330,
        };
        var save = Button("Save", () =>
        {
            if (string.IsNullOrWhiteSpace(input.Text))
                return;
            dialog.DialogResult = DialogResult.OK;
            dialog.Close();
        });
        save.Location = new Point(218, 88);
        var cancel = Button("Cancel", () =>
        {
            dialog.DialogResult = DialogResult.Cancel;
            dialog.Close();
        });
        cancel.Location = new Point(82, 88);
        dialog.Controls.AddRange([label, input, save, cancel]);
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;
        Theme.Apply(dialog);
        input.SelectAll();
        return dialog.ShowDialog(this) == DialogResult.OK ? input.Text.Trim() : null;
    }

    WallpaperProfile AppliedProfile(string key)
    {
        var cfg = sourceConfig.PreviewBaseline ?? sourceConfig;
        return string.Equals(key, primaryKey, StringComparison.OrdinalIgnoreCase)
                ? WallpaperProfile.From(cfg)
            : cfg.DisplayProfiles.TryGetValue(key, out var value) ? Clone(value)
            : new WallpaperProfile();
    }

    void PersonalRows(WallpaperProfile p, bool primary)
    {
        Header("Personal presets");
        Explain(
            "Save up to three named presets from the last applied settings. Personal presets remember both views; they cannot authorize startup, destructive capture or shell changes."
        );
        string key = displays[display.SelectedIndex].Key;
        for (int slot = 1; slot <= PersonalPresets.Count; slot++)
        {
            int n = slot;
            var name = PersonalPresets.Name(n);
            if (name == null)
            {
                fields.Controls.Add(Button("+ Add preset " + n, () =>
                    {
                        var entered = PresetName("Preset " + n);
                        if (entered != null)
                        {
                            PersonalPresets.Save(n, entered, AppliedProfile(key));
                            Build();
                        }
                    }));
                continue;
            }
            var title = new Label
            {
                Text = n + "  /  " + name,
                AutoSize = true,
                MaximumSize = new Size(560, 0),
                ForeColor = Theme.Text,
            };
            fields.Controls.Add(title);
            var actions = new FlowLayoutPanel
            {
                Width = 590,
                Height = 44,
                WrapContents = false,
                Margin = new Padding(0, 0, 0, 5),
            };
            var load = Button("Use preset", () =>
            {
                var loaded = PersonalPresets.Load(n);
                loaded.GpuAdapter = p.GpuAdapter;
                loaded.Enabled = p.Enabled;
                loaded.CaptureEnabled = p.CaptureEnabled;
                loaded.Mode = p.Mode;
                profiles[key] = loaded;
                if (!primary)
                    secondary[key] = loaded;
                current = loaded;
                Build();
                PreviewNow();
            });
            load.AccessibleName = "Use personal preset";
            var rename = Button("Rename", () =>
            {
                var entered = PresetName(name);
                if (entered != null)
                {
                    PersonalPresets.Rename(n, entered);
                    Build();
                }
            });
            var replace = Button("Update", () =>
            {
                if (
                    Theme.Confirm(
                        this,
                        "Update personal preset?",
                        "Replace this preset with the last applied display settings?"
                    )
                )
                {
                    PersonalPresets.Save(n, name, AppliedProfile(key));
                    Build();
                }
            });
            var remove = Button("Delete", () =>
            {
                if (
                    Theme.Confirm(this, "Delete personal preset?", "Remove only this saved preset?")
                )
                {
                    PersonalPresets.Delete(n);
                    Build();
                }
            });
            foreach (var button in new[] { load, rename, replace, remove })
            {
                button.MinimumSize = new Size(98, 34);
                actions.Controls.Add(button);
            }
            fields.Controls.Add(actions);
        }
    }

    void Header(string text) =>
        fields.Controls.Add(
            new Label
            {
                Text = text,
                Width = 590,
                Height = 34,
                Font = new Font("Segoe UI Semibold", 13),
                ForeColor = Color.FromArgb(240, 217, 177),
            }
        );

    void Explain(string text) =>
        fields.Controls.Add(
            new Label
            {
                Text = text,
                MaximumSize = new Size(585, 0),
                AutoSize = true,
                ForeColor = Color.Silver,
                Margin = new Padding(0, 2, 0, 12),
            }
        );

    internal void ReflectRecovery(
        string key,
        string renderer,
        string quality,
        string reason,
        string? previousQuality = null,
        string? previousRenderer = null
    )
    {
        if (!profiles.TryGetValue(key, out var p))
            return;
        // Do not overwrite a newer choice still queued for live preview.
        if (
            previousQuality != null
            && (p.Quality != previousQuality || p.Renderer != previousRenderer)
        )
            return;
        bool modeChanged = p.Renderer != renderer;
        p.Renderer = renderer;
        p.Quality = quality;
        if (current == p && tabs.SelectedIndex == 1)
        {
            if (modeChanged)
                Build();
            else if (qualityBox is { IsDisposed: false, DroppedDown: false })
                qualityBox.SelectedIndex = Array.IndexOf(WallpaperProfile.Qualities, quality);
            RefreshEngine();
        }
        note.Text =
            "Graphics safety: "
            + reason
            + " — "
            + renderer
            + " / "
            + quality
            + ". You may retry manually.";
    }

    internal void ResetAllProfiles()
    {
        foreach (var key in profiles.Keys.ToArray())
        {
            var p = ResetProfile(profiles[key], key == primaryKey);
            profiles[key] = p;
            if (key != primaryKey)
                secondary[key] = p;
        }
        foreach (var key in secondary.Keys.Where(k => !profiles.ContainsKey(k)).ToArray())
            secondary[key] = ResetProfile(secondary[key], false);
        current = profiles[displays[display.SelectedIndex].Key];
    }

    internal static WallpaperProfile ResetProfile(WallpaperProfile old, bool primary)
    {
        var p = new WallpaperProfile
        {
            OtherViewAppearance = new ViewAppearance(),
            Enabled = primary,
            CaptureEnabled = primary && old.CaptureEnabled,
            Mode = primary ? old.Mode : CaptureMode.VisualOnly,
            SoundEnabled = old.SoundEnabled,
            SoundVolume = old.SoundVolume,
            IconSoundEnabled = old.IconSoundEnabled,
            IconSoundVolume = old.IconSoundVolume,
        };
        p.Normalize();
        return p;
    }

    internal static void ResetVisual(WallpaperProfile p)
    {
        p.Palette = "original";
        p.Temperature = 5500;
        p.Brightness = 100;
        p.Glow = 100;
        p.DiscStyle = "standard";
        p.Contrast = 100;
        p.Saturation = 100;
        p.HueShift = 0;
        p.StarBrightness = 100;
        p.DiscSpan = 100;
        p.LightSpeed = 100;
        p.DynamicGravity = true;
        p.RealisticSpace = false;
        p.SpaceDebris = false;
        p.DebrisDensity = 65;
        p.DebrisSize = 50;
        p.DebrisDrift = 35;
        p.SpaceDust = 55;
    }

    internal static void Optimize(WallpaperProfile p, GraphicsAdapter[] devices, Size screen)
    {
        var best = devices.OrderByDescending(x => x.Memory).FirstOrDefault();
        if (best == null)
        {
            p.GpuAdapter = "cpu";
            p.Renderer = "video";
            p.Quality = "1080p";
            p.Fps = 0;
        }
        else
        {
            p.GpuAdapter = best.Key;
            p.Renderer = "auto";
            p.Fps = 0;
            int h = Math.Min(screen.Width, screen.Height);
            p.Quality =
                best.Memory >= 12UL * 1024 * 1024 * 1024 && h >= 2160 ? "16k"
                : best.Memory >= 6UL * 1024 * 1024 * 1024 ? "8k"
                : best.Memory >= 1024UL * 1024 * 1024 ? "4k"
                : "1440p";
        }
        p.BatterySaver = true;
        p.PauseFullscreen = true;
        p.DynamicGravity = true;
    }

    internal static void BuiltIn(WallpaperProfile p, string key)
    {
        ResetVisual(p);
        // Environment settings belong to each preset. In particular, leaving
        // Event Horizon must not propagate its deliberately empty star field.
        p.OrbitStars = false;
        switch (key)
        {
            case "gold":
                p.Stars = 1250;
                p.Palette = "amber";
                p.Temperature = 4800;
                p.Brightness = 112;
                p.Glow = 120;
                p.Contrast = 115;
                p.Saturation = 115;
                p.StarBrightness = 80;
                break;
            case "ice":
                p.Stars = 1900;
                p.RealisticSpace = true;
                p.SpaceDust = 38;
                p.Palette = "blue";
                p.Temperature = 9000;
                p.Brightness = 110;
                p.Glow = 75;
                p.Contrast = 135;
                p.Saturation = 82;
                p.StarBrightness = 115;
                p.DiscStyle = "thin";
                break;
            case "aurora":
                p.Palette = "aurora";
                p.Stars = 2000;
                p.Temperature = 6200;
                p.Brightness = 108;
                p.Glow = 110;
                p.Contrast = 112;
                p.Saturation = 115;
                p.RealisticSpace = true;
                p.SpaceDust = 62;
                p.StarBrightness = 92;
                p.OrbitStars = true;
                break;
            case "cosmic":
                p.Palette = "violet";
                p.Temperature = 7200;
                p.Stars = 2400;
                p.StarBrightness = 100;
                p.RealisticSpace = true;
                p.SpaceDebris = true;
                p.DebrisDensity = 70;
                p.DebrisSize = 55;
                p.DebrisDrift = 28;
                p.SpaceDust = 65;
                p.OrbitStars = true;
                break;
            case "obsidian":
                p.Palette = "white";
                p.Temperature = 5500;
                p.Brightness = 78;
                p.Glow = 45;
                p.Contrast = 145;
                p.Saturation = 0;
                p.Stars = 500;
                p.StarBrightness = 55;
                p.OrbitStars = false;
                break;
            case "eht":
                p.Palette = "amber";
                p.Temperature = 3600;
                p.Brightness = 86;
                p.Glow = 145;
                p.Contrast = 80;
                p.Saturation = 130;
                p.Stars = 0;
                p.StarBrightness = 0;
                p.OrbitStars = false;
                break;
            case "crimson":
                p.Stars = 2200;
                p.RealisticSpace = true;
                p.SpaceDust = 68;
                p.Palette = "red";
                p.Temperature = 4000;
                p.Brightness = 112;
                p.Glow = 95;
                p.Contrast = 110;
                p.Saturation = 108;
                p.StarBrightness = 65;
                p.DiscStyle = "standard";
                p.DiscSpan = 110;
                break;
        }
    }
}
