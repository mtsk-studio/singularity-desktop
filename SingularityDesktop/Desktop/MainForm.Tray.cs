using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm : Form
{
    internal static Icon UpdateBadge(Icon source)
    {
        int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
        using var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.DrawIcon(source, new Rectangle(0, 0, size, size));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float diameter = size * .43f,
                rim = Math.Max(1f, size / 16f);
            float x = size - diameter - rim;
            g.FillEllipse(Brushes.Black, x - rim, 0, diameter + 2 * rim, diameter + 2 * rim);
            using var red = new SolidBrush(Color.FromArgb(255, 48, 52));
            g.FillEllipse(red, x, rim, diameter, diameter);
        }
        var handle = bitmap.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(handle).Clone();
        }
        finally
        {
            Native.DestroyIcon(handle);
        }
    }

    NotifyIcon CreateTray()
    {
        var trayIcon = SystemIcons.Application;
        var ico = Path.Combine(AppContext.BaseDirectory, "WebWallpaper", "app.ico");
        bool ownsIcon = File.Exists(ico);
        if (ownsIcon)
            trayIcon = new Icon(ico);
        Icon = trayIcon;
        var tray = new NotifyIcon
        {
            Icon = trayIcon,
            Visible = !auditMode,
            Text = "Singularity Interactive Desktop",
        };
        Icon? badged = null;
        void ShowAvailability(Version? version)
        {
            if (closing || IsDisposed)
                return;
            try
            {
                tray.Text =
                    version == null
                        ? "Singularity Interactive Desktop"
                        : $"Singularity - Update available: {version.ToString(3)}";
                tray.Icon = version == null ? trayIcon : (badged ??= UpdateBadge(trayIcon));
            }
            catch (Exception ex)
            {
                Report("Tray badge unavailable: " + ex.Message);
            }
        }
        updater.AvailabilityChanged += ShowAvailability;
        var menu = new ContextMenuStrip();
        menu.Items.Add("Settings", null, (s, e) => ToggleSettings());
        menu.Items.Add("Activate / deactivate Singularity", null, (s, e) =>
        {
            try
            {
                if (wallpaper == null)
                    ActivateWallpaper();
                else
                    StopWallpaper();
            }
            catch (Exception ex)
            {
                Report(ex.Message);
            }
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Uninstall Singularity", null, (_, _) =>
        {
            try
            {
                InstalledCopy.Remove(() =>
                    MessageBox.Show(
                        "Open the registered Singularity uninstaller? Windows will ask before removing the application. You can keep your settings and presets.",
                        "Uninstall Singularity",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2
                    ) == DialogResult.Yes
                );
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
            catch (Exception ex)
            {
                MessageBox.Show(
                    ex.Message,
                    "Uninstall Singularity",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning
                );
            }
        });
        menu.Items.Add("Exit Singularity", null, (s, e) => Close());
        tray.ContextMenuStrip = menu;
        tray.MouseClick += (s, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ToggleSettings();
        };
        Disposed += (_, _) =>
        {
            updater.AvailabilityChanged -= ShowAvailability;
            badged?.Dispose();
            menu.Dispose();
            if (ownsIcon)
                trayIcon.Dispose();
        };
        return tray;
    }
}
