using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

// Record real desktop pointer paths, including crossings between UI timer ticks.
// Never suppress or inject mouse input; Explorer still owns the original gesture.
internal sealed class DesktopMouseTrace : IDisposable
{
    public readonly record struct Sample(int Message, Point Position, bool DesktopStart);

    [StructLayout(LayoutKind.Sequential)]
    struct MouseData
    {
        public int X,
            Y;
        public uint Data,
            Flags,
            Time;
        public UIntPtr Extra;
    }

    delegate IntPtr HookProc(int n, IntPtr w, IntPtr l);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int id, HookProc cb, IntPtr module, uint thread);

    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr h);

    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? m);

    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);

    readonly ConcurrentQueue<Sample> samples = new();
    readonly Thread thread;
    HookProc? cb;
    IntPtr hook,
        desktopList;
    volatile uint tid;
    volatile bool stopping,
        ready,
        active;
    bool down;
    int count,
        overflow;
    public bool Ready => ready;

    public void SetActive(bool value)
    {
        active = value;
        if (!value)
            Drain(out _);
    }

    public void SetDesktopList(IntPtr h) => Interlocked.Exchange(ref desktopList, h);

    public DesktopMouseTrace()
    {
        thread = new Thread(Run) { IsBackground = true, Name = "Singularity mouse trace" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    void Run()
    {
        tid = GetCurrentThreadId();
        cb = Callback;
        using var context = new ApplicationContext();
        hook = SetWindowsHookEx(14, cb, GetModuleHandle(null), 0);
        ready = hook != IntPtr.Zero;
        try
        {
            if (ready && !stopping)
                Application.Run(context);
        }
        finally
        {
            ready = false;
            if (hook != IntPtr.Zero)
                UnhookWindowsHookEx(hook);
        }
    }

    IntPtr Callback(int n, IntPtr w, IntPtr l)
    {
        if (n >= 0 && !stopping && active)
        {
            int msg = w.ToInt32();
            if (msg == 0x201 || msg == 0x202 || msg == 0x200 && down)
            {
                var m = Marshal.PtrToStructure<MouseData>(l);
                var p = new Point(m.X, m.Y);
                bool desktop = false;
                if (msg == 0x201)
                {
                    down = true;
                    var list = Interlocked.CompareExchange(
                        ref desktopList,
                        IntPtr.Zero,
                        IntPtr.Zero
                    );
                    var h = Native.WindowFromPoint(new Native.Pt(p.X, p.Y));
                    desktop = Native.IsDesktopHitWindow(list, h);
                }
                if (msg == 0x202)
                    down = false;
                if (Interlocked.Increment(ref count) <= 16384)
                    samples.Enqueue(new(msg, p, desktop));
                else
                {
                    Interlocked.Decrement(ref count);
                    Interlocked.Exchange(ref overflow, 1);
                }
            }
        }
        return CallNextHookEx(hook, n, w, l);
    }

    public IReadOnlyList<Sample> Drain(out bool lost)
    {
        List<Sample>? list = null;
        while (samples.TryDequeue(out var x))
        {
            Interlocked.Decrement(ref count);
            (list ??= new()).Add(x);
        }
        lost = Interlocked.Exchange(ref overflow, 0) != 0;
        return list is null ? Array.Empty<Sample>() : list;
    }

    public void Dispose()
    {
        stopping = true;
        if (tid != 0)
            PostThreadMessage(tid, 0x12, IntPtr.Zero, IntPtr.Zero);
        thread.Join(1000);
    }
}
