using System.Runtime.InteropServices;

namespace SingularityDesktop;

// The hook exists only during explicitly requested recording, is scoped to
// the foreground recorder, and never logs or saves raw keyboard events.
internal sealed class ShortcutRecorder : IDisposable
{
    readonly bool allowClear;
    readonly Form owner;
    readonly Control target;
    readonly Func<uint, int, bool> accept;
    readonly Action<string> hint;
    readonly Action cancel;
    delegate IntPtr Hook(int code, IntPtr w, IntPtr l);
    readonly Hook callback;
    IntPtr handle;
    bool queued;
    int generation;

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int id, Hook callback, IntPtr module, uint thread);

    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr h);

    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int v);

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? name);

    readonly HashSet<int> down = [],
        consumed = [];
    (uint mod, int key)? pending;

    internal ShortcutRecorder(
        Form owner,
        Control target,
        Func<uint, int, bool> accept,
        Action<string> hint,
        Action cancel,
        bool allowClear = false
    )
    {
        this.allowClear = allowClear;
        this.owner = owner;
        this.target = target;
        this.accept = accept;
        this.hint = hint;
        this.cancel = cancel;
        callback = Receive;
    }

    internal bool Start()
    {
        Stop();
        foreach (int v in new[] { 0xa0, 0xa1, 0xa2, 0xa3, 0xa4, 0xa5, 0x5b, 0x5c })
            if ((GetAsyncKeyState(v) & 0x8000) != 0)
                down.Add(v);
        handle = SetWindowsHookEx(13, callback, GetModuleHandle(null), 0);
        return handle != IntPtr.Zero;
    }

    internal void Stop()
    {
        generation++;
        var h = handle;
        handle = IntPtr.Zero;
        if (h != IntPtr.Zero)
            UnhookWindowsHookEx(h);
        down.Clear();
        consumed.Clear();
        queued = false;
        pending = null;
    }

    internal uint Modifier =>
        ShortcutKeys.ModifierFromKeys(
            down.Contains(0x11) || down.Contains(0xa2) || down.Contains(0xa3),
            down.Contains(0x12) || down.Contains(0xa4) || down.Contains(0xa5),
            down.Contains(0x10) || down.Contains(0xa0) || down.Contains(0xa1),
            down.Contains(0x5b) || down.Contains(0x5c)
        );
    bool OwnsFocus =>
        !owner.IsDisposed
        && target.Visible
        && target.Focused
        && GetForegroundWindow() == owner.Handle;

    void Queue(Action action)
    {
        int token = generation;
        try
        {
            owner.BeginInvoke(
                (Action)(
                    () =>
                    {
                        if (handle != IntPtr.Zero && token == generation && OwnsFocus)
                            action();
                    }
                )
            );
        }
        catch { }
    }

    // Tests can exercise this pure chord state machine without injecting system
    // input or installing a hook. Returns whether the event was consumed.
    internal bool Feed(int k, bool press)
    {
        if (!press)
        {
            down.Remove(k);
            bool swallow = consumed.Remove(k);
            if (pending is { } chord && down.Count == 0 && !queued)
            {
                queued = true;
                pending = null;
                Queue(() =>
                {
                    queued = false;
                    accept(chord.mod, chord.key);
                });
            }
            return swallow;
        }
        if (!down.Add(k))
            return consumed.Contains(k);
        consumed.Add(k);
        if (queued || pending.HasValue || ShortcutKeys.IsModifier(k))
            return true;
        var mod = Modifier;
        if (k == 0x1b && mod == 0)
        {
            Queue(cancel);
            return true;
        }
        if (allowClear && mod == 0 && k == 8)
        {
            pending = (mod, k);
            return true;
        }
        if (!Config.ValidShortcut(mod, k))
        {
            Queue(() => hint("Hold Ctrl, Alt, Shift or Windows and press a key. Esc cancels."));
            return true;
        }
        pending = (mod, k);
        Queue(() =>
            hint(
                "Release the keys to record "
                    + Config.ModifierName(mod)
                    + "+"
                    + ShortcutKeys.Label(k)
                    + "."
            )
        );
        return true;
    }

    IntPtr Receive(int code, IntPtr w, IntPtr l)
    {
        if (code < 0 || handle == IntPtr.Zero || !OwnsFocus)
            return CallNextHookEx(handle, code, w, l);
        int msg = (int)w,
            k = Marshal.ReadInt32(l);
        bool press = msg is 0x100 or 0x104,
            release = msg is 0x101 or 0x105;
        if (!press && !release)
            return CallNextHookEx(handle, code, w, l);
        return Feed(k, press) ? (IntPtr)1 : CallNextHookEx(handle, code, w, l);
    }

    public void Dispose() => Stop();
}
