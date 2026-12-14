using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed partial class MainForm
{
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    bool escapeRegistered,
        devourQueued,
        desktopReady;
    long devourLastUsed;
    long devourQueueUntil;
    string? devourTargetDevice;
    DevourHost? devour;
    WindowCloseAnimation? windowClose;
    DevourMode queuedMode;
    bool modeEditing;
    readonly Dictionary<DevourMode, DevourBinding> registeredModes = new();
    readonly Dictionary<DevourMode, DevourBinding> priorityModes = new();
    DevourPriorityHook? priorityHook;
    string modeRegistrationSignature = "";
    long modeRetry,
        nextModeCheck;
    const int ModeHotkeyBase = 0x5360;

    void ClearModeHotkeys()
    {
        priorityHook?.Dispose();
        priorityModes.Clear();
        foreach (var mode in registeredModes.Keys.ToArray())
            UnregisterHotKey(Handle, ModeHotkeyBase + (int)mode);
        registeredModes.Clear();
        modeRegistrationSignature = "";
    }

    bool InstallPriority()
    {
        priorityHook ??= new(mode =>
        {
            try
            {
                BeginInvoke(
                    (Action)(
                        () =>
                        {
                            if (
                                !closing
                                && !modeEditing
                                && EffectsActive
                                && cfg.DevourEnabled
                                && priorityModes.ContainsKey(mode)
                            )
                                DevourToggle(mode);
                        }
                    )
                );
            }
            catch { }
        });
        return priorityHook.SetBindings(priorityModes);
    }

    bool InstallBindings(Dictionary<DevourMode, DevourBinding> desired, bool strict = false)
    {
        foreach (var p in desired)
        {
            if (
                RegisterHotKey(
                    Handle,
                    ModeHotkeyBase + (int)p.Key,
                    0x4000 | p.Value.Modifier,
                    (uint)p.Value.Key
                )
            )
                registeredModes[p.Key] = p.Value;
            else if (p.Key == DevourMode.Shutdown)
            {
                if (strict)
                {
                    ClearModeHotkeys();
                    return false;
                }
                Report("Shutdown shortcut is occupied; choose another shortcut.");
            }
            else
                priorityModes[p.Key] = p.Value;
        }
        if (!InstallPriority())
        {
            ClearModeHotkeys();
            return false;
        }
        return true;
    }

    void UpdateModeHotkeys(bool force = false)
    {
        if (auditMode || closing || modeEditing || !IsHandleCreated)
            return;
        long check = Environment.TickCount64;
        if (!force && check < nextModeCheck)
            return;
        nextModeCheck = check + 250;
        bool want = EffectsActive;
        var desired = want
            ? DevourModes.Normalize(cfg.DevourModeBindings)
            : new Dictionary<DevourMode, DevourBinding>();
        if (!cfg.DevourEnabled)
            desired.Remove(DevourMode.Classic);
        string signature = string.Join(
            ";",
            desired.Select(p => $"{p.Key}:{p.Value.Modifier}:{p.Value.Key}")
        );
        long now = Environment.TickCount64;
        if (
            signature == modeRegistrationSignature
            && registeredModes.Count + priorityModes.Count == desired.Count
        )
            return;
        if (signature == modeRegistrationSignature && !force && now - modeRetry < 3000)
            return;
        ClearModeHotkeys();
        bool ok = InstallBindings(desired);
        if (ok)
        {
            foreach (var p in registeredModes)
                Report("Devour " + p.Key + " shortcut ready.");
            foreach (var p in priorityModes)
                Report("Devour " + p.Key + " shortcut priority hook ready.");
        }
        else
            Report("Devour priority hook unavailable; shortcuts not installed. Retrying.");
        modeRegistrationSignature = signature;
        modeRetry = now;
    }

    internal bool SaveModeBindings(Dictionary<DevourMode, DevourBinding> next)
    {
        if (DevourModes.Normalize(next).Count != next.Count)
            return false;
        var old = cfg.DevourModeBindings;
        ClearModeHotkeys();
        if (!auditMode && !InstallBindings(next, true))
            return false;
        try
        {
            cfg.DevourModeBindings = new(next);
            if (cfg.PreviewBaseline != null)
                cfg.PreviewBaseline.DevourModeBindings = new(next);
            cfg.Save();
        }
        catch
        {
            ClearModeHotkeys();
            cfg.DevourModeBindings = old;
            if (cfg.PreviewBaseline != null)
                cfg.PreviewBaseline.DevourModeBindings = old;
            return false;
        }
        // The edit dialog stays active until it closes; do not intercept its input.
        ClearModeHotkeys();
        Changed(false);
        return true;
    }

    void EditModeShortcuts()
    {
        if (devour?.Busy == true || modeEditing)
            return;
        devourQueued = false;
        devourTargetDevice = null;
        modeEditing = true;
        ClearModeHotkeys();
        using var dialog = new ModeShortcutDialog(cfg.DevourModeBindings, SaveModeBindings);
        cancelShortcutRecording = () => dialog.Close();
        try
        {
            dialog.ShowDialog(this);
        }
        finally
        {
            cancelShortcutRecording = null;
            modeEditing = false;
            if (!closing && !updating)
                UpdateDevourHotkey(true);
        }
    }

    const int DevourEscapeId = 0x5345;

    void DevourChanged()
    {
        devourLastUsed = Environment.TickCount64;
        if (closing)
            return;
        foreach (var w in Surfaces())
            w.UpdateBudget(false, devour?.Busy == true);
        UpdateDevourHotkey(true);
        UpdateOverlay();
        if (devour?.Busy != true)
        {
            Reset();
            wasDown = (Native.GetAsyncKeyState(1) & 0x8000) != 0;
            nextSnapshot = 0;
        }
    }

    Wallpaper? DevourTarget()
    {
        if (devourQueued && devourTargetDevice != null)
            return Surfaces().FirstOrDefault(w => w.Device == devourTargetDevice);
        var fg = Native.GetForegroundWindow();
        return (
            fg != IntPtr.Zero
                ? Surfaces().FirstOrDefault(w => w.Device == Screen.FromHandle(fg).DeviceName)
                : null
        )
            ?? SurfaceAt(Cursor.Position)
            ?? wallpaper;
    }

    bool queryingSession;

    void StartShutdownDevour(bool servicing = false)
    {
        if (!EffectsActive || auditMode || !cfg.DevourModeBindings.ContainsKey(DevourMode.Shutdown))
            return;
        if (devour?.Busy == true)
        {
            if (devour.ActiveMode == DevourMode.Shutdown)
                devour.RequestRestore();
            return;
        }
        if (devourQueued && !servicing)
        {
            devourQueued = false;
            devourTargetDevice = null;
            Report("Queued Devour cancelled.");
            return;
        }
        if (
            !desktopReady
            || studioWindow != null
            || recordingShortcut
            || captures.Count != 0
            || Surfaces().Any(w => w.View.Playing)
            || recycleLayer.Dragging
        )
        {
            Report(
                "Shutdown Devour unavailable: finish current interactions or wait for the renderer."
            );
            return;
        }
        var current = DevourTarget();
        if (current == null || !current.Ready || !current.Config.HoleEnabled)
        {
            Report("Shutdown Devour requires a ready black hole.");
            return;
        }
        EnsureDevour();
        if (devour?.Ready != true)
        {
            if (!devourQueued)
            {
                queuedMode = DevourMode.Shutdown;
                devourTargetDevice = current.Device;
                devourQueued = true;
                devourQueueUntil = Environment.TickCount64 + 15000;
                Report("Shutdown Devour preparing; repeat shortcut to cancel.");
            }
            return;
        }
        devourQueued = false;
        devourTargetDevice = null;
        // The deliberately assigned shutdown shortcut is the explicit user action.
        // Escape or the same shortcut cancels until the final black frame.
        devour.Begin(
            current.Config,
            current.SetDevourHoleHidden,
            current.Bounds,
            cfg.DevourSpeed,
            cfg.DevourBlast,
            current.TakeDevourRocks,
            current.ReturnDevourRocks,
            current.UnpinDevourRocks,
            current.TakeDevourDisc,
            current.TakeDevourMatter,
            ShutdownIntent.ConfirmedPowerOff,
            cfg.ShutdownDevourSeconds,
            () =>
            {
                cfg.Save();
                ShutdownDevour.RequestPowerOff();
                Report("Windows graceful shutdown requested.");
            }
        );
    }

    void DevourToggle(DevourMode requested, bool servicing = false)
    {
        if (requested == DevourMode.Shutdown)
        {
            StartShutdownDevour(servicing);
            return;
        }
        if (requested != DevourMode.Classic)
            return;
        if (devour?.Busy == true)
        {
            if (devour.ActiveMode != requested)
            {
                Report("Finish the current Devour behavior before starting another.");
                return;
            }
            if (devour.Phase == "restore")
            {
                Report("Devour restoration in progress; press again after it finishes.");
                return;
            }
            devour.RequestRestore();
            return;
        }
        if (recordingShortcut)
            return;
        if (devourQueued && !servicing)
        {
            devourQueued = false;
            devourTargetDevice = null;
            Report("Queued Devour cancelled.");
            return;
        }
        if (!cfg.DevourEnabled || wallpaper == null)
        {
            devourQueued = false;
            Report("Devour is disabled or wallpaper inactive.");
            return;
        }
        var current = DevourTarget();
        if (current == null || !current.Config.HoleEnabled)
        {
            devourQueued = false;
            devourTargetDevice = null;
            Report("Devour unavailable on a display without an active black hole.");
            return;
        }
        EnsureDevour();
        if (
            !desktopReady
            || !current.Ready
            || devour?.Ready != true
            || captures.Count > 0
            || Surfaces().Any(w => w.View.Playing)
            || recycleLayer.Dragging
        )
        {
            if (!devourQueued)
            {
                queuedMode = requested;
                devourTargetDevice = current.Device;
                devourQueued = true;
                devourQueueUntil = Environment.TickCount64 + 15000;
                Report(
                    "Devour request retained for "
                        + current.Device
                        + " until renderer and capture are ready."
                );
            }
            return;
        }
        devourQueued = false;
        devourTargetDevice = null;
        devour.Begin(
            current.Config,
            current.SetDevourHoleHidden,
            current.Bounds,
            cfg.DevourSpeed,
            cfg.DevourBlast,
            current.TakeDevourRocks,
            current.ReturnDevourRocks,
            current.UnpinDevourRocks,
            current.TakeDevourDisc,
            current.TakeDevourMatter
        );
    }

    void ServiceDevourRequest()
    {
        if (!devourQueued)
            return;
        if (
            !EffectsActive
            || (queuedMode == DevourMode.Classic && !cfg.DevourEnabled)
            || (
                queuedMode == DevourMode.Shutdown
                && !cfg.DevourModeBindings.ContainsKey(DevourMode.Shutdown)
            )
            || Environment.TickCount64 >= devourQueueUntil
            || DevourTarget() == null
        )
        {
            devourQueued = false;
            devourTargetDevice = null;
            Report("Devour pending request expired or disabled.");
            return;
        }
        if (recordingShortcut || recycleLayer.Dragging)
            return;
        EnsureDevour();
        if (
            desktopReady
            && DevourTarget()?.Ready == true
            && devour?.Ready == true
            && captures.Count == 0
            && !Surfaces().Any(w => w.View.Playing)
        )
            DevourToggle(queuedMode, true);
    }

    bool recordingShortcut => modeEditing;
    Action? cancelShortcutRecording;

    void UpdateDevourHotkey(bool force = false)
    {
        if (closing || !IsHandleCreated)
            return;
        bool busy = devour?.Busy == true;
        UpdateModeHotkeys(force);
        bool escapeWant = busy && devour!.OwnsForeground;
        if (escapeWant && !escapeRegistered)
            escapeRegistered = RegisterHotKey(Handle, DevourEscapeId, 0x4000, 0x1B);
        else if (!escapeWant && escapeRegistered)
        {
            UnregisterHotKey(Handle, DevourEscapeId);
            escapeRegistered = false;
        }
    }
}
