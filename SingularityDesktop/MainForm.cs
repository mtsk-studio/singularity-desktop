using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm : Form
{
    readonly Config cfg;
    Rectangle screen = Screen.PrimaryScreen!.Bounds;
    readonly Dictionary<string, Wallpaper> secondary = new(StringComparer.OrdinalIgnoreCase);
    Wallpaper? gestureWallpaper;
    long nextPerformance,
        nextDisplayCheck,
        nextGravity,
        nextRecovery;
    Action? updateDock,
        refreshPrimaryControls,
        collapseSettings;
    string lastTopology = "";
    StudioForm? studioWindow;
    string studioTopology = "";
    Config? studioRuntime;
    bool studioApplying;
    readonly System.Windows.Forms.Timer poll = new() { Interval = 16 },
        save = new() { Interval = 300 };
    bool settingsDirty,
        secondaryAudioDirty;
    double lastSliderChange = -100;
    bool sliderDragging;
    readonly List<SmoothTrackBar> sliders = [];
    readonly DesktopMouseTrace mouseTrace = new();
    readonly RecycleArtworkLayer recycleLayer = new();
    long nextRecycleSync;
    bool updating;
    readonly NotifyIcon tray;
    readonly CheckBox armed;
    readonly RoundedChoices mode;
    readonly Button activation;
    readonly RichTextBox logBox;
    RingOverlay overlay;
    readonly CenterHandle dot;
    readonly RadiusHandle radiusHandle;
    Action? refreshRadiusControl;
    readonly UpdateController updater;
    bool deactivating;
    int activationGeneration;
    bool EffectsActive => wallpaper != null && !deactivating && !closing && !updating;
    Action? cancelBinTimer;
    readonly Stopwatch watch = Stopwatch.StartNew();
    readonly string log = Path.Combine(Program.DataRoot, "activity.log");
    Wallpaper? wallpaper;
    bool wasDown,
        startedOnDesktop,
        cancelled,
        closing,
        gestureConsumed;
    Point origin,
        lastPoint;
    bool originHit,
        dragDistanceReached;
    Native.DesktopItem? sourceAtDown;
    CaptureMode action;
    bool overlayVisible;
    double nextSelect;
    Point? firstEntry;
    List<Native.DesktopItem> iconPositions = [];
    Point currentSpacing = new(90, 90);
    double nextSnapshot,
        nextClearance;
    readonly List<Native.DesktopItem> candidates = [];

    sealed class CaptureJob
    {
        public required string Path,
            Name;
        public required Wallpaper Surface;
        public FileIdentity? Identity;
        public Point Original,
            Desired,
            Target,
            Parking,
            IconOffset;
        public Rectangle Footprint;
        public int ChainCount;
        public bool Automatic,
            EscapeLoop;
        public CaptureMode Action;
        public double ParkDue,
            Started,
            Due,
            Arrival;
        public bool Parked,
            Retargeted,
            RecoverOnly,
            Landed,
            ArrivalReported,
            AwaitDragEnd,
            ConsentRevoked;
        public long EffectId;
    }

    readonly List<CaptureJob> captures = [];
    readonly CaptureLoopGuard captureLoops = new();

    internal sealed record ParkRecord(
        string Path,
        int X,
        int Y,
        int ParkX = -5000,
        int ParkY = -5000
    );

    static string Journal => Path.Combine(Program.DataRoot, "parked-icon.json");

    static bool IsParked(string path, Point p) =>
        Native.Items().Any(i => Slots.Same(i.Path, path) && i.Position == p);

    internal static bool IsParkingPosition(Point p) =>
        p.X <= -4000 && p.Y <= -4000 && !SystemInformation.VirtualScreen.Contains(p);

    static Point ParkingPoint(int slot)
    {
        var area = SystemInformation.VirtualScreen;
        return new(
            Math.Min(-5000, area.Left - 5000) - slot * 128,
            Math.Min(-5000, area.Top - 5000)
        );
    }

    static bool IsParked(string path) =>
        Native.Items().Any(i => Slots.Same(i.Path, path) && IsParkingPosition(i.Position));

    bool rebindingDefaults;
    readonly bool auditMode,
        startupMode;
    bool preserveFallback,
        startupVisibilityReleased;

    protected override void SetVisibleCore(bool value)
    {
        if (value && startupMode && !startupVisibilityReleased)
        {
            if (!IsHandleCreated)
                CreateHandle();
            return;
        }
        base.SetVisibleCore(value);
    }

    protected override bool ShowWithoutActivation => auditMode || startupMode;

    public MainForm(bool startup = false, bool audit = false, Config? initial = null)
    {
        cfg = initial ?? Config.Load();
        auditMode = audit;
        startupMode = startup;
        Text = "Singularity | Desktop Settings";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = false;
        BackColor = Color.FromArgb(18, 20, 24);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);
        StartPosition = FormStartPosition.Manual;
        var area = Screen.PrimaryScreen!.WorkingArea;
        Bounds = new Rectangle(
            cfg.DockLeft ? area.Left : area.Right - 320,
            area.Top,
            320,
            area.Height
        );
        overlay = new(screen);
        dot = new(MoveCenter);
        radiusHandle = new(ResizeRadius);
        TableLayoutPanel layout;
        (side, layout) = BuildSidebar();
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
        var rotationGroup = new Panel
        {
            Width = 275,
            Height = 56,
            Margin = new Padding(0, 4, 0, 0),
            Visible = cfg.Style == "edge",
        };
        var rotationLabel = LabelFor("Edge rotation  " + cfg.Rotation + " degrees");
        rotationLabel.AutoSize = false;
        rotationLabel.Size = new Size(275, 23);
        rotationLabel.Location = new Point(0, 0);
        rotationGroup.Controls.Add(rotationLabel);
        var rotationBar = new SmoothTrackBar
        {
            AccessibleName = "Edge rotation",
            Minimum = 0,
            Maximum = 360,
            Value = cfg.Rotation,
            TickStyle = TickStyle.None,
            Width = 275,
            Height = 29,
            Location = new Point(0, 23),
            SmallChange = 1,
            LargeChange = 15,
        };
        WireSlider(rotationBar);
        rotationBar.ValueChanged += (s, e) =>
        {
            lastSliderChange = watch.Elapsed.TotalSeconds;
            cfg.Rotation = rotationBar.Value;
            rotationLabel.Text = "Edge rotation  " + cfg.Rotation + " degrees";
            Changed();
        };
        rotationGroup.Controls.Add(rotationBar);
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
        Action<int>? openStudio = null;
        var visualStudio = ButtonFor("Visual customization", () => openStudio?.Invoke(0));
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
        armed = new PremiumSwitch
        {
            Text = "Enable icon capture",
            Checked = cfg.CaptureEnabled,
            AutoSize = false,
            Width = 275,
            Height = 34,
            Font = new Font("Segoe UI Semibold", 10),
            ForeColor = Color.FromArgb(226, 222, 211),
            Margin = new Padding(0, 7, 0, 3),
        };
        side.Controls.Add(armed);
        mode = new RoundedChoices(
            ["Visual only", "Eject opposite", "Recycle Bin", "Random"],
            ["Visual only", "Eject opposite", "Send to Recycle Bin", "Random"]
        )
        {
            Width = 275,
            AccessibleName = "Capture action",
        };
        mode.SelectedIndex = (int)cfg.Mode;
        mode.Enabled = armed.Checked;
        side.Controls.Add(mode);
        bool captureModeRebind = false;
        mode.SelectedIndexChanged += (s, e) =>
        {
            if (captureModeRebind || mode.SelectedIndex < 0)
                return;
            var next = (CaptureMode)mode.SelectedIndex;
            if (
                !rebindingDefaults
                && !auditMode
                && next == CaptureMode.Recycle
                && cfg.Mode != next
                && !Theme.Confirm(
                    this,
                    "Enable Recycle Bin capture?",
                    "Dragging eligible files into the black hole will move them to the Windows Recycle Bin. Continue?"
                )
            )
            {
                captureModeRebind = true;
                mode.SelectedIndex = (int)cfg.Mode;
                captureModeRebind = false;
                return;
            }
            if (next != CaptureMode.Recycle)
                RevokeRecycleJobs();
            cfg.Mode = next;
            Reset();
            wasDown = false;
            nextSnapshot = 0;
            Changed();
            cfg.Save();
            Report("Capture mode: " + cfg.Mode);
        };
        armed.CheckedChanged += (s, e) =>
        {
            if (!armed.Checked)
                RevokeRecycleJobs();
            cfg.CaptureEnabled = armed.Checked;
            mode.Enabled = armed.Checked;
            Changed();
            Report(armed.Checked ? "Capture enabled." : "Capture disabled.");
        };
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
        var binCheck = new PremiumSwitch
        {
            Text = "Black hole Recycle Bin icon",
            Checked = cfg.BlackHoleRecycleIcon,
            AutoSize = false,
            Width = 275,
            Height = 34,
            ForeColor = Color.FromArgb(226, 222, 211),
            Margin = new Padding(0, 7, 0, 3),
        };
        var startupCheck = new PremiumSwitch
        {
            Text = "Startup permission",
            Checked = cfg.StartAtSignIn,
            AutoSize = false,
            Width = 275,
            Height = 34,
            ForeColor = Color.FromArgb(226, 222, 211),
            Margin = new Padding(0, 7, 0, 3),
        };
        bool integrationRefresh = false;
        binCheck.CheckedChanged += (s, e) =>
        {
            if (integrationRefresh)
                return;
            if (
                binCheck.Checked
                && !auditMode
                && !Theme.Confirm(
                    this,
                    "Customize the Windows Recycle Bin?",
                    "Singularity will replace the Recycle Bin artwork and may temporarily hide its native desktop icon while the transparent widget is active. You can disable this at any time."
                )
            )
            {
                integrationRefresh = true;
                binCheck.Checked = false;
                integrationRefresh = false;
                return;
            }
            try
            {
                if (!auditMode)
                    DesktopIntegration.SetRecycle(
                        EffectsActive && binCheck.Checked,
                        cfg.RecycleArtworkSize,
                        cfg.RecycleArtworkOffset,
                        cfg.RecycleArtworkRotation
                    );
                cfg.BlackHoleRecycleIcon = binCheck.Checked;
                if (!binCheck.Checked)
                    recycleLayer.Hide();
                nextRecycleSync = 0;
                Changed();
                Report(
                    cfg.BlackHoleRecycleIcon
                        ? "Black-hole Recycle Bin icon enabled."
                        : "Original Recycle Bin icon restored."
                );
            }
            catch (Exception ex)
            {
                Report("Recycle Bin icon: " + ex.Message);
                integrationRefresh = true;
                binCheck.Checked = cfg.BlackHoleRecycleIcon;
                integrationRefresh = false;
            }
        };
        startupCheck.CheckedChanged += (s, e) =>
        {
            if (integrationRefresh)
                return;
            try
            {
                if (!auditMode)
                {
                    if (
                        startupCheck.Checked
                        && MessageBox.Show(
                            this,
                            "Allow Singularity to run when you sign in to Windows?",
                            "Startup permission",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question
                        ) != DialogResult.Yes
                    )
                    {
                        integrationRefresh = true;
                        startupCheck.Checked = false;
                        integrationRefresh = false;
                        return;
                    }
                    DesktopIntegration.SetStartup(startupCheck.Checked);
                    if (startupCheck.Checked && !DesktopIntegration.StartupAllowed)
                        DesktopIntegration.OpenStartupSettings();
                }
                cfg.StartAtSignIn = startupCheck.Checked;
                Changed();
                Report(
                    cfg.StartAtSignIn ? "Wallpaper startup enabled." : "Wallpaper startup disabled."
                );
            }
            catch (Exception ex)
            {
                Report("Startup: " + ex.Message);
                integrationRefresh = true;
                startupCheck.Checked = cfg.StartAtSignIn;
                integrationRefresh = false;
            }
        };
        side.Controls.Add(binCheck);
        var binTimer = new System.Windows.Forms.Timer { Interval = 120 };
        var binSize = Slider(
            "Recycle Bin icon size",
            0,
            150,
            cfg.RecycleArtworkSize,
            v =>
            {
                cfg.RecycleArtworkSize = v;
                nextRecycleSync = 0;
                if (v <= 50)
                    recycleLayer.Hide();
                if (EffectsActive && cfg.BlackHoleRecycleIcon && !auditMode && !binTimer.Enabled)
                    binTimer.Start();
            },
            "%"
        );
        void ScheduleBin()
        {
            nextRecycleSync = 0;
            if (EffectsActive && cfg.BlackHoleRecycleIcon && !auditMode && !binTimer.Enabled)
                binTimer.Start();
        }
        var binOffset = Slider(
            "Logo horizontal offset",
            -100,
            100,
            cfg.RecycleArtworkOffset,
            v =>
            {
                cfg.RecycleArtworkOffset = v;
                ScheduleBin();
            },
            "%"
        );
        var binRotation = Slider(
            "Logo rotation",
            0,
            360,
            cfg.RecycleArtworkRotation,
            v =>
            {
                cfg.RecycleArtworkRotation = v;
                ScheduleBin();
            },
            "\u00B0"
        );
        side.Controls.Add(
            new Label
            {
                Text = "0% = centered. Rotated and shifted artwork stays inside its slot.",
                AutoSize = false,
                Width = 275,
                Height = 40,
                ForeColor = Theme.Muted,
                Font = new Font("Segoe UI", 9),
            }
        );
        binOffset.Enabled = binRotation.Enabled = binCheck.Checked;
        binCheck.CheckedChanged += (s, e) =>
            binOffset.Enabled = binRotation.Enabled = binCheck.Checked;
        cancelBinTimer = binTimer.Stop;
        Disposed += (_, _) => binTimer.Dispose();
        binTimer.Tick += (s, e) =>
        {
            binTimer.Stop();
            if (EffectsActive && cfg.BlackHoleRecycleIcon)
                try
                {
                    if (cfg.RecycleArtworkSize > 50 && sliderDragging)
                    {
                        binTimer.Start();
                        return;
                    }
                    DesktopIntegration.SetRecycle(
                        true,
                        cfg.RecycleArtworkSize,
                        cfg.RecycleArtworkOffset,
                        cfg.RecycleArtworkRotation
                    );
                }
                catch (Exception ex)
                {
                    Report("Recycle Bin artwork: " + ex.Message);
                }
        };
        Disposed += (s, e) => binTimer.Dispose();
        binSize.Enabled = binCheck.Checked;
        binCheck.CheckedChanged += (s, e) => binSize.Enabled = binCheck.Checked;
        var binHelp = new Label
        {
            Text = "0% minimum  /  50% normal  /  150% maximum",
            AutoSize = false,
            Width = 275,
            Height = 22,
            ForeColor = Color.FromArgb(172, 177, 186),
            Font = new Font("Segoe UI", 8.5f),
            Margin = new Padding(0, 0, 0, 6),
        };
        side.Controls.Add(binHelp);
        binHelp.AccessibleDescription =
            "Above 50 percent, an independent transparent desktop widget uses the Windows Recycle Bin operations.";
        side.Controls.Add(ButtonFor("Performance & Graphics", () => openStudio?.Invoke(1)));
        side.Controls.Add(ButtonFor("Display profiles", () => openStudio?.Invoke(2)));
        side.Controls.Add(ButtonFor("Presets", () => openStudio?.Invoke(3)));
        side.Controls.Add(startupCheck);
        var startupStatus = LabelFor("Windows startup status");
        startupStatus.MaximumSize = new Size(275, 0);
        void RefreshStartupStatus()
        {
            startupStatus.Text =
                auditMode ? "Windows startup status"
                : !cfg.StartAtSignIn ? "Startup not requested"
                : DesktopIntegration.StartupAllowed ? "Windows startup: allowed"
                : "Windows startup: approval needed";
        }
        RefreshStartupStatus();
        startupCheck.CheckedChanged += (s, e) => RefreshStartupStatus();
        side.Controls.Add(startupStatus);
        side.Controls.Add(ButtonFor("GitHub", () =>
            {
                try
                {
                    Process.Start(
                        new ProcessStartInfo("https://github.com/mtsk-studio/singularity-desktop")
                        {
                            UseShellExecute = true,
                        }
                    );
                }
                catch (Exception ex)
                {
                    Report("GitHub: " + ex.Message);
                }
            }));
        var permissionTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        permissionTimer.Tick += (s, e) =>
        {
            if (Visible)
                RefreshStartupStatus();
        };
        if (!auditMode)
            permissionTimer.Start();
        Disposed += (s, e) => permissionTimer.Dispose();
        activation = ButtonFor("Activate", () =>
        {
            if (wallpaper == null)
                ActivateWallpaper();
            else
                StopWallpaper();
        });
        side.Controls.Add(activation);
        var resetDefaults = ButtonFor("Reset to defaults", () =>
        {
            if (devour?.Busy == true || captures.Count != 0 || Surfaces().Any(w => w.View.Playing))
            {
                Report("Finish the active interaction before resetting.");
                return;
            }
            if (
                !auditMode
                && !Theme.Confirm(
                    this,
                    "Reset all settings?",
                    "All appearance, audio, capture, graphics, startup and Recycle Bin settings will return to their defaults. Exported presets will be kept."
                )
            )
                return;
            if (devour?.Busy == true || captures.Count != 0 || Surfaces().Any(w => w.View.Playing))
            {
                Report("Finish the active interaction before resetting.");
                return;
            }
            rebindingDefaults = true;
            integrationRefresh = true;
            try
            {
                binTimer.Stop();
                dot.Stop();
                if (!auditMode)
                    DesktopIntegration.SetStartup(false);
                cfg.RestoreDefaults();
                if (!cfg.BlackHoleRecycleIcon)
                    recycleLayer.Hide();
                if (!auditMode)
                {
                    try
                    {
                        DesktopIntegration.SetRecycle(
                            EffectsActive && cfg.BlackHoleRecycleIcon,
                            cfg.RecycleArtworkSize,
                            cfg.RecycleArtworkOffset,
                            cfg.RecycleArtworkRotation
                        );
                    }
                    catch (Exception ex)
                    {
                        Report("Recycle Bin reset: " + ex.Message);
                    }
                }
                nextRecycleSync = 0;
                binCheck.Checked = cfg.BlackHoleRecycleIcon;
                binSize.Value = cfg.RecycleArtworkSize;
                binOffset.Value = cfg.RecycleArtworkOffset;
                binRotation.Value = cfg.RecycleArtworkRotation;
                startupCheck.Checked = cfg.StartAtSignIn;
                ClearModeHotkeys();
                RefreshStartupStatus();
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
                devourCheck.Checked = cfg.DevourEnabled;
                devourSpeed.Value = cfg.DevourSpeed;
                shutdownDuration.Value = cfg.ShutdownDevourSeconds;
                RefreshDevourMode();
                UpdateModeHotkeys(true);
                blastChoice.SelectedIndex = cfg.DevourBlast == 2 ? 1 : 0;
                windowCloseCheck.Checked = cfg.WindowCloseEnabled;
                windowCloseSpeed.Value = cfg.WindowCloseSpeed;
                maximizedCloseSpeed.Value = Math.Clamp(cfg.MaximizedCloseSpeed, 35, 200);
                windowSoundCheck.Checked = cfg.WindowCloseSoundEnabled;
                windowSoundVolume.Value = cfg.WindowCloseSoundVolume;
                soundCheck.Checked = cfg.SoundEnabled;
                soundVolume.Value = cfg.SoundVolume;
                iconSoundCheck.Checked = cfg.IconSoundEnabled;
                iconSoundVolume.Value = cfg.IconSoundVolume;
                UpdateVibration();
                UpdateViewControls();
                updateDock?.Invoke();
                mode.SelectedIndex = (int)cfg.Mode;
                armed.Checked = cfg.CaptureEnabled;
                cfg.Align();
                RefreshRadius();
                devour?.ConfigureAudio(cfg);
                if (wallpaper != null)
                    ReconcileDisplays(true);
                cfg.Save();
            }
            finally
            {
                integrationRefresh = false;
                rebindingDefaults = false;
            }
            Changed();
            Report(
                "All application settings restored to defaults. Exported preset files retained."
            );
        });
        side.Controls.Add(resetDefaults);
        refreshPrimaryControls = () =>
        {
            var prior = rebindingDefaults;
            rebindingDefaults = true;
            try
            {
                RefreshAppearanceControls();
                topSpeedBar.Value = cfg.TopSpeed;
                edgeSpeedBar.Value = cfg.EdgeSpeed;
                topStarSpeedBar.Value = cfg.TopStarSpeed;
                edgeStarSpeedBar.Value = cfg.EdgeStarSpeed;
                effectColor.SelectedIndex = cfg.WhiteEffect ? 0 : 1;
                UpdateVibration();
                mode.SelectedIndex = (int)cfg.Mode;
                armed.Checked = cfg.CaptureEnabled;
                RefreshRadius();
            }
            finally
            {
                rebindingDefaults = prior;
            }
        };
        openStudio = tab => OpenStudio(tab, () =>
            {
                RefreshAppearanceControls();
                var previousRebind = rebindingDefaults;
                rebindingDefaults = true;
                try
                {
                    topSpeedBar.Value = cfg.TopSpeed;
                    edgeSpeedBar.Value = cfg.EdgeSpeed;
                    topStarSpeedBar.Value = cfg.TopStarSpeed;
                    edgeStarSpeedBar.Value = cfg.EdgeStarSpeed;
                    effectColor.SelectedIndex = cfg.WhiteEffect ? 0 : 1;
                    soundCheck.Checked = cfg.SoundEnabled;
                    soundVolume.Value = cfg.SoundVolume;
                    iconSoundCheck.Checked = cfg.IconSoundEnabled;
                    iconSoundVolume.Value = cfg.IconSoundVolume;
                    UpdateVibration();
                    RefreshRadius();
                    UpdateViewControls();
                }
                finally
                {
                    rebindingDefaults = previousRebind;
                }
            });
        var logButton = ButtonFor("Show logs", () => { });
        side.Controls.Add(logButton);
        logBox = new RichTextBox
        {
            Width = 275,
            Height = 170,
            ReadOnly = true,
            BackColor = Color.Black,
            ForeColor = Color.FromArgb(195, 215, 192),
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Consolas", 9),
            Visible = false,
            WordWrap = true,
        };
        side.Controls.Add(logBox);
        logButton.Click += (s, e) =>
        {
            logBox.Visible = !logBox.Visible;
            logButton.Text = logBox.Visible ? "Hide logs" : "Show logs";
            if (logBox.Visible)
                RefreshLog();
        };
        updater = ArrangeSections(
            layout,
            soundCheck,
            devourPanel,
            windowCloseCheck,
            binCheck,
            resetDefaults
        );
        Theme.Apply(this);
        HandleCreated += (s, e) => Theme.RoundWindow(this);
        if (IsHandleCreated)
            Theme.RoundWindow(this);
        recycleLayer.Capture = CaptureRecycleWidget;
        windowClose = new WindowCloseAnimation(
            () =>
                EffectsActive
                && desktopReady
                && !recordingShortcut
                && devour?.Busy != true
                && !devourQueued,
            () => cfg.WindowCloseSpeed,
            Report,
            () => cfg.MaximizedCloseSpeed,
            b =>
                Native.DesktopForeground()
                && Surfaces().Any(w => w.Bounds == b && w.Ready && w.Config.HoleEnabled),
            () => cfg.DevourSpeed
        );
        windowClose.ConfigureAudio(cfg.WindowCloseSoundEnabled, cfg.WindowCloseSoundVolume);
        tray = CreateTray();
        InitializeTimers();
    }
}
