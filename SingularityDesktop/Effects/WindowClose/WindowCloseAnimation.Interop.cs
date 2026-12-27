using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SingularityDesktop;

internal sealed partial class WindowCloseAnimation
{
    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public int L,
            T,
            R,
            B;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MouseInfo
    {
        public Point Point;
        public uint Data,
            Flags,
            Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyInfo
    {
        public uint Key,
            Scan,
            Flags,
            Time;
        public UIntPtr Extra;
    }

    delegate IntPtr Hook(int code, IntPtr w, IntPtr l);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int id, Hook fn, IntPtr module, uint thread);

    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? module);

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern IntPtr GetShellWindow();

    [DllImport("user32.dll")]
    static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(Point p);

    [DllImport("user32.dll")]
    static extern IntPtr GetAncestor(IntPtr h, uint flags);

    [DllImport("user32.dll")]
    static extern bool IsWindow(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool IsZoomed(IntPtr h);

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int k);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    [DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr h);

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr h, out Rect r);

    [DllImport("user32.dll")]
    static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, System.Text.StringBuilder name, int maxCount);

    [DllImport("user32.dll")]
    static extern bool GetWindowDisplayAffinity(IntPtr h, out uint affinity);

    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr h, int attr, out Rect r, int size);

    [DllImport("user32.dll")]
    static extern IntPtr SendMessageTimeout(
        IntPtr h,
        uint msg,
        IntPtr w,
        IntPtr l,
        uint flags,
        uint timeout,
        out IntPtr result
    );
}
