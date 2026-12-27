using System.Runtime.InteropServices;
using System.Text;

namespace SingularityDesktop;

internal static class Native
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

    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW")]
    static extern IntPtr SHGetFileInfoPidl(
        IntPtr pidl,
        uint attr,
        out FileInfoData info,
        uint size,
        uint flags
    );

    [DllImport("shell32.dll")]
    static extern uint ILGetSize(IntPtr pidl);

    static string? NameFor(IntPtr id, uint kind)
    {
        if (SHGetNameFromIDList(id, kind, out var p) != 0 || p == IntPtr.Zero)
            return null;
        try
        {
            return Marshal.PtrToStringUni(p);
        }
        finally
        {
            Marshal.FreeCoTaskMem(p);
        }
    }

    public static void Check(int hr)
    {
        if (hr < 0)
            Marshal.ThrowExceptionForHR(hr);
    }

    public static string? PathFor(IntPtr id) => NameFor(id, 0x80058000);

    public static string KeyFor(IntPtr id)
    {
        var path = PathFor(id);
        if (!string.IsNullOrWhiteSpace(path))
            return path;
        var name = NameFor(id, 0x80028000);
        if (!string.IsNullOrWhiteSpace(name))
            return "shell:" + name;
        var len = ILGetSize(id);
        if (len < 2 || len > 65536)
            throw new InvalidOperationException("Unknown desktop item identity.");
        var bytes = new byte[len];
        Marshal.Copy(id, bytes, 0, (int)len);
        return "pidl:" + Convert.ToHexString(bytes);
    }

    public static string DisplayFor(IntPtr id) => NameFor(id, 0) ?? KeyFor(id);

    public static string DisplayName(string key)
    {
        if (!key.StartsWith("shell:") && !key.StartsWith("pidl:"))
            return System.IO.Path.GetFileName(key);
        var found = Items()
            .FirstOrDefault(i => string.Equals(i.Path, key, StringComparison.OrdinalIgnoreCase));
        return found?.Name ?? "Desktop system icon";
    }

    static Bitmap IconBitmap(FileInfoData info)
    {
        try
        {
            using var clone = (Icon)Icon.FromHandle(info.icon).Clone();
            return clone.ToBitmap();
        }
        finally
        {
            DestroyIcon(info.icon);
        }
    }

    public static Bitmap GetIcon(string key)
    {
        var view = OpenDesktop();
        var iid = typeof(IEnumIDList).GUID;
        try
        {
            Check(view.Items(2, ref iid, out var obj));
            var e = (IEnumIDList)obj;
            try
            {
                while (e.Next(1, out var id, out var n) == 0 && n == 1)
                {
                    try
                    {
                        if (!string.Equals(KeyFor(id), key, StringComparison.OrdinalIgnoreCase))
                            continue;
                        var res = SHGetFileInfoPidl(
                            id,
                            0,
                            out var info,
                            (uint)Marshal.SizeOf<FileInfoData>(),
                            0x100 | 0x8
                        );
                        if (res != IntPtr.Zero && info.icon != IntPtr.Zero)
                            return IconBitmap(info);
                        break;
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(id);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(e);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(view);
        }
        if (!key.StartsWith("shell:") && !key.StartsWith("pidl:"))
        {
            var res = SHGetFileInfo(
                key,
                0,
                out var info,
                (uint)Marshal.SizeOf<FileInfoData>(),
                0x100
            );
            if (res != IntPtr.Zero && info.icon != IntPtr.Zero)
                return IconBitmap(info);
        }
        return SystemIcons.Application.ToBitmap();
    }

    [
        ComImport,
        Guid("6d5140c1-7436-11ce-8034-00aa006009fa"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IServiceProvider
    {
        [PreserveSig]
        int QueryService(ref Guid service, ref Guid iid, out IntPtr ptr);
    }

    [
        ComImport,
        Guid("000214E2-0000-0000-C000-000000000046"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IShellBrowser
    {
        [PreserveSig]
        int GetWindow(out IntPtr hwnd);
        void ContextSensitiveHelp();
        void InsertMenusSB();
        void SetMenuSB();
        void RemoveMenusSB();
        void SetStatusTextSB();
        void EnableModelessSB();
        void TranslateAcceleratorSB();
        void BrowseObject();
        void GetViewStateStream();
        void GetControlWindow();
        void SendControlMsg();

        [PreserveSig]
        int QueryActiveShellView([MarshalAs(UnmanagedType.Interface)] out object view);
    }

    [
        ComImport,
        Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    public interface IFolderView
    {
        void GetCurrentViewMode();
        void SetCurrentViewMode();
        void GetFolder();

        [PreserveSig]
        int Item(int index, out IntPtr pidl);

        [PreserveSig]
        int ItemCount(uint flags, out int count);

        [PreserveSig]
        int Items(uint flags, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object items);

        [PreserveSig]
        int GetSelectionMarkedItem(out int index);

        [PreserveSig]
        int GetFocusedItem(out int index);

        [PreserveSig]
        int GetItemPosition(IntPtr pidl, out Pt pos);

        [PreserveSig]
        int GetSpacing(out Pt pt);

        [PreserveSig]
        int GetDefaultSpacing(out Pt pt);

        [PreserveSig]
        int GetAutoArrange();

        [PreserveSig]
        int SelectItem(int index, uint flags);

        [PreserveSig]
        int SelectAndPositionItems(
            uint count,
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] pidls,
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] Pt[] pts,
            uint flags
        );
    }

    [
        ComImport,
        Guid("000214F2-0000-0000-C000-000000000046"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IEnumIDList
    {
        [PreserveSig]
        int Next(uint count, out IntPtr id, out uint fetched);
    }

    public static IFolderView OpenDesktop()
    {
        dynamic windows = Activator.CreateInstance(
            Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"))!
        )!;
        object loc = 0,
            root = Type.Missing;
        int hwnd;
        object dispatch = windows.FindWindowSW(ref loc, ref root, 8, out hwnd, 1);
        if (dispatch == null)
            throw new InvalidOperationException("Desktop shell view unavailable");
        var provider = (IServiceProvider)dispatch;
        var service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
        var iid = typeof(IShellBrowser).GUID;
        Check(provider.QueryService(ref service, ref iid, out var ptr));
        try
        {
            var browser = (IShellBrowser)Marshal.GetObjectForIUnknown(ptr);
            Check(browser.QueryActiveShellView(out var view));
            return (IFolderView)view;
        }
        finally
        {
            Marshal.Release(ptr);
        }
    }

    public record DesktopItem(
        string Path,
        Point Position,
        string Name = "",
        Rectangle Bounds = default,
        Rectangle IconBounds = default,
        Rectangle LabelBounds = default
    )
    {
        public Point Center =>
            IconBounds.IsEmpty
                ? new(Position.X + 16, Position.Y + 16)
                : new(
                    IconBounds.Left + IconBounds.Width / 2,
                    IconBounds.Top + IconBounds.Height / 2
                );
        public int IconSize =>
            IconBounds.IsEmpty
                ? 40
                : Math.Clamp(Math.Max(IconBounds.Width, IconBounds.Height), 16, 256);
    }

    public static List<DesktopItem> Items(bool selected = false, bool includeBounds = false)
    {
        var view = OpenDesktop();
        var iid = typeof(IEnumIDList).GUID;
        var list = ListView();
        var result = new List<DesktopItem>();
        var rects = includeBounds
            ? IconRects(list)
            : new Dictionary<Point, (Rectangle Bounds, Rectangle Icon, Rectangle Label)>();
        try
        {
            if (selected)
            {
                Check(view.ItemCount(1, out var count));
                if (count == 0)
                    return result;
            }
            Check(view.Items(selected ? 1u : 2u, ref iid, out var o));
            var e = (IEnumIDList)o;
            while (e.Next(1, out var id, out var fetched) == 0 && fetched == 1)
            {
                try
                {
                    var path = KeyFor(id);
                    if (view.GetItemPosition(id, out var pos) == 0)
                    {
                        ClientToScreen(list, ref pos);
                        result.Add(
                            new(
                                path,
                                pos.Point,
                                DisplayFor(id),
                                rects.GetValueOrDefault(pos.Point).Bounds,
                                rects.GetValueOrDefault(pos.Point).Icon,
                                rects.GetValueOrDefault(pos.Point).Label
                            )
                        );
                    }
                }
                finally
                {
                    Marshal.FreeCoTaskMem(id);
                }
            }
            Marshal.ReleaseComObject(e);
            return result;
        }
        finally
        {
            Marshal.ReleaseComObject(view);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput
    {
        public int X,
            Y;
        public uint Data,
            Flags,
            Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyboardInput
    {
        public ushort VK,
            Scan;
        public uint Flags,
            Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion
    {
        [FieldOffset(0)]
        public MouseInput Mouse;

        [FieldOffset(0)]
        public KeyboardInput Key;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Input
    {
        public uint Type;
        public InputUnion Union;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint count, Input[] input, int size);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    [StructLayout(LayoutKind.Sequential)]
    struct GuiInfo
    {
        public uint Size,
            Flags;
        public IntPtr Active,
            Focus,
            Capture,
            MenuOwner,
            MoveSize,
            Caret;
        public Rect CaretRect;
    }

    [DllImport("user32.dll")]
    static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);

    public static bool DesktopDragStillCaptured()
    {
        var list = ListView();
        if (list == IntPtr.Zero)
            return false;
        uint tid = GetWindowThreadProcessId(list, out _);
        var info = new GuiInfo { Size = (uint)Marshal.SizeOf<GuiInfo>() };
        return GetGUIThreadInfo(tid, ref info) && info.Capture != IntPtr.Zero;
    }

    public static bool CancelDesktopDrag()
    {
        if (!DesktopForeground() || (GetAsyncKeyState(1) & 0x8000) == 0)
            return false;
        var events = new[]
        {
            new Input
            {
                Type = 1,
                Union = new InputUnion { Key = new KeyboardInput { VK = 0x1B } },
            },
            new Input
            {
                Type = 1,
                Union = new InputUnion
                {
                    Key = new KeyboardInput { VK = 0x1B, Flags = 2 },
                },
            },
        };
        return SendInput(2, events, Marshal.SizeOf<Input>()) == 2;
    }

    // Query Explorer's actual item/icon/label hit flags in its own address space.
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr VirtualAllocEx(
        IntPtr process,
        IntPtr address,
        UIntPtr size,
        uint type,
        uint protect
    );

    [DllImport("kernel32.dll")]
    static extern bool VirtualFreeEx(IntPtr process, IntPtr address, UIntPtr size, uint type);

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr h);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WriteProcessMemory(
        IntPtr p,
        IntPtr address,
        byte[] data,
        UIntPtr size,
        out UIntPtr written
    );

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ReadProcessMemory(
        IntPtr p,
        IntPtr address,
        byte[] data,
        UIntPtr size,
        out UIntPtr read
    );

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SendMessageTimeout(
        IntPtr h,
        uint msg,
        IntPtr w,
        IntPtr l,
        uint flags,
        uint timeout,
        out IntPtr result
    );

    internal const string RecycleBinId = "{645FF040-5081-101B-9F08-00AA002F954E}";

    internal static bool IsRecycleBinKey(string key) =>
        string.Equals(key, "shell:::" + RecycleBinId, StringComparison.OrdinalIgnoreCase);

    [
        ComImport,
        Guid("000214E3-0000-0000-C000-000000000046"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IShellViewRefresh
    {
        void GetWindow();
        void ContextSensitiveHelp();
        void TranslateAccelerator();
        void EnableModeless();
        void UIActivate();

        [PreserveSig]
        int Refresh();
    }

    internal static void RefreshDesktop()
    {
        var v = OpenDesktop();
        try
        {
            Check(((IShellViewRefresh)v).Refresh());
        }
        finally
        {
            Marshal.ReleaseComObject(v);
        }
    }

    public static Dictionary<Point, (Rectangle Bounds, Rectangle Icon, Rectangle Label)> IconRects(
        IntPtr list
    )
    {
        var result = new Dictionary<Point, (Rectangle Bounds, Rectangle Icon, Rectangle Label)>();
        if (list == IntPtr.Zero)
            return result;
        GetWindowThreadProcessId(list, out uint pid);
        var process = OpenProcess(0x38, false, pid);
        if (process == IntPtr.Zero)
            return result;
        IntPtr remote = IntPtr.Zero;
        try
        {
            remote = VirtualAllocEx(process, IntPtr.Zero, (UIntPtr)16, 0x3000, 4);
            if (remote == IntPtr.Zero)
                return result;
            if (
                SendMessageTimeout(list, 0x1004, IntPtr.Zero, IntPtr.Zero, 2, 80, out var count)
                == IntPtr.Zero
            )
                return result;
            var data = new byte[16];
            for (int i = 0; i < Math.Min(count.ToInt64(), 4096); i++)
            {
                if (
                    SendMessageTimeout(list, 0x1010, (IntPtr)i, remote, 2, 80, out var ok)
                        == IntPtr.Zero
                    || ok == IntPtr.Zero
                    || !ReadProcessMemory(process, remote, data, (UIntPtr)8, out _)
                )
                    continue;
                var anchor = new Pt(BitConverter.ToInt32(data, 0), BitConverter.ToInt32(data, 4));
                ClientToScreen(list, ref anchor);
                Array.Clear(data);
                BitConverter.GetBytes(2).CopyTo(data, 0); // LVIR_LABEL
                if (!WriteProcessMemory(process, remote, data, (UIntPtr)16, out _))
                    continue;
                if (
                    SendMessageTimeout(list, 0x100e, (IntPtr)i, remote, 2, 80, out ok)
                        == IntPtr.Zero
                    || ok == IntPtr.Zero
                    || !ReadProcessMemory(process, remote, data, (UIntPtr)16, out _)
                )
                    continue;
                var a = new Pt(BitConverter.ToInt32(data, 0), BitConverter.ToInt32(data, 4));
                var b = new Pt(BitConverter.ToInt32(data, 8), BitConverter.ToInt32(data, 12));
                ClientToScreen(list, ref a);
                ClientToScreen(list, ref b);
                var label = Rectangle.FromLTRB(a.X, a.Y, b.X, b.Y);
                Array.Clear(data);
                BitConverter.GetBytes(1).CopyTo(data, 0); // LVIR_ICON
                if (!WriteProcessMemory(process, remote, data, (UIntPtr)16, out _))
                    continue;
                if (
                    SendMessageTimeout(list, 0x100e, (IntPtr)i, remote, 2, 80, out ok)
                        == IntPtr.Zero
                    || ok == IntPtr.Zero
                    || !ReadProcessMemory(process, remote, data, (UIntPtr)16, out _)
                )
                    continue;
                a = new Pt(BitConverter.ToInt32(data, 0), BitConverter.ToInt32(data, 4));
                b = new Pt(BitConverter.ToInt32(data, 8), BitConverter.ToInt32(data, 12));
                ClientToScreen(list, ref a);
                ClientToScreen(list, ref b);
                var art = Rectangle.FromLTRB(a.X, a.Y, b.X, b.Y);
                var rect = Rectangle.Union(label, art);
                if (rect.Width > 0 && rect.Height > 0)
                    result[anchor.Point] = (rect, art, label);
            }
        }
        finally
        {
            if (remote != IntPtr.Zero)
                VirtualFreeEx(process, remote, UIntPtr.Zero, 0x8000);
            CloseHandle(process);
        }
        return result;
    }

    public static bool? DesktopIconHit(Point screenPoint) => DesktopIconHit(screenPoint, out _);

    public static bool? DesktopIconHit(Point screenPoint, out string? key)
    {
        key = null;
        var list = ListView();
        if (list == IntPtr.Zero)
            return null;
        var pt = new Pt(screenPoint.X, screenPoint.Y);
        if (!ScreenToClient(list, ref pt))
            return null;
        GetWindowThreadProcessId(list, out uint pid);
        var process = OpenProcess(0x38, false, pid);
        if (process == IntPtr.Zero)
            return null;
        IntPtr remote = IntPtr.Zero;
        try
        {
            var data = new byte[24];
            BitConverter.GetBytes(pt.X).CopyTo(data, 0);
            BitConverter.GetBytes(pt.Y).CopyTo(data, 4);
            remote = VirtualAllocEx(process, IntPtr.Zero, (UIntPtr)data.Length, 0x3000, 4);
            if (remote == IntPtr.Zero)
                return null;
            if (!WriteProcessMemory(process, remote, data, (UIntPtr)data.Length, out _))
                return null;
            if (
                SendMessageTimeout(list, 0x1012, IntPtr.Zero, remote, 2, 80, out var result)
                    == IntPtr.Zero
                || !ReadProcessMemory(process, remote, data, (UIntPtr)data.Length, out _)
            )
                return null;
            uint flags = BitConverter.ToUInt32(data, 8);
            if (result.ToInt64() < 0 || (flags & 0x0e) == 0)
                return false;
            var view = OpenDesktop();
            try
            {
                if (view.Item((int)result.ToInt64(), out var id) == 0 && id != IntPtr.Zero)
                {
                    try
                    {
                        key = KeyFor(id);
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(id);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(view);
            }
            return true;
        }
        finally
        {
            if (remote != IntPtr.Zero)
                VirtualFreeEx(process, remote, UIntPtr.Zero, 0x8000);
            CloseHandle(process);
        }
    }

    public static Point Spacing()
    {
        var v = OpenDesktop();
        try
        {
            Check(v.GetSpacing(out var p));
            return new Point(Math.Max(48, p.X), Math.Max(48, p.Y));
        }
        finally
        {
            Marshal.ReleaseComObject(v);
        }
    }

    public static bool ManualIcons()
    {
        var v = OpenDesktop();
        try
        {
            return v.GetAutoArrange() != 0;
        }
        finally
        {
            Marshal.ReleaseComObject(v);
        }
    }

    public static bool Position(string path, Point destination)
    {
        var view = OpenDesktop();
        var iid = typeof(IEnumIDList).GUID;
        try
        {
            if (view.GetAutoArrange() == 0)
                throw new InvalidOperationException(
                    "Disable Auto arrange icons to use eject mode."
                );
            Check(view.Items(2, ref iid, out var obj));
            var e = (IEnumIDList)obj;
            try
            {
                while (e.Next(1, out var id, out var n) == 0 && n == 1)
                {
                    try
                    {
                        if (!string.Equals(KeyFor(id), path, StringComparison.OrdinalIgnoreCase))
                            continue;
                        var p = new Pt(destination.X, destination.Y);
                        ScreenToClient(ListView(), ref p);
                        Check(view.SelectAndPositionItems(1, [id], [p], 0x80));
                        return true;
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(id);
                    }
                }
                return false;
            }
            finally
            {
                Marshal.ReleaseComObject(e);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(view);
        }
    }

    [
        ComImport,
        Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IShellItem { }

    [
        ComImport,
        Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IFileOperation
    {
        void Advise();
        void Unadvise();

        [PreserveSig]
        int SetOperationFlags(uint flags);
        void SetProgressMessage();
        void SetProgressDialog();
        void SetProperties();

        [PreserveSig]
        int SetOwnerWindow(IntPtr owner);
        void ApplyPropertiesToItem();
        void ApplyPropertiesToItems();
        void RenameItem();
        void RenameItems();
        void MoveItem();
        void MoveItems();
        void CopyItem();
        void CopyItems();

        [PreserveSig]
        int DeleteItem([MarshalAs(UnmanagedType.Interface)] IShellItem item, IntPtr sink);
        void DeleteItems();
        void NewItem();

        [PreserveSig]
        int PerformOperations();

        [PreserveSig]
        int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    public static bool Eligible(string path)
    {
        if (path.StartsWith("shell:") || path.StartsWith("pidl:"))
            return false;
        try
        {
            var full = System.IO.Path.GetFullPath(path);
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (
                !string.Equals(
                    System.IO.Path.GetDirectoryName(full),
                    desktop,
                    StringComparison.OrdinalIgnoreCase
                )
            )
                return false;
            var attr = File.GetAttributes(full);
            if (
                (
                    attr
                    & (FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden)
                ) != 0
            )
                return false;
            var drive = new DriveInfo(System.IO.Path.GetPathRoot(full)!);
            return drive.DriveType == DriveType.Fixed && drive.DriveFormat == "NTFS";
        }
        catch
        {
            return false;
        }
    }

    public static bool Recycle(string path, IntPtr owner)
    {
        if (!Eligible(path))
            throw new InvalidOperationException(
                "Only normal items directly on your local desktop are eligible."
            );
        var op = (IFileOperation)
            Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09"))!
            )!;
        IShellItem? item = null;
        try
        {
            var iid = new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
            Check(SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item));
            Check(op.SetOperationFlags(0x00080000 | 0x20000000 | 0x40 | 0x4000 | 0x10 | 0x4));
            Check(op.SetOwnerWindow(owner));
            Check(op.DeleteItem(item, IntPtr.Zero));
            Check(op.PerformOperations());
            Check(op.GetAnyOperationsAborted(out var aborted));
            return !aborted && !File.Exists(path) && !Directory.Exists(path);
        }
        finally
        {
            if (item != null)
                Marshal.ReleaseComObject(item);
            Marshal.ReleaseComObject(op);
        }
    }
}
