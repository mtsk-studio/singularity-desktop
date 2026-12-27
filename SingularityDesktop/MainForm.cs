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
        Action<int>? openStudio = null;
        var appearance = BuildAppearanceControls(tab => openStudio?.Invoke(tab));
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
        var sound = BuildSoundControls();
        var animation = BuildAnimationControls();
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
                appearance.ResetValues();
                animation.RefreshDevour();
                UpdateModeHotkeys(true);
                sound.RefreshBlast();
                animation.RefreshWindowClose();
                sound.RefreshWindow();
                sound.RefreshVolumes();
                appearance.RefreshVibration();
                appearance.UpdateVisibility();
                updateDock?.Invoke();
                mode.SelectedIndex = (int)cfg.Mode;
                armed.Checked = cfg.CaptureEnabled;
                cfg.Align();
                appearance.RefreshRadius();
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
                appearance.RefreshView();
                appearance.RefreshMotion();
                appearance.RefreshVibration();
                mode.SelectedIndex = (int)cfg.Mode;
                armed.Checked = cfg.CaptureEnabled;
                appearance.RefreshRadius();
            }
            finally
            {
                rebindingDefaults = prior;
            }
        };
        openStudio = tab => OpenStudio(tab, () =>
            {
                appearance.RefreshView();
                var previousRebind = rebindingDefaults;
                rebindingDefaults = true;
                try
                {
                    appearance.RefreshMotion();
                    sound.RefreshVolumes();
                    appearance.RefreshVibration();
                    appearance.RefreshRadius();
                    appearance.UpdateVisibility();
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
            sound.First,
            animation.DevourPanel,
            animation.WindowCloseCheck,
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
