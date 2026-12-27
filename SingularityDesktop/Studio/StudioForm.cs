namespace SingularityDesktop;

// Transactional editor. Primary legacy controls remain in the sidebar; this window
// extends them and provides per-display profiles and permission-free preset files.
internal sealed partial class StudioForm : Form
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
}
