using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm : Form
{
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
            menu.Dispose();
            if (ownsIcon)
                trayIcon.Dispose();
        };
        return tray;
    }
}
