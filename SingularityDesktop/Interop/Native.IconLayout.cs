using System.Runtime.InteropServices;
using System.Text;

namespace SingularityDesktop;

internal static partial class Native
{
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
}
