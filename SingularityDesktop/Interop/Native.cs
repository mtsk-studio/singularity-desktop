using System.Runtime.InteropServices;
using System.Text;

namespace SingularityDesktop;

internal static partial class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Pt
    {
        public int X,
            Y;

        public Pt(int x, int y)
        {
            X = x;
            Y = y;
        }

        public Point Point => new(X, Y);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left,
            Top,
            Right,
            Bottom;
    }

    public delegate bool EnumProc(IntPtr hwnd, IntPtr l);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindow(string? cls, string? title);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindowEx(
        IntPtr parent,
        IntPtr after,
        string? cls,
        string? title
    );

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumProc f, IntPtr p);

    [DllImport("user32.dll")]
    public static extern bool EnumChildWindows(IntPtr parent, EnumProc f, IntPtr p);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, StringBuilder s, int n);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern IntPtr WindowFromPoint(Pt pt);

    [DllImport("user32.dll")]
    public static extern bool IsChild(IntPtr parent, IntPtr child);

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr h);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr h);

    [DllImport("user32.dll")]
    public static extern IntPtr GetParent(IntPtr h);

    [DllImport("user32.dll")]
    public static extern IntPtr GetWindow(IntPtr h, uint command);

    [DllImport("user32.dll")]
    public static extern bool ScreenToClient(IntPtr h, ref Pt p);

    [DllImport("user32.dll")]
    public static extern bool ClientToScreen(IntPtr h, ref Pt p);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr h, out Rect rect);

    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int v);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetParent(IntPtr child, IntPtr parent);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    public static extern int GetWindowLong(IntPtr h, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    public static extern int SetWindowLong(IntPtr h, int index, int value);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(
        IntPtr h,
        IntPtr after,
        int x,
        int y,
        int cx,
        int cy,
        uint flags
    );

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetLayeredWindowAttributes(
        IntPtr hwnd,
        uint key,
        byte alpha,
        uint flags
    );

    [DllImport("user32.dll")]
    public static extern bool DestroyIcon(IntPtr h);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(
        string path,
        uint attr,
        out FileInfoData info,
        uint size,
        uint flags
    );

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileInfoData
    {
        public IntPtr icon;
        public int index;
        public uint attributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string display;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string type;
    }

    [DllImport("shell32.dll")]
    static extern int SHGetNameFromIDList(IntPtr pidl, uint sigdn, out IntPtr name);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(
        string path,
        IntPtr bc,
        ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem item
    );

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern void SHChangeNotify(uint e, uint flags, string path, IntPtr p);

    public static void DesktopRefresh(string path) =>
        SHChangeNotify(0x00002000, 0x0005, Path.GetDirectoryName(path)!, IntPtr.Zero);

    [StructLayout(LayoutKind.Sequential)]
    public struct Blend
    {
        public byte Op,
            Flags,
            Alpha,
            Format;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Sz
    {
        public int W,
            H;

        public Sz(int w, int h)
        {
            W = w;
            H = h;
        }
    }

    [DllImport("user32.dll")]
    public static extern IntPtr GetDC(IntPtr h);

    [DllImport("user32.dll")]
    public static extern int ReleaseDC(IntPtr h, IntPtr dc);

    [DllImport("gdi32.dll")]
    public static extern IntPtr CreateCompatibleDC(IntPtr h);

    [DllImport("gdi32.dll")]
    public static extern bool DeleteDC(IntPtr h);

    [DllImport("gdi32.dll")]
    public static extern IntPtr SelectObject(IntPtr dc, IntPtr h);

    [DllImport("gdi32.dll")]
    public static extern bool DeleteObject(IntPtr h);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UpdateLayeredWindow(
        IntPtr hwnd,
        IntPtr dc,
        IntPtr dest,
        ref Sz size,
        IntPtr src,
        ref Pt origin,
        uint key,
        ref Blend blend,
        uint flags
    );

    public static bool Present(IntPtr hwnd, Bitmap bitmap)
    {
        var dc = GetDC(IntPtr.Zero);
        var mem = CreateCompatibleDC(dc);
        var b = bitmap.GetHbitmap(Color.Black);
        var old = SelectObject(mem, b);
        try
        {
            var size = new Sz(bitmap.Width, bitmap.Height);
            var origin = new Pt(0, 0);
            var blend = new Blend { Alpha = 255 };
            return UpdateLayeredWindow(
                hwnd,
                dc,
                IntPtr.Zero,
                ref size,
                mem,
                ref origin,
                0,
                ref blend,
                2
            );
        }
        finally
        {
            SelectObject(mem, old);
            DeleteObject(b);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, dc);
        }
    }

    public static string Class(IntPtr h)
    {
        var b = new StringBuilder(256);
        GetClassName(h, b, b.Capacity);
        return b.ToString();
    }

    static IntPtr cachedList;

    public static IntPtr ListView()
    {
        if (cachedList != IntPtr.Zero && IsWindow(cachedList))
            return cachedList;
        IntPtr result = IntPtr.Zero;
        EnumWindows(
            (h, l) =>
            {
                EnumChildWindows(
                    h,
                    (c, p) =>
                    {
                        if (
                            Class(c) == "SysListView32"
                            && Class(GetParent(c)) == "SHELLDLL_DefView"
                        )
                        {
                            result = c;
                            return false;
                        }
                        return true;
                    },
                    IntPtr.Zero
                );
                return result == IntPtr.Zero;
            },
            IntPtr.Zero
        );
        cachedList = result;
        return result;
    }

    public static IntPtr WallpaperHost()
    {
        var list = ListView();
        if (list == IntPtr.Zero)
            return IntPtr.Zero;
        var def = GetParent(list);
        var owner = GetParent(def);
        var worker = FindWindowEx(owner, IntPtr.Zero, "WorkerW", null);
        while (worker != IntPtr.Zero)
        {
            if (
                FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero
                && IsWindowVisible(worker)
            )
                return worker;
            worker = FindWindowEx(owner, worker, "WorkerW", null);
        }
        worker = FindWindowEx(IntPtr.Zero, owner, "WorkerW", null);
        while (worker != IntPtr.Zero)
        {
            if (
                FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero
                && IsWindowVisible(worker)
            )
                return worker;
            worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null);
        }
        return IntPtr.Zero;
    }

    public static bool IsDesktopHitWindow(IntPtr list, IntPtr h)
    {
        if (list == IntPtr.Zero || h == IntPtr.Zero)
            return false;
        var view = GetParent(list);
        return h == list
            || h == view
            || IsChild(list, h)
            || (view != IntPtr.Zero && IsChild(view, h));
    }

    public static bool DesktopPoint(Point p)
    {
        var list = ListView();
        return IsDesktopHitWindow(list, WindowFromPoint(new Pt(p.X, p.Y)));
    }

    public static bool DesktopForeground()
    {
        var h = GetForegroundWindow();
        var list = ListView();
        if (list == IntPtr.Zero)
            return false;
        return h == list
            || h == GetParent(list)
            || h == GetParent(GetParent(list))
            || IsChild(h, list);
    }
}
