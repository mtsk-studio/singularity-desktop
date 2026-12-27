using System.Runtime.InteropServices;
using System.Text;

namespace SingularityDesktop;

internal static partial class Native
{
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
}
