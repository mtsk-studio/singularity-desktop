using System.Runtime.InteropServices;
using System.Text;

namespace SingularityDesktop;

internal static partial class Native
{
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
