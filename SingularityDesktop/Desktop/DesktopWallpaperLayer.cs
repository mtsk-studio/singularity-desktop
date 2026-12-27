using System.Runtime.InteropServices;

namespace SingularityDesktop;

internal static class DesktopWallpaperLayer
{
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

    static void RequestWallpaperWorker(IntPtr prog) =>
        SendMessageTimeout(prog, 0x052c, (IntPtr)0xD, (IntPtr)1, 2, 1000, out _);

    // Recheck ownership even if the HWND and parent are unchanged: another wallpaper
    // can insert its own window above ours after login. Never raise above shell icons.
    internal static bool Owns(IntPtr handle, IntPtr desktopParent, Rectangle targetBounds)
    {
        var prog = Native.FindWindow("Progman", null);
        var list = Native.ListView();
        if (prog == IntPtr.Zero || list == IntPtr.Zero)
            return false;
        var def = Native.GetParent(list);
        bool raised =
            Native.GetParent(def) == prog && (Native.GetWindowLong(prog, -20) & 0x00200000) != 0;
        var expected = raised ? prog : Native.WallpaperHost();
        if (
            expected == IntPtr.Zero
            || desktopParent != expected
            || Native.GetParent(handle) != expected
            || !Native.IsWindowVisible(handle)
        )
            return false;
        // GW_HWNDPREV: walk higher siblings, stopping at the icon host (raised desktop).
        // Ignore nonoverlapping surfaces, so multiple displays cannot fight for ordering.
        for (var w = Native.GetWindow(handle, 3); w != IntPtr.Zero; w = Native.GetWindow(w, 3))
        {
            if (raised && w == def)
                return true;
            if (!Native.IsWindowVisible(w) || !Native.GetWindowRect(w, out var r))
                continue;
            if (Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom).IntersectsWith(targetBounds))
                return false;
        }
        return !raised;
    }

    internal static (IntPtr Parent, bool Raised) Attach(IntPtr h, Rectangle screen)
    {
        var prog = Native.FindWindow("Progman", null);
        if (prog == IntPtr.Zero)
            throw new InvalidOperationException("Windows desktop unavailable.");
        var list = Native.ListView();
        if (list == IntPtr.Zero)
            throw new InvalidOperationException("Explorer icon view unavailable.");
        var def = Native.GetParent(list);
        var owner = Native.GetParent(def);
        // Raised desktop: place our own layered child immediately behind the icon view, independently of other wallpaper apps.
        bool raised = owner == prog && (Native.GetWindowLong(prog, -20) & 0x00200000) != 0;
        IntPtr parent,
            after;
        if (raised)
        {
            // On a fresh raised desktop, the icon view can still paint the
            // static background over live frames until Explorer separates it
            // into a WorkerW. Keep our window directly behind the icon view.
            if (Native.FindWindowEx(prog, IntPtr.Zero, "WorkerW", null) == IntPtr.Zero)
            {
                RequestWallpaperWorker(prog);
                if (Native.GetParent(def) != prog || Native.GetParent(list) != def)
                    throw new InvalidOperationException("Explorer changed during wallpaper setup.");
            }
            parent = prog;
            after = def;
        }
        else
        {
            parent = Native.WallpaperHost();
            if (parent == IntPtr.Zero)
            {
                RequestWallpaperWorker(prog);
                parent = Native.WallpaperHost();
            }
            if (parent == IntPtr.Zero)
                throw new InvalidOperationException("No safe wallpaper layer found.");
            after = IntPtr.Zero;
        }
        var style = Native.GetWindowLong(h, -16);
        Native.SetWindowLong(h, -16, (style | 0x40000000) & unchecked((int)~0x80000000));
        Native.SetParent(h, parent);
        if (Native.GetParent(h) != parent)
            throw new InvalidOperationException("Desktop parenting failed.");
        int ex = Native.GetWindowLong(h, -20) | 0x08000000 | 0x80 | 0x20;
        if (raised)
            ex |= 0x80000;
        else
            ex &= ~0x80000;
        Native.SetWindowLong(h, -20, ex);
        if (raised)
            Native.SetLayeredWindowAttributes(h, 0, 255, 2);
        var pt = new Native.Pt(screen.X, screen.Y);
        Native.ScreenToClient(parent, ref pt);
        if (
            !Native.SetWindowPos(
                h,
                after,
                pt.X,
                pt.Y,
                screen.Width,
                screen.Height,
                0x0010 | 0x0020 | 0x0040
            )
        )
            throw new InvalidOperationException("Desktop window positioning failed.");
        return (parent, raised);
    }
}
