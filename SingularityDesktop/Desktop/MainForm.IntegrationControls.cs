using System.Diagnostics;

namespace SingularityDesktop;

sealed partial class MainForm
{
    bool integrationRefresh;

    sealed record IntegrationControls(
        Control BinCheck,
        Action RefreshValues,
        Action RefreshStartupStatus,
        Action StopTimer
    );

    IntegrationControls BuildIntegrationControls(Action<int> openStudio)
    {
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
        side.Controls.Add(ButtonFor("Performance & Graphics", () => openStudio(1)));
        side.Controls.Add(ButtonFor("Display profiles", () => openStudio(2)));
        side.Controls.Add(ButtonFor("Presets", () => openStudio(3)));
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

        void RefreshValues()
        {
            binCheck.Checked = cfg.BlackHoleRecycleIcon;
            binSize.Value = cfg.RecycleArtworkSize;
            binOffset.Value = cfg.RecycleArtworkOffset;
            binRotation.Value = cfg.RecycleArtworkRotation;
            startupCheck.Checked = cfg.StartAtSignIn;
        }

        return new(binCheck, RefreshValues, RefreshStartupStatus, binTimer.Stop);
    }
}
