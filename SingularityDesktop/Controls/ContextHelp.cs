using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;

namespace SingularityDesktop;

internal static class ContextHelp
{
    static readonly Dictionary<string, string> Copy = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Animate stars"] =
            "Moves nearby stars around the black hole and animates the gravitational light-bending pattern.",
        ["Nebula"] =
            "Adds a soft violet dust cloud and subtle colored distant stars. Nebula intensity and star count control how visible it is.",
        ["Debris"] =
            "Shows drifting rocky fragments. Turning it off hides them without resetting their positions; new rocks enter from the screen edges.",
        ["Edge View"] =
            "View the black hole from the side, with the glowing accretion disc seen edge-on. This view has its own appearance settings.",
        ["Top View"] =
            "View the black hole from above, with a circular accretion disc. This view has its own appearance settings.",
        ["Edge"] =
            "View the black hole from the side. This view has its own appearance and motion settings.",
        ["Top"] =
            "View the black hole from above. This view has its own appearance and motion settings.",
        ["White"] =
            "Uses white light for icon capture and ejection effects, regardless of the icon's colors.",
        ["Icon-based color"] =
            "Uses the dominant color of the captured icon for its visual effect.",
        ["Visual only"] =
            "Plays the black-hole capture effect and returns the icon without moving it to another location.",
        ["Eject opposite"] =
            "After capture, moves the icon to the opposite side of the desktop where space is available.",
        ["Eject"] = "After capture, moves the icon to an available opposite-side location.",
        ["Recycle Bin"] =
            "Moves eligible files to the Windows Recycle Bin after capture; confirmation is required before selecting this mode.",
        ["Send to Recycle Bin"] =
            "Moves eligible files to the Windows Recycle Bin after capture; confirmation is required before selecting this mode.",
        ["Random"] = "After capture, moves the icon to a random available desktop location.",
        ["Sound 1"] = "Uses the first restoration explosion sound: Explosion FX.",
        ["Sound 2"] = "Uses the second restoration explosion sound: Large Realistic Explosion 08.",
        ["Black hole vibration"] =
            "Adds a brief vibration to the black hole during capture and other supported effects.",
        ["Black-hole vibration"] =
            "Adds a brief vibration to the black hole during capture effects.",
        ["Enable icon capture"] =
            "Capture needs free icon placement. Right-click the desktop, open View and clear both Auto arrange icons and Align icons to grid. Singularity leaves those settings unchanged.",
        ["Devour sound effects"] =
            "Plays sound effects during the Devour animation, including the selected restoration explosion.",
        ["Icon interaction sounds"] = "Plays sound effects when icons are captured or ejected.",
        ["Window closing sound"] = "Plays sound during the black-hole window-closing animation.",
        ["Classic"] =
            "Original cinematic absorption and rebirth, without changing Windows power state.",
        ["Shutdown"] =
            "Absorbs the desktop and uses Classic's explosion to eject fragments offscreen, then requests shutdown.",
        ["Shutdown absorption duration"] =
            "Sets the length of the absorption phase before the automatic Classic explosion.",
        ["Check for updates"] =
            "Checks the official GitHub stable release and offers a verified update if available.",
        ["Black hole size"] = "Changes the visible size of the black hole.",
        ["Effect radius"] =
            "Changes the radius within which desktop objects interact with the black hole.",
        ["Classic animation speed"] = "Changes the speed of Classic absorption and restoration.",
        ["Idle delay"] = "Controls the delay before an automatic action.",
        ["Behavior shortcuts"] =
            "Assign separate Classic and Shutdown shortcuts. Shutdown requires an assigned free shortcut and starts directly. Escape cancels before power-off. Win+L stays protected.",
        ["Reset"] =
            "Restores Classic to Ctrl+D and clears Shutdown. Save shortcuts applies the reset.",
        ["Save shortcuts"] =
            "Validates and saves each mode shortcut together. Cancel discards all changes.",
        ["Shortcut modifier"] = "Choose a modifier or disable the direct mode shortcut.",
        ["Shortcut key"] = "Choose a supported keyboard key for this direct mode shortcut.",
        ["Enable Devour"] =
            "Enables Classic Devour; a separately assigned Shutdown shortcut works while Singularity is active.",
        ["Black hole window closing"] =
            "Normal windows fold into the corner black hole. Maximized windows break into fragments and spiral into the center black hole.",
        ["Normal window speed"] =
            "Controls the corner cloth absorption speed independently of maximized windows.",
        ["Maximized Devour speed"] =
            "Controls how quickly a maximized window fragments and spirals into the central black hole.",
        ["Black hole Recycle Bin icon"] =
            "Uses Singularity artwork for the Windows Recycle Bin; disabling restores its original icon.",
        ["Startup permission"] =
            "Allows Singularity to launch at Windows sign-in. Windows startup permission is still respected.",
        ["Use personal preset"] =
            "Previews the saved personal settings on this display. Apply to keep them.",
        ["Use preset"] =
            "Previews the saved personal settings on this display. Apply to keep them.",
        ["Rename"] = "Changes the name of this personal preset without changing its settings.",
        ["Update"] =
            "Saves the last applied display settings to this personal preset after confirmation.",
        ["Delete"] = "Deletes only this saved personal preset after confirmation.",
        ["Save"] = "Saves the entered personal preset name.",
        ["+ Add preset 1"] = "Saves the last applied settings in personal preset slot 1.",
        ["+ Add preset 2"] = "Saves the last applied settings in personal preset slot 2.",
        ["+ Add preset 3"] = "Saves the last applied settings in personal preset slot 3.",
        ["Auto Align"] =
            "Returns the effect circle to the exact center of the full display without changing its radius.",
        ["Visual customization"] =
            "Opens Studio to customize the current view, colors, disc, stars and environment.",
        ["Open visual studio"] =
            "Opens Studio to customize the current view, colors, disc, stars and environment.",
        ["Performance & Graphics"] =
            "Opens Studio graphics controls for renderer, GPU, resolution and frame limit.",
        ["Display profiles"] = "Opens per-display wallpaper and capture configuration.",
        ["Presets"] = "Opens built-in presets and profile import/export.",
        ["GitHub"] = "Opens the official Singularity source repository and releases.",
        ["Record a key"] =
            "Records a new Devour keyboard shortcut. Press the desired key combination, or Escape to cancel.",
        ["Recording..."] =
            "Press the desired shortcut combination; click again or press Escape to cancel.",
        ["Activate"] = "Starts the interactive wallpaper renderer and enabled effects.",
        ["Deactivate"] =
            "Stops the interactive wallpaper and restores the previous desktop wallpaper when possible.",
        ["Reset to defaults"] = "Resets app settings to their defaults after confirmation.",
        ["Show logs"] = "Shows the application's diagnostic activity log.",
        ["Hide logs"] = "Hides the application's diagnostic activity log.",
        ["Appearance"] = "Opens the controls for black-hole view, size, stars and motion.",
        ["Gravity & Capture"] =
            "Opens the effect-circle, alignment, capture actions and interaction settings.",
        ["Devour"] = "Opens settings for the desktop absorption and restoration animation.",
        ["Window effects"] = "Opens settings for the black-hole window-closing animation.",
        ["Sound"] = "Opens the controls for Devour, icon and window-closing audio.",
        ["Advanced"] = "Opens performance, display, preset and system settings.",
        ["Dock sidebar right"] = "Moves the sidebar to the right edge of the display.",
        ["Dock sidebar left"] = "Moves the sidebar to the left edge of the display.",
        ["Close settings"] = "Hides the settings sidebar without stopping the wallpaper.",
        ["Close window"] = "Closes this window.",
        ["Close"] = "Closes Studio and restores any changes that were not applied.",
        ["Apply"] = "Saves the current Studio settings and makes the preview permanent.",
        ["Reset visual effects"] =
            "Resets both views and all Studio display and graphics settings in the preview. Saved personal presets and sidebar permissions are preserved.",
        ["Copy appearance to other view"] =
            "Copies the current view's appearance and motion settings to the other view; Apply keeps the copy.",
        ["Preview optimized profile"] =
            "Selects a hardware-aware renderer, adapter, quality ceiling and frame limit for preview.",
        ["Golden Horizon"] = "Previews a warm amber disc and softly illuminated star field.",
        ["Emerald Aurora"] =
            "Previews an emerald disc with violet and green dust and orbiting stars.",
        ["Glacial Void"] = "Previews a cool blue-white disc with restrained bloom.",
        ["Crimson Nebula"] = "Previews a deep crimson disc with subtle Edge elongation.",
        ["Violet Debris Belt"] =
            "Previews a violet accretion disc, nebula, moving stars and drifting rocky fragments.",
        ["Obsidian"] = "Previews a monochrome disc with restrained glow and sparse stars.",
        ["Event Horizon (inspired)"] =
            "Previews an artistic warm ring inspired by radio-telescope imagery, not an actual observation.",
        ["Show black hole on this display"] =
            "Shows the central disc on this display. Turning it off retains the space environment and disables capture and Devour on this display.",
        ["Export display profile (both views)"] =
            "Saves both views and the current profile to a shareable JSON file.",
        ["Import preset / profile JSON"] =
            "Loads a validated JSON preset for preview without enabling restricted capture or startup permissions.",
        ["Battery saver (20% or lower, or Windows low battery)"] =
            "While unplugged, use a static image or lower frame rate at 20% charge or below, or when Windows reports low or critical battery.",
        ["Enable wallpaper on this display"] =
            "Activates Singularity on the selected secondary display.",
        ["Enable icon capture on this display"] =
            "Allows non-destructive capture on this display. Desktop View must have Auto arrange icons and Align icons to grid turned off.",
        ["White capture effects"] =
            "Uses white capture effects instead of colors sampled from icons.",
        ["Standard"] = "Uses the standard procedural accretion disc structure.",
        ["Thin disc"] = "Uses a thinner procedural accretion disc.",
        ["Turbulent disc"] = "Adds more turbulence to the procedural accretion disc.",
        ["Photon ring"] = "Emphasizes the photon ring in the procedural renderer.",
        ["Video (lightweight)"] = "Uses the original animated video with low rendering overhead.",
        ["Static image (minimum load)"] =
            "Uses a still image rather than continuous black-hole animation.",
        ["Real-time GPU"] =
            "Generates the black-hole disc using the GPU, subject to hardware capacity and adaptive quality.",
        ["Auto (hardware + adaptive)"] =
            "Automatically selects and adjusts the renderer and quality to suit available hardware.",
        ["Cancel"] = "Closes this confirmation without making the proposed change.",
        ["Continue"] = "Confirms the action described in the dialog.",
        ["Reset all"] = "Confirms resetting all settings described in the dialog.",
    };
    static readonly ConditionalWeakTable<Control, object> attached = new(),
        treeAttached = new();
    static readonly ConditionalWeakTable<Form, HelpSession> sessions = new();

    internal static string Describe(Control c)
    {
        string name = c.AccessibleName ?? c.Text;
        if (c is SectionHeader && c.Text == "Recycle Bin")
            return "Opens settings for the custom Recycle Bin artwork, size and rotation.";
        if (Copy.TryGetValue(c.Text, out var text))
            return text;
        var canonical = c.Text.TrimEnd('.', '\u2026');
        if (Copy.TryGetValue(canonical + ".", out text))
            return text;
        if (Copy.TryGetValue(name, out text))
            return text;
        if (!string.IsNullOrWhiteSpace(c.AccessibleDescription))
            return c.AccessibleDescription;
        if (c.Name == "CheckForUpdates")
            return Copy["Check for updates"];
        if (c is TrackBar)
        {
            var label = name.Trim();
            return string.IsNullOrWhiteSpace(label)
                ? "Adjust this value using the slider or arrow keys."
                : "Adjust " + label.ToLowerInvariant() + " using the slider or arrow keys.";
        }
        if (
            c is ButtonBase
            && c is not ModeShortcutDialog.RecordingDot
            && !string.IsNullOrWhiteSpace(name)
        )
            return c is CheckBox
                ? "Turns " + name.ToLowerInvariant() + " on or off."
                : "Select " + name + " to perform this action.";
        if (c is ModeShortcutDialog.RecordingDot)
            return "Click to record this mode. Backspace clears its shortcut; Escape cancels recording.";
        if (c is ComboBox)
            return name.Contains("display", StringComparison.OrdinalIgnoreCase)
                ? "Choose the display or option to configure."
                : "Choose an option from the list. Use the arrow keys to navigate and Enter to select.";
        return "";
    }

    internal static void AttachTree(Control root)
    {
        Attach(root);
        if (treeAttached.TryGetValue(root, out _) == false)
        {
            treeAttached.Add(root, new object());
            root.ControlAdded += (s, e) =>
            {
                if (e.Control != null)
                    AttachTree(e.Control);
            };
        }
        foreach (Control child in root.Controls)
            AttachTree(child);
    }

    internal static void Attach(Control c)
    {
        if (c is not ButtonBase && c is not ComboBox && c is not TabControl && c is not TrackBar)
            return;
        if (attached.TryGetValue(c, out _))
            return;
        attached.Add(c, new object());
        if (
            Describe(c) is { Length: > 0 } text
            && string.IsNullOrWhiteSpace(c.AccessibleDescription)
        )
            c.AccessibleDescription = text;
        c.MouseEnter += (s, e) => Update(c);
        c.MouseMove += (s, e) => Update(c);
        c.MouseLeave += (s, e) => Hide(c);
        c.MouseDown += (s, e) => Hide(c);
        c.VisibleChanged += (s, e) =>
        {
            if (!c.Visible)
                Hide(c);
        };
        c.Disposed += (s, e) => Hide(c);
        c.TextChanged += (s, e) =>
        {
            if (c is not SectionHeader && Describe(c) is { Length: > 0 } next)
                c.AccessibleDescription = next;
        };
        if (c is ComboBox cb)
            cb.DropDown += (s, e) => Hide(c);
    }

    internal static void Update(Control c)
    {
        if (c.IsDisposed || !c.Visible)
            return;

        if (c.FindForm() is not Form f)
            return;
        if (c is TabControl tabs)
        {
            var pt = tabs.PointToClient(Cursor.Position);
            for (int i = 0; i < tabs.TabCount; i++)
            {
                var r = tabs.GetTabRect(i);
                if (r.Contains(pt))
                {
                    sessions
                        .GetValue(f, form => new HelpSession(form))
                        .Queue(c, tabs.TabPages[i].ToolTipText, r);
                    return;
                }
            }
            Hide(c);
            return;
        }
        if (Describe(c).Length > 0)
            sessions.GetValue(f, form => new HelpSession(form)).Queue(c);
    }

    internal static void Hide(Control c)
    {
        if (c.FindForm() is Form f && sessions.TryGetValue(f, out var x))
            x.Hide(c);
    }

    internal static void ShowNow(Control c)
    {
        if (c.FindForm() is Form f && Describe(c).Length > 0)
            sessions.GetValue(f, form => new HelpSession(form)).ShowNow(c);
    }

    internal static bool IsAttached(Control c) => attached.TryGetValue(c, out _);

    internal static Rectangle Above(
        Rectangle anchor,
        Rectangle work,
        Size popup,
        Point cursor,
        int gap
    )
    {
        int w = Math.Min(popup.Width, work.Width),
            h = Math.Min(popup.Height, work.Height);
        int x = Math.Clamp(anchor.Left + (anchor.Width - w) / 2, work.Left, work.Right - w),
            y = anchor.Top - h - gap;
        if (y >= work.Top)
            return new Rectangle(x, y, w, h);
        // At the top screen edge, keep the text beside the pointer rather than below it.
        int left = anchor.Left - gap - w,
            right = anchor.Right + gap;
        if (right + w <= work.Right)
            x = right;
        else if (left >= work.Left)
            x = left;
        else
            x = Math.Clamp(
                cursor.X > work.Left + work.Width / 2 ? work.Left : work.Right - w,
                work.Left,
                work.Right - w
            );
        return new Rectangle(x, work.Top, w, h);
    }

    sealed class HelpSession : IDisposable
    {
        readonly Form form;
        readonly ToolTip tip = new()
        {
            OwnerDraw = true,
            ShowAlways = true,
            UseAnimation = false,
            UseFading = false,
        };
        readonly System.Windows.Forms.Timer delay = new() { Interval = 450 };
        Control? target;
        Rectangle? anchor;
        string? custom;
        bool visible;
        string body = "";
        Font font = new("Segoe UI", 9f);

        internal HelpSession(Form owner)
        {
            form = owner;
            delay.Tick += (s, e) =>
            {
                delay.Stop();
                if (target is Control c && c.Visible && !c.IsDisposed)
                {
                    var pt = c.PointToClient(Cursor.Position);
                    if ((anchor ?? c.ClientRectangle).Contains(pt))
                        ShowNow(c, custom, anchor);
                    else
                        Hide(c);
                }
            };
            tip.Popup += (s, e) =>
            {
                e.ToolTipSize = Measure(target?.DeviceDpi ?? 96);
            };
            tip.Draw += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(SystemInformation.HighContrast ? SystemColors.Info : Theme.Background);
                var rect = new Rectangle(0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                using var border = new Pen(
                    SystemInformation.HighContrast ? SystemColors.InfoText : Theme.Line
                );
                g.DrawRectangle(border, rect);
                TextRenderer.DrawText(
                    g,
                    body,
                    font,
                    new Rectangle(12, 10, e.Bounds.Width - 24, e.Bounds.Height - 20),
                    SystemInformation.HighContrast ? SystemColors.InfoText : Theme.Text,
                    TextFormatFlags.WordBreak
                        | TextFormatFlags.NoPrefix
                        | TextFormatFlags.TextBoxControl
                );
            };
            form.Deactivate += (s, e) => Clear();
            form.VisibleChanged += (s, e) =>
            {
                if (!form.Visible)
                    Clear();
            };
            form.Disposed += (s, e) => Dispose();
        }

        Size Measure(int dpi)
        {
            int w = (int)Math.Round(286 * dpi / 96f);
            var size = TextRenderer.MeasureText(
                body,
                font,
                new Size(w - 24, 0),
                TextFormatFlags.WordBreak
                    | TextFormatFlags.NoPrefix
                    | TextFormatFlags.TextBoxControl
            );
            return new Size(w, Math.Max(38, size.Height + 22));
        }

        internal void Queue(Control c, string? message = null, Rectangle? bounds = null)
        {
            if (ReferenceEquals(c, target) && anchor == bounds && custom == message)
                return;
            Clear();
            target = c;
            anchor = bounds;
            custom = message;
            delay.Start();
        }

        internal void ShowNow(Control c, string? message = null, Rectangle? bounds = null)
        {
            if (visible && ReferenceEquals(c, target) && anchor == bounds && custom == message)
                return;
            Clear();
            target = c;
            anchor = bounds;
            custom = message;
            body = message ?? Describe(c);
            if (body.Length == 0)
                return;
            visible = true;
            var local = bounds ?? c.ClientRectangle;
            var absolute = c.RectangleToScreen(local);
            var work = Screen.FromControl(c).WorkingArea;
            var size = Measure(c.DeviceDpi);
            var placement = Above(
                absolute,
                work,
                size,
                Cursor.Position,
                Math.Max(12, SystemInformation.CursorSize.Height / 2)
            );
            tip.Show(body, c, c.PointToClient(placement.Location), 8000);
        }

        internal void Hide(Control c)
        {
            if (ReferenceEquals(target, c))
                Clear();
        }

        void Clear()
        {
            delay.Stop();
            if (target != null && !target.IsDisposed)
                tip.Hide(target);
            target = null;
            anchor = null;
            custom = null;
            visible = false;
        }

        public void Dispose()
        {
            Clear();
            delay.Dispose();
            tip.Dispose();
            font.Dispose();
        }
    }
}
