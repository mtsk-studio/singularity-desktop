using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

internal static class RecycleShell
{
    [
        ComImport,
        Guid("000214E6-0000-0000-C000-000000000046"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IShellFolder
    {
        void ParseDisplayName();
        void EnumObjects();
        void BindToObject();
        void BindToStorage();
        void CompareIDs();
        void CreateViewObject();
        void GetAttributesOf();

        [PreserveSig]
        int GetUIObjectOf(
            IntPtr hwnd,
            uint count,
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] pidls,
            ref Guid iid,
            IntPtr reserved,
            out IntPtr result
        );
    }

    [
        ComImport,
        Guid("000214E4-0000-0000-C000-000000000046"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IContextMenu
    {
        [PreserveSig]
        int QueryContextMenu(IntPtr menu, uint index, uint first, uint last, uint flags);

        [PreserveSig]
        int InvokeCommand(ref CommandInfo command);
        void GetCommandString();
    }

    [
        ComImport,
        Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IContextMenu3
    {
        void QueryContextMenu();
        void InvokeCommand();
        void GetCommandString();
        void HandleMenuMsg();

        [PreserveSig]
        int HandleMenuMsg2(uint msg, IntPtr w, IntPtr l, out IntPtr result);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CommandInfo
    {
        public int Size;
        public uint Mask;
        public IntPtr Hwnd,
            Verb,
            Parameters,
            Directory;
        public int Show;
        public uint HotKey;
        public IntPtr Icon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHParseDisplayName(
        string name,
        IntPtr bc,
        out IntPtr pidl,
        uint flags,
        out uint attrs
    );

    [DllImport("shell32.dll")]
    static extern int SHBindToParent(
        IntPtr pidl,
        ref Guid iid,
        out IShellFolder parent,
        out IntPtr child
    );

    [DllImport("ole32.dll")]
    static extern int RegisterDragDrop(IntPtr hwnd, IntPtr dropTarget);

    [DllImport("ole32.dll")]
    static extern int RevokeDragDrop(IntPtr hwnd);

    [DllImport("user32.dll")]
    static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll")]
    static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll")]
    static extern uint TrackPopupMenuEx(
        IntPtr menu,
        uint flags,
        int x,
        int y,
        IntPtr hwnd,
        IntPtr reserved
    );

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hwnd);

    static IntPtr GetObject(IntPtr hwnd, Guid iid)
    {
        var hr = SHParseDisplayName("shell:RecycleBinFolder", IntPtr.Zero, out var pidl, 0, out _);
        if (hr < 0)
            throw new System.Runtime.InteropServices.COMException(
                "Recycle Bin shell parsing failed",
                hr
            );
        try
        {
            var folderIid = typeof(IShellFolder).GUID;
            hr = SHBindToParent(pidl, ref folderIid, out var folder, out var child);
            if (hr < 0)
                throw new System.Runtime.InteropServices.COMException(
                    "Recycle Bin parent binding failed",
                    hr
                );
            try
            {
                hr = folder.GetUIObjectOf(hwnd, 1, [child], ref iid, IntPtr.Zero, out var result);
                if (hr < 0)
                    throw new System.Runtime.InteropServices.COMException(
                        "Recycle Bin shell UI object failed: " + iid,
                        hr
                    );
                return result;
            }
            finally
            {
                Marshal.ReleaseComObject(folder);
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(pidl);
        }
    }

    internal static void Open() =>
        Process.Start(
            new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder")
            {
                UseShellExecute = true,
            }
        );

    internal static void RegisterDrop(IntPtr hwnd)
    {
        Application.OleRequired();
        var p = GetObject(hwnd, new Guid("00000122-0000-0000-C000-000000000046"));
        try
        {
            var hr = RegisterDragDrop(hwnd, p);
            if (hr < 0)
                throw new System.Runtime.InteropServices.COMException(
                    "Recycle Bin drop registration failed",
                    hr
                );
        }
        finally
        {
            Marshal.Release(p);
        }
    }

    internal static void UnregisterDrop(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero)
            RevokeDragDrop(hwnd);
    }

    internal sealed class MenuSession : IDisposable
    {
        readonly IContextMenu menu;
        readonly IContextMenu3? menu3;
        readonly IntPtr popup;
        readonly IntPtr owner;

        public MenuSession(IntPtr hwnd)
        {
            owner = hwnd;
            var p = GetObject(hwnd, typeof(IContextMenu).GUID);
            try
            {
                menu = (IContextMenu)Marshal.GetObjectForIUnknown(p);
                menu3 = menu as IContextMenu3;
            }
            finally
            {
                Marshal.Release(p);
            }
            popup = CreatePopupMenu();
            if (popup == IntPtr.Zero)
                throw new IOException("Could not create Recycle Bin menu");
        }

        public bool Forward(ref Message m)
        {
            if (menu3 == null || m.Msg is not (0x117 or 0x2b or 0x2c or 0x120))
                return false;
            var hr = menu3.HandleMenuMsg2((uint)m.Msg, m.WParam, m.LParam, out var result);
            if (hr != 0)
                return false;
            m.Result = result;
            return true;
        }

        public void Show(Point point)
        {
            Native.Check(menu.QueryContextMenu(popup, 0, 1, 0x7fff, 0));
            SetForegroundWindow(Native.GetParent(owner));
            uint command = TrackPopupMenuEx(
                popup,
                0x100 | 0x2,
                point.X,
                point.Y,
                owner,
                IntPtr.Zero
            );
            if (command == 0)
                return;
            var ci = new CommandInfo
            {
                Size = Marshal.SizeOf<CommandInfo>(),
                Hwnd = owner,
                Verb = (IntPtr)(command - 1),
                Show = 1,
            };
            Native.Check(menu.InvokeCommand(ref ci));
        }

        public void Dispose()
        {
            DestroyMenu(popup);
            Marshal.ReleaseComObject(menu);
        }
    }
}
