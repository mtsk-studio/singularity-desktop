using System.Runtime.InteropServices;

namespace SingularityDesktop;

internal static class CaptureLayout
{
    const uint AutoArrange = 1;
    const uint SnapToGrid = 4;

    // Explorer can report a successful move and snap the icon back a frame later.
    // Only read the flags. Changing either one can rearrange unrelated icons.
    internal static string? BlockReason(int autoArrangeResult, uint flags)
    {
        if (autoArrangeResult != 0 && autoArrangeResult != 1)
            return "Cannot verify the Explorer icon layout.";
        if (autoArrangeResult == 0 || (flags & AutoArrange) != 0)
            return "Capture paused. In desktop View, turn off Auto arrange icons.";
        if ((flags & SnapToGrid) != 0)
            return "Capture paused. In desktop View, turn off Align icons to grid.";
        return null;
    }

    internal static string? Check()
    {
        var view = Native.OpenDesktop();
        try
        {
            ((IFolderView2)view).GetCurrentFolderFlags(out uint flags);
            return BlockReason(view.GetAutoArrange(), flags);
        }
        finally
        {
            Marshal.ReleaseComObject(view);
        }
    }

    // Match the Windows SDK IFolderView and IFolderView2 vtable through
    // GetCurrentFolderFlags. The preceding slots are never invoked here.
    [ComImport, Guid("1af3a467-214f-4298-908e-06b03e0b39f9")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFolderView2
    {
        void GetCurrentViewMode();
        void SetCurrentViewMode();
        void GetFolder();
        void Item();
        void ItemCount();
        void Items();
        void GetSelectionMarkedItem();
        void GetFocusedItem();
        void GetItemPosition();
        void GetSpacing();
        void GetDefaultSpacing();
        void GetAutoArrange();
        void SelectItem();
        void SelectAndPositionItems();
        void SetGroupBy();
        void GetGroupBy();
        void SetViewProperty();
        void GetViewProperty();
        void SetTileViewProperties();
        void SetExtendedTileViewProperties();
        void SetText();
        void SetCurrentFolderFlags();
        void GetCurrentFolderFlags(out uint flags);
    }
}
