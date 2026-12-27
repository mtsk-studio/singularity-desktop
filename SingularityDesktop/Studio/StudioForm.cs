namespace SingularityDesktop;

// Transactional editor. Primary legacy controls remain in the sidebar; this window
// extends them and provides per-display profiles and permission-free preset files.
internal sealed class StudioForm : Form
{
    readonly Dictionary<string, WallpaperProfile> profiles;
    readonly Config sourceConfig;
    readonly ComboBox display = new DarkComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 380,
    };
    readonly DarkFlowPanel fields = new DarkFlowPanel()
    {
        Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoScroll = true,
        Padding = new Padding(18),
    };
    readonly Label note = new()
    {
        Dock = DockStyle.Bottom,
        Height = 50,
        Padding = new Padding(18, 6, 18, 6),
        ForeColor = Color.Silver,
    };
    readonly TabControl tabs = new DarkTabs() { Dock = DockStyle.Top, Height = 34 };
    readonly List<(string Key, string Text, bool Primary)> displays = [];
    readonly Dictionary<string, WallpaperProfile> secondary;
    readonly string primaryKey;
    readonly IReadOnlyDictionary<string, string> runtimeStatus;
    DarkComboBox? qualityBox;
    bool rebuilding;
    WallpaperProfile current;
    readonly System.Windows.Forms.Timer statusTimer = new() { Interval = 1200 };
    Label? engineLabel,
        qualityStatus;
    readonly Func<string, string>? getQualityStatus;
    readonly Action<StudioForm>? commitSettings;
    readonly Action<StudioForm>? previewSettings;
    readonly System.Windows.Forms.Timer previewTimer = new() { Interval = 35 };
    readonly GraphicsAdapter[] adapters = GraphicsAdapters.Enumerate();
    readonly Func<string, string>? getStatus;
    public WallpaperProfile Primary => profiles[primaryKey];

    internal void SwitchSidebarView(string view)
    {
        ViewAppearance.Switch(Primary, view);
        sidebarRebuildPending = true;
        if (!sidebarRefresh.Enabled)
            sidebarRefresh.Start();
    }

    internal void SelectTab(int tab)
    {
        tabs.SelectedIndex = Math.Clamp(tab, 0, tabs.TabCount - 1);
    }

    internal void MergeSidebar(Config before, Config actual)
    {
        ProfileMerge.CopyChanges(
            WallpaperProfile.From(before),
            WallpaperProfile.From(actual),
            Primary
        );
        if (current == Primary && !rebuilding && IsHandleCreated && !IsDisposed)
        {
            sidebarRebuildPending = true;
            if (!sidebarRefresh.Enabled)
                sidebarRefresh.Start();
        }
    }

    bool sidebarRebuildPending;
    readonly System.Windows.Forms.Timer sidebarRefresh = new() { Interval = 180 };
    public Dictionary<string, WallpaperProfile> Secondary => secondary;

    public StudioForm(
        Config cfg,
        int tab,
        IReadOnlyDictionary<string, string>? status = null,
        Action<StudioForm>? applySettings = null,
        Func<string, string>? statusProvider = null,
        Func<string, string>? qualityProvider = null,
        Action<StudioForm>? preview = null
    )
    {
        sourceConfig = cfg;
        previewSettings = preview;
        getQualityStatus = qualityProvider;
        commitSettings = applySettings;
        runtimeStatus = status ?? new Dictionary<string, string>();
        getStatus = statusProvider;
        Text = "Singularity | Studio";
        BackColor = Color.FromArgb(23, 25, 30);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(720, 760);
        MinimumSize = new Size(680, 520);
        MaximizeBox = false;
        MinimizeBox = false;
        primaryKey = Screen.PrimaryScreen!.DeviceName;
        profiles = new(StringComparer.OrdinalIgnoreCase);
        profiles[primaryKey] = WallpaperProfile.From(cfg);
        secondary = cfg.DisplayProfiles.ToDictionary(
            x => x.Key,
            x => Clone(x.Value),
            StringComparer.OrdinalIgnoreCase
        );
        foreach (var s in Screen.AllScreens.OrderByDescending(s => s.Primary))
        {
            displays.Add(
                (
                    s.DeviceName,
                    (s.Primary ? "Primary" : "Display")
                        + "  "
                        + s.DeviceName.Replace(@"\\.\", "")
                        + "  •  "
                        + s.Bounds.Width
                        + " × "
                        + s.Bounds.Height,
                    s.Primary
                )
            );
            if (!s.Primary)
            {
                if (!secondary.TryGetValue(s.DeviceName, out var profile))
                {
                    profile = WallpaperProfile.From(cfg);
                    profile.Enabled = false;
                    profile.CaptureEnabled = false;
                    profile.Mode = CaptureMode.VisualOnly;
                    secondary[s.DeviceName] = profile;
                }
                profiles[s.DeviceName] = profile;
            }
        }
        current = profiles[primaryKey];
        display.Items.AddRange(displays.Select(d => d.Text).Cast<object>().ToArray());
        display.SelectedIndex = 0;
        var top = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 58,
            Padding = new Padding(18, 8, 12, 4),
            WrapContents = false,
        };
        top.Controls.Add(
            new Label
            {
                Text = "Display",
                AutoSize = true,
                Margin = new Padding(0, 5, 10, 0),
            }
        );
        top.Controls.Add(display);
        tabs.ShowToolTips = false;
        foreach (
            var pair in new[]
            {
                ("Appearance", "Customize the black-hole views, stars, nebula and debris."),
                ("Performance & Graphics", "Manage rendering quality, GPU and frame rate."),
                ("Display & Capture", "Configure displays and desktop capture behavior."),
                ("Presets", "Save, import and apply complete appearance profiles."),
            }
        )
            tabs.TabPages.Add(new TabPage(pair.Item1) { ToolTipText = pair.Item2 });
        // Tabs act as section selectors; shared fields panel is outside the tab pages.
        tabs.Appearance = TabAppearance.Buttons;
        tabs.SizeMode = TabSizeMode.Fixed;
        tabs.ItemSize = new Size(163, 32);
        tabs.Height = 40;
        tabs.Font = new Font("Segoe UI Semibold", 9);
        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 60,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(18, 10, 18, 8),
        };
        var apply = Button("Apply", () =>
        {
            previewTimer.Stop();
            foreach (var p in profiles.Values)
                p.Normalize();
            commitSettings?.Invoke(this);
            note.Text = "Applied. Continue adjusting, or close when finished.";
            RefreshEngine();
        });
        var cancel = Button("Close", () => Close());
        footer.Controls.Add(apply);
        footer.Controls.Add(cancel);
        footer.Controls.Add(Button("Reset visual effects", () =>
            {
                if (
                    Theme.Confirm(
                        this,
                        "Reset Studio settings?",
                        "Restore both views, graphics and display profiles to defaults? Your three saved presets, shortcuts and sidebar permissions will remain unchanged."
                    )
                )
                {
                    ResetAllProfiles();
                    Build();
                    PreviewNow();
                }
            }));
        Controls.Add(fields);
        Controls.Add(note);
        Controls.Add(footer);
        Controls.Add(tabs);
        Controls.Add(top);
        Controls.Add(Theme.TitleBar(this, "Singularity Studio", false));
        display.SelectedIndexChanged += (s, e) =>
        {
            if (rebuilding || display.SelectedIndex < 0)
                return;
            current = profiles[displays[display.SelectedIndex].Key];
            Build();
        };
        fields.SizeChanged += (s, e) => FitRows();
        tabs.SelectedIndexChanged += (s, e) =>
        {
            fields.AutoScrollPosition = Point.Empty;
            Build();
        };
        tabs.SelectedIndex = Math.Clamp(tab, 0, 3);
        Build();
        Theme.Apply(this);
        statusTimer.Tick += (s, e) => RefreshEngine();
        statusTimer.Start();
        previewTimer.Tick += (s, e) =>
        {
            previewTimer.Stop();
            PreviewNow();
        };
        sidebarRefresh.Tick += (s, e) =>
        {
            sidebarRefresh.Stop();
            if (!rebuilding && !IsDisposed && !ContainsFocus)
            {
                sidebarRebuildPending = false;
                Build();
            }
        };
        Activated += (s, e) =>
        {
            if (sidebarRebuildPending && !rebuilding)
            {
                sidebarRebuildPending = false;
                sidebarRefresh.Stop();
                Build();
            }
        };
        Disposed += (s, e) =>
        {
            sidebarRefresh.Dispose();
            previewTimer.Dispose();
            statusTimer.Dispose();
        };
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateCorners();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateCorners();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        UpdateCorners();
    }

    void UpdateCorners()
    {
        if (IsDisposed || Width < 32 || Height < 32)
            return;
        float radius = 16f * DeviceDpi / 96f;
        using var path = Theme.Rounded(new RectangleF(0, 0, Width, Height), radius);
        var previous = Region;
        Region = new Region(path);
        previous?.Dispose();
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == 0x84 && m.Result == (IntPtr)1)
        {
            var p = PointToClient(Cursor.Position);
            const int edge = 6;
            bool l = p.X < edge,
                r = p.X >= ClientSize.Width - edge,
                t = p.Y < edge,
                b = p.Y >= ClientSize.Height - edge;
            m.Result = (IntPtr)(
                l && t ? 13
                : r && t ? 14
                : l && b ? 16
                : r && b ? 17
                : l ? 10
                : r ? 11
                : t ? 12
                : b ? 15
                : 1
            );
        }
    }

    void QueuePreview()
    {
        if (rebuilding || previewSettings == null || IsDisposed)
            return;
        if (!previewTimer.Enabled)
            previewTimer.Start();
    }

    void PreviewNow()
    {
        previewTimer.Stop();
        if (previewSettings == null)
            return;
        foreach (var p in profiles.Values)
            p.Normalize();
        previewSettings(this);
        note.Text = "Live preview — Apply to keep these changes, Close to discard.";
    }

    internal static WallpaperProfile Clone(WallpaperProfile p) =>
        System.Text.Json.JsonSerializer.Deserialize<WallpaperProfile>(
            System.Text.Json.JsonSerializer.Serialize(p)
        ) ?? new();

    Button Button(string text, Action action)
    {
        var b = new DarkButton
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(120, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(42, 46, 54),
            ForeColor = Color.White,
        };
        b.FlatAppearance.BorderColor = Color.FromArgb(93, 99, 110);
        b.Click += (s, e) =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    ex.Message,
                    "Singularity",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning
                );
            }
        };
        return b;
    }

    void FitRows()
    {
        int width = Math.Max(300, fields.ClientSize.Width - fields.Padding.Horizontal - 4);
        foreach (Control child in fields.Controls)
        {
            if (
                child is Panel panel
                && panel.Controls.OfType<TrackBar>().FirstOrDefault() is TrackBar bar
            )
            {
                panel.Width = width;
                bar.Width = width - 8;
                var labels = panel.Controls.OfType<Label>().ToArray();
                if (labels.Length == 3)
                {
                    labels[0].Width = width - 150;
                    labels[1].Left = width - 140;
                    labels[1].Width = 132;
                    labels[2].Width = width - 8;
                }
            }
            else if (child is FlowLayoutPanel row)
            {
                row.Width = width;
                if (row.Controls.OfType<ComboBox>().FirstOrDefault() is ComboBox cb)
                    cb.Width = Math.Max(100, width - 218);
            }
            else if (child is Label label)
            {
                if (label.AutoSize)
                    label.MaximumSize = new Size(width, 0);
                else
                    label.Width = width;
            }
            else if (child is CheckBox check)
                check.Width = width;
            else if (child is RoundedChoices choices)
                choices.Width = width;
        }
    }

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

    void Build()
    {
        if (rebuilding || IsDisposed)
            return;
        rebuilding = true;
        fields.SuspendLayout();
        try
        {
            foreach (Control child in fields.Controls.Cast<Control>().ToArray())
                child.Dispose();
            fields.Controls.Clear();
            engineLabel = null;
            qualityStatus = null;
            qualityBox = null;
            var p = current;
            bool primary = display.SelectedIndex == 0;
            if (tabs.SelectedIndex == 0)
            {
                Header("View appearance");
                Choose(
                    "Black-hole view",
                    p.Style,
                    ["edge", "top"],
                    v =>
                    {
                        ViewAppearance.Switch(p, v);
                        BeginInvoke((Action)Build);
                    },
                    ["Edge", "Top"]
                );
                Explain(
                    "Each view remembers its own appearance and size. Rendering, capture and audio settings stay shared for this display."
                );
                Slider(
                    "Black hole size",
                    p.Zoom,
                    100,
                    250,
                    v => p.Zoom = v,
                    "%",
                    5,
                    "Adjusts the size of this view only."
                );
                if (p.Style == "edge")
                    Slider(
                        "Edge rotation",
                        p.Rotation,
                        0,
                        360,
                        v => p.Rotation = v,
                        "°",
                        1,
                        "Rotates the Edge view without changing Top view."
                    );
                Header("Space environment");
                Number("Star count", p.Stars, 0, 10000, v => p.Stars = v, 100);
                Check("Animate stars", p.OrbitStars, v => p.OrbitStars = v);
                Check("Nebula", p.RealisticSpace, v => p.RealisticSpace = v);
                Check("Debris", p.SpaceDebris, v => p.SpaceDebris = v);
                Slider(
                    "Debris density",
                    p.DebrisDensity,
                    0,
                    100,
                    v => p.DebrisDensity = v,
                    "%",
                    5,
                    "Rock count scales with star count; zero stars removes the rocks."
                );
                Slider(
                    "Debris size",
                    p.DebrisSize,
                    0,
                    100,
                    v => p.DebrisSize = v,
                    "%",
                    5,
                    "Adjusts the apparent size of the procedurally shaded rocks."
                );
                Slider(
                    "Debris drift",
                    p.DebrisDrift,
                    0,
                    100,
                    v => p.DebrisDrift = v,
                    "%",
                    5,
                    "Slow independent rotation and orbital drift. Zero freezes it."
                );
                Slider(
                    "Nebula / dust intensity",
                    p.SpaceDust,
                    0,
                    100,
                    v => p.SpaceDust = v,
                    "%",
                    5,
                    "Faint deep-space dust scales with star count. Static and battery modes freeze the environment."
                );
                if (p.Style == "top")
                {
                    Number("Top star speed (%)", p.TopStarSpeed, 0, 300, v => p.TopStarSpeed = v);
                    Number("Top disc speed (%)", p.TopSpeed, 25, 200, v => p.TopSpeed = v);
                }
                else
                {
                    Number("Edge star speed (%)", p.EdgeStarSpeed, 0, 300, v =>
                        p.EdgeStarSpeed = v
                    );
                    Number("Edge disc speed (%)", p.EdgeSpeed, 25, 200, v => p.EdgeSpeed = v);
                }
                fields.Controls.Add(Button("Copy appearance to other view", () =>
                    {
                        ViewAppearance.CopyToOther(p);
                        Build();
                        PreviewNow();
                    }));
                Explain(
                    "Copies this view's appearance and motion to the other view. Apply to keep the copy."
                );
                Header("Disc appearance — " + (p.Style == "top" ? "Top" : "Edge"));
                Choose(
                    "Color style",
                    p.Palette,
                    WallpaperProfile.Palettes,
                    v => p.Palette = v,
                    [
                        "Original",
                        "Amber",
                        "Ice blue",
                        "Violet",
                        "White",
                        "Crimson",
                        "Emerald aurora",
                    ]
                );
                Slider(
                    "Color temperature",
                    p.Temperature,
                    2500,
                    12000,
                    v => p.Temperature = v,
                    " K",
                    250,
                    "Shifts the disc between warmer and cooler tones."
                );
                Slider(
                    "Disc brightness",
                    p.Brightness,
                    25,
                    160,
                    v => p.Brightness = v,
                    "%",
                    5,
                    "Controls the overall light emitted by the accretion disc."
                );
                Slider(
                    "Glow intensity",
                    p.Glow,
                    0,
                    200,
                    v => p.Glow = v,
                    "%",
                    5,
                    "Controls the strength of the luminous halo around the disc."
                );
                Slider(
                    "Contrast",
                    p.Contrast,
                    50,
                    180,
                    v => p.Contrast = v,
                    "%",
                    5,
                    "Adjusts the separation between light and dark disc details."
                );
                Slider(
                    "Color saturation",
                    p.Saturation,
                    0,
                    200,
                    v => p.Saturation = v,
                    "%",
                    5,
                    "Adjusts color intensity, from grayscale to vivid."
                );
                Slider(
                    "Hue shift",
                    p.HueShift,
                    -180,
                    180,
                    v => p.HueShift = v,
                    "°",
                    5,
                    "Rotates the disc colors independently of the palette."
                );
                Slider(
                    "Star brightness",
                    p.StarBrightness,
                    0,
                    200,
                    v => p.StarBrightness = v,
                    "%",
                    5,
                    "Adjusts the visibility of the surrounding star field."
                );
                if (p.Style == "edge")
                    Slider(
                        "Edge disc elongation",
                        p.DiscSpan,
                        70,
                        160,
                        v => p.DiscSpan = v,
                        "%",
                        1,
                        "Widens or narrows the Edge artwork without changing its view."
                    );
                if (p.Renderer is "auto" or "procedural")
                    Slider(
                        "Light flow speed",
                        p.LightSpeed,
                        0,
                        300,
                        v => p.LightSpeed = v,
                        "%",
                        5,
                        "Controls procedural accretion motion; 0% freezes the light pattern."
                    );
                Choose(
                    "GPU disc structure",
                    p.DiscStyle,
                    WallpaperProfile.DiscStyles,
                    v => p.DiscStyle = v,
                    ["Standard", "Thin disc", "Turbulent disc", "Photon ring"],
                    p.HoleEnabled && (p.Renderer is "auto" or "procedural") && p.GpuAdapter != "cpu"
                );
                Explain(
                    "Disc structure is used only by the real-time GPU engine. The original videos remain available in every color palette."
                );

                note.Text =
                    "Changes preview immediately. Apply saves them; Close restores the last applied settings.";
            }
            else if (tabs.SelectedIndex == 1)
            {
                Header("Rendering engine");
                engineLabel = new Label
                {
                    MaximumSize = new Size(585, 0),
                    AutoSize = true,
                    ForeColor = Color.FromArgb(240, 217, 177),
                };
                fields.Controls.Add(engineLabel);
                qualityStatus = new Label
                {
                    MaximumSize = new Size(585, 0),
                    AutoSize = true,
                    ForeColor = Color.Silver,
                };
                fields.Controls.Add(qualityStatus);
                RefreshEngine();
                Choose(
                    "Renderer",
                    p.Renderer,
                    WallpaperProfile.Renderers,
                    v =>
                    {
                        p.Renderer = v;
                        if (p.GpuAdapter == "cpu" && v is "auto" or "procedural")
                            p.GpuAdapter = "auto";
                        BeginInvoke((Action)Build);
                    },
                    [
                        "Video (lightweight)",
                        "Static image (minimum load)",
                        "Real-time GPU",
                        "Auto (hardware + adaptive)",
                    ]
                );
                var adapterKeys = new[] { "auto", "cpu", "distributed" }
                    .Concat(adapters.Select(a => a.Key))
                    .ToArray();
                var adapterLabels = new[]
                {
                    "Automatic (Windows)",
                    "CPU / software (Video or Static)",
                    "Distribute GPUs across displays",
                }
                    .Concat(adapters.Select(a => a.Label))
                    .ToArray();
                if (!adapterKeys.Contains(p.GpuAdapter))
                {
                    p.GpuAdapter = "auto";
                }
                Choose(
                    "Graphics adapter",
                    p.GpuAdapter,
                    adapterKeys,
                    v =>
                    {
                        p.GpuAdapter = v;
                        if (v == "cpu" && p.Renderer is "auto" or "procedural")
                            p.Renderer = "video";
                        BeginInvoke((Action)Build);
                    },
                    adapterLabels
                );
                Explain(
                    "Select a GPU per display, or distribute across detected GPUs. With one display, distribution uses the adapter with the most dedicated memory. One frame uses one GPU. CPU mode uses software Video or Static."
                );
                Choose(
                    "GPU quality",
                    p.Quality,
                    WallpaperProfile.Qualities,
                    v => p.Quality = v,
                    WallpaperProfile.QualityLabels,
                    p.HoleEnabled && (p.Renderer is "auto" or "procedural") && p.GpuAdapter != "cpu"
                );
                Explain(
                    "Choose the highest quality to try. Singularity tests the live frame rate and selects the best smooth setting up to that limit. If 720p is too slow, it switches to video. The disc renders in a square texture without changing your display resolution."
                );
                int hz = DisplayRefresh.Hz(displays[display.SelectedIndex].Key);
                var rates = DisplayRefresh.Options(hz);
                var selectedFps = p.Fps == 0 ? 0 : Math.Min(p.Fps, hz);
                if (selectedFps > 0 && !rates.Contains(selectedFps))
                    rates = rates.Append(selectedFps).Order().ToArray();
                Choose(
                    "Frame limit",
                    selectedFps.ToString(),
                    new[] { "0" }.Concat(rates.Select(n => n.ToString())).ToArray(),
                    v => p.Fps = int.Parse(v),
                    new[] { "Recommended (automatic)" }
                        .Concat(rates.Select(n => n + " FPS"))
                        .ToArray()
                );
                Explain(
                    "Detected refresh rate: "
                        + hz
                        + " Hz. Recommended balances graphics load and responsiveness; the selected cap never exceeds the display refresh rate."
                );
                Explain(
                    "Rendering pauses automatically when opaque windows fully cover the display; visible gaps keep rendering active."
                );
                Check("Battery saver (20% or lower, or Windows low battery)", p.BatterySaver, v =>
                    p.BatterySaver = v
                );
                fields.Controls.Add(Button("Preview optimized profile", () =>
                    {
                        Optimize(
                            p,
                            adapters,
                            Screen
                                .AllScreens.FirstOrDefault(x =>
                                    x.DeviceName == displays[display.SelectedIndex].Key
                                )
                                ?.Bounds.Size
                                ?? Screen.PrimaryScreen!.Bounds.Size
                        );
                        Build();
                        PreviewNow();
                    }));
                Explain(
                    "Chooses a hardware-aware renderer, adapter, frame limit and quality ceiling; the GPU then measures sustainable resolution. Your appearance remains unchanged."
                );
                Explain(
                    "Video mode preserves the original animations; static mode uses a matching poster. GPU tiers affect the procedural disc only. The frame limit governs generated effects, not the native source video frame rate. The GPU engine checks hardware support and reduces quality or falls back under load. Very high tiers can stress the GPU; Windows-level driver hangs cannot be guaranteed recoverable. A failed trial is reverted to safe settings."
                );
                note.Text =
                    "Video or Static is recommended on integrated or low-memory graphics. The optimized profile selects a hardware-aware starting point. Actual quality depends on measured frame time.";
            }
            else if (tabs.SelectedIndex == 2)
            {
                Header(primary ? "Primary display" : "Secondary display");
                Check("Show black hole on this display", p.HoleEnabled, v =>
                {
                    p.HoleEnabled = v;
                    BeginInvoke((Action)Build);
                });
                Explain(
                    "Turn off the black hole to retain only this display?s stars, nebula and debris. Capture and Devour are unavailable on an environment-only display."
                );
                if (!primary)
                {
                    Check("Enable wallpaper on this display", p.Enabled, v => p.Enabled = v);
                    Check("Enable icon capture on this display", p.CaptureEnabled, v =>
                        p.CaptureEnabled = v
                    );
                    fields.Controls[fields.Controls.Count - 1].Enabled = p.HoleEnabled;
                    Choose(
                        "Capture action",
                        p.Mode.ToString(),
                        ["VisualOnly", "Eject", "Random"],
                        v => p.Mode = Enum.Parse<CaptureMode>(v),
                        ["Visual only", "Eject", "Random"]
                    );
                    Number("Capture radius (px)", p.Radius, 35, 500, v => p.Radius = v);
                    Number("Capture center X (%)", (int)Math.Round(p.CaptureX * 100), 0, 100, v =>
                        p.CaptureX = v / 100.0
                    );
                    Number("Capture center Y (%)", (int)Math.Round(p.CaptureY * 100), 0, 100, v =>
                        p.CaptureY = v / 100.0
                    );
                    Check("White capture effects", p.WhiteEffect, v => p.WhiteEffect = v);
                    Check("Black-hole vibration", p.Vibration, v => p.Vibration = v);
                    Explain(
                        "Icon interaction sounds are controlled globally from the sidebar Sound section."
                    );
                }
                else
                {
                    Header("Primary capture geometry");
                    Number("Capture radius (px)", p.Radius, 35, 500, v => p.Radius = v);
                    Number("Capture center X (%)", (int)Math.Round(p.CaptureX * 100), 0, 100, v =>
                        p.CaptureX = v / 100.0
                    );
                    Number("Capture center Y (%)", (int)Math.Round(p.CaptureY * 100), 0, 100, v =>
                        p.CaptureY = v / 100.0
                    );
                    Check("White capture effects", p.WhiteEffect, v => p.WhiteEffect = v);
                    Check("Black-hole vibration", p.Vibration, v => p.Vibration = v);
                    Explain(
                        "Primary capture permission and capture action remain in the sidebar, including its explicit confirmation for recycling files."
                    );
                }
                fields.Controls.Add(Button("Auto Align", () =>
                    {
                        p.CaptureX = p.CaptureY = .5;
                        Build();
                        PreviewNow();
                    }));
                Explain(
                    "Each enabled monitor owns its own renderer, capture circle and destinations. Secondary capture is opt-in and never recycles files. Displays that are not enabled retain their Windows wallpaper."
                );
                note.Text =
                    "Connected displays: "
                    + displays.Count
                    + ". Display layout changes are reconciled automatically when idle.";
            }
            else
            {
                Header("Built-in visual presets");
                Explain(
                    "Applies to the current "
                        + (p.Style == "top" ? "Top" : "Edge")
                        + " view only. Switch views in Appearance."
                );
                fields.Controls.Add(Button("Golden Horizon", () =>
                    {
                        BuiltIn(p, "gold");
                        Build();
                        PreviewNow();
                    }));
                Explain("Warm amber, rich disc detail and a softly illuminated star field.");
                fields.Controls.Add(Button("Glacial Void", () =>
                    {
                        BuiltIn(p, "ice");
                        Build();
                        PreviewNow();
                    }));
                Explain("Cool blue-white disc, restrained bloom and crisp contrast.");
                fields.Controls.Add(Button("Crimson Nebula", () =>
                    {
                        BuiltIn(p, "crimson");
                        Build();
                        PreviewNow();
                    }));
                Explain("Deep crimson emission, a steady dark center and subtle Edge elongation.");
                fields.Controls.Add(Button("Emerald Aurora", () =>
                    {
                        BuiltIn(p, "aurora");
                        Build();
                        PreviewNow();
                    }));
                Explain("Emerald disc, violet and green nebula, and orbiting stars.");
                fields.Controls.Add(Button("Violet Debris Belt", () =>
                    {
                        BuiltIn(p, "cosmic");
                        Build();
                        PreviewNow();
                    }));
                Explain("Violet disc, rich nebula, drifting rocks and animated stars.");
                fields.Controls.Add(Button("Obsidian", () =>
                    {
                        BuiltIn(p, "obsidian");
                        Build();
                        PreviewNow();
                    }));
                Explain("High-contrast monochrome black hole, sparse stars and restrained glow.");
                fields.Controls.Add(Button("Event Horizon (inspired)", () =>
                    {
                        ViewAppearance.Switch(p, "top");
                        BuiltIn(p, "eht");
                        Build();
                        PreviewNow();
                    }));
                Explain(
                    "A warm, soft ring inspired by radio-telescope black-hole imagery. Artistic interpretation, not an actual telescope observation."
                );
                PersonalRows(p, primary);
                Header("Share and restore configurations");
                Explain(
                    "Presets contain both views, audio, performance and geometry. Built-in presets and older single-view files modify only the active view; new exports contain both. They cannot enable startup, change shell icons, register a shortcut or authorize destructive capture."
                );
                fields.Controls.Add(Button("Export display profile (both views)", () =>
                    {
                        Directory.CreateDirectory(Presets.DirectoryPath);
                        using var d = new SaveFileDialog
                        {
                            Filter = "Singularity preset (*.json)|*.json",
                            InitialDirectory = Presets.DirectoryPath,
                            FileName = "Singularity-preset.json",
                            DefaultExt = "json",
                            AddExtension = true,
                        };
                        if (d.ShowDialog(this) == DialogResult.OK)
                        {
                            Presets.Save(
                                d.FileName,
                                Path.GetFileNameWithoutExtension(d.FileName),
                                p
                            );
                            note.Text = "Preset saved: " + Path.GetFileName(d.FileName);
                        }
                    }));
                fields.Controls.Add(Button("Import preset / profile JSON", () =>
                    {
                        Directory.CreateDirectory(Presets.DirectoryPath);
                        using var d = new OpenFileDialog
                        {
                            Filter = "Singularity preset (*.json)|*.json",
                            InitialDirectory = Presets.DirectoryPath,
                            CheckFileExists = true,
                            Multiselect = false,
                        };
                        if (d.ShowDialog(this) == DialogResult.OK)
                        {
                            var loaded = Presets.Load(d.FileName, p);
                            loaded.GpuAdapter = p.GpuAdapter;
                            loaded.Enabled = p.Enabled;
                            loaded.CaptureEnabled = p.CaptureEnabled;
                            loaded.Mode = p.Mode;
                            var key = displays[display.SelectedIndex].Key;
                            profiles[key] = loaded;
                            if (!primary)
                                secondary[key] = loaded;
                            current = loaded;
                            Build();
                            PreviewNow();
                        }
                    }));
                note.Text =
                    "Export the JSON file to share a profile. Imported settings are validated and clamped before use.";
            }
        }
        finally
        {
            Theme.Apply(fields);
            FitRows();
            fields.ResumeLayout(true);
            rebuilding = false;
        }
    }
}
