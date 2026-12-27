# Read the effective single-monitor wallpaper, including solid color mode.
# Capture layered windows as well as the static fallback behind the renderer.
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Runtime.InteropServices;

public static class DesktopProbe {
    [DllImport("winmm.dll")] public static extern uint waveOutGetNumDevs();
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Bounds bounds);
    [DllImport("user32.dll", SetLastError=true)]
    static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
    struct Bounds { public int left, top, right, bottom; }

    // Identify obstructions without logging window titles, contents or screenshots.
    public static string At(int x, int y) {
        var window = WindowFromPoint(new Point(x, y));
        var cls = new System.Text.StringBuilder(128);
        GetClassName(window, cls, cls.Capacity);
        var root = GetAncestor(window, 2);
        int pid;
        GetWindowThreadProcessId(root, out pid);
        Bounds b;
        GetWindowRect(root, out b);
        string owner = "unknown";
        try { using (var p = System.Diagnostics.Process.GetProcessById(pid)) owner = p.ProcessName; }
        catch (ArgumentException) { }
        return String.Format("{0} PID {1}, bounds {2},{3} to {4},{5} ({6})",
            cls, pid, b.left, b.top, b.right, b.bottom, owner);
    }

    // MinimizeAll leaves some runner dialogs centered. Move a pre-existing
    // movable dialog aside, without sending input, changing focus or dismissing it.
    public static void ArrangeRunnerDesktop(int width, int height) {
        if (Environment.GetEnvironmentVariable("ISOLATION") != "github-hosted" ||
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
            throw new InvalidOperationException("Hosted VM required");
        var center = new Point(width / 2, height / 2);
        var root = GetAncestor(WindowFromPoint(center), 2);
        int pid;
        GetWindowThreadProcessId(root, out pid);
        if (pid == 0) return;
        using (var process = System.Diagnostics.Process.GetProcessById(pid))
            if (!String.Equals(process.ProcessName, "SystemPropertiesPerformance",
                StringComparison.OrdinalIgnoreCase)) return;
        Bounds b;
        const int Caption = 0x00c00000;
        if (root == IntPtr.Zero || !GetWindowRect(root, out b) ||
            (GetWindowLong(root, -16) & Caption) != Caption ||
            b.right - b.left > width / 2 || b.bottom - b.top > height / 2) return;
        const uint NoSize = 1, NoZOrder = 4, NoActivate = 16, Async = 0x4000;
        if (!SetWindowPos(root, IntPtr.Zero, width - (b.right - b.left), 0, 0, 0,
            NoSize | NoZOrder | NoActivate | Async))
            throw new System.ComponentModel.Win32Exception();
    }
    [DllImport("user32.dll")] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint message,
        IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);

    public static string Layers(bool requestWorker) {
        var prog = FindWindow("Progman", null);
        if (prog == IntPtr.Zero) return "No Progman";
        bool raised = (GetWindowLong(prog, -20) & 0x00200000) != 0;
        if (requestWorker) {
            string baseline = Environment.GetEnvironmentVariable("BASELINE");
            if (!raised || (baseline != "1.2.0" && baseline != "1.2.1") ||
                Environment.GetEnvironmentVariable("ISOLATION") != "github-hosted" ||
                Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
                throw new InvalidOperationException("Only for hosted public baseline setup");
            IntPtr result;
            SendMessageTimeout(prog, 0x052c, (IntPtr)13, (IntPtr)1, 2, 1000, out result);
        }
        var layers = new System.Text.StringBuilder("Raised=" + raised);
        for (var w = GetWindow(prog, 5); w != IntPtr.Zero && layers.Length < 512; w = GetWindow(w, 2)) {
            var name = new System.Text.StringBuilder(128);
            GetClassName(w, name, name.Capacity);
            layers.AppendFormat(" {0} visible={1} ex={2:X}", name, IsWindowVisible(w), GetWindowLong(w,-20));
        }
        return layers.ToString();
    }
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern int GetClassName(IntPtr h, System.Text.StringBuilder name, int size);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extra);

    public static void DragFixture(int x, int y, int endX, int endY) {
        if (Environment.GetEnvironmentVariable("ISOLATION") != "github-hosted" || !SetCursorPos(x, y))
            throw new InvalidOperationException("No test desktop");
        System.Threading.Thread.Sleep(350);
        var list = WindowFromPoint(new Point(x, y));
        var cls = new System.Text.StringBuilder(128);
        GetClassName(list, cls, cls.Capacity);
        if (cls.ToString() != "SysListView32")
            throw new InvalidOperationException("Desktop item is covered by " + cls);
        if ((GetWindowLong(list, -16) & 0x100) != 0)
            throw new InvalidOperationException("Explorer has Auto arrange icons enabled.");
        // Give Explorer foreground focus and select only the test fixture.
        mouse_event(2, 0, 0, 0, UIntPtr.Zero);
        System.Threading.Thread.Sleep(110);
        mouse_event(4, 0, 0, 0, UIntPtr.Zero);
        System.Threading.Thread.Sleep(1100);
        mouse_event(2, 0, 0, 0, UIntPtr.Zero);
        try {
            System.Threading.Thread.Sleep(160);
            for (int i = 1; i <= 32; ++i) {
                if (!SetCursorPos(x + (endX - x) * i / 32, y + (endY - y) * i / 32))
                    throw new InvalidOperationException("Drag interrupted");
                System.Threading.Thread.Sleep(32);
            }
            System.Threading.Thread.Sleep(750);
        } finally { mouse_event(4, 0, 0, 0, UIntPtr.Zero); }
    }

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string path);
        void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] out string path);
        void GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetMonitorDevicePathCount(out uint n);
        void GetMonitorRECT();
        void SetBackgroundColor(uint color);
        void GetBackgroundColor(out uint color);
        void SetPosition();
        void GetPosition();
        void SetSlideshow();
        void GetSlideshow();
        void SetSlideshowOptions();
        void GetSlideshowOptions();
        void AdvanceSlideshow();
        void GetStatus(out uint status);
        void Enable([MarshalAs(UnmanagedType.Bool)] bool enabled);
    }

    public static string Background(string fixture) {
        var type = Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"));
        var api = (IDesktopWallpaper)Activator.CreateInstance(type);
        try {
            string monitor, path;
            uint color, status;
            api.GetMonitorDevicePathAt(0, out monitor);
            if (!String.IsNullOrEmpty(fixture)) {
                api.SetWallpaper(monitor, fixture);
                api.Enable(true);
            }
            api.GetWallpaper(monitor, out path);
            api.GetBackgroundColor(out color);
            api.GetStatus(out status);
            return (status & 1) == 0 || String.IsNullOrEmpty(path) ? "solid " + color : "image " + path;
        } finally { Marshal.ReleaseComObject(api); }
    }

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h,
        IntPtr src, int left, int top, int operation);

    public static int[] Sample(int left, int top, int width, int height) {
        using (var b = new Bitmap(width, height)) {
            using (var g = Graphics.FromImage(b)) {
                var screen = GetDC(IntPtr.Zero);
                var dest = g.GetHdc();
                try {
                    // SRCCOPY | CAPTUREBLT
                    if (!BitBlt(dest, 0, 0, width, height, screen, left, top, 0x40CC0020))
                        throw new InvalidOperationException("Unable to sample the runner desktop.");
                } finally {
                    g.ReleaseHdc(dest);
                    ReleaseDC(IntPtr.Zero, screen);
                }
            }
            var result = new int[((width + 7) / 8) * ((height + 7) / 8)];
            int i = 0;
            for (int y = 0; y < height; y += 8)
                for (int x = 0; x < width; x += 8) result[i++] = b.GetPixel(x, y).ToArgb();
            return result;
        }
    }
}
'@

function Initialize-TestBackground {
    if ($env:BASELINE -eq 'clean') {
        $path = "$env:RUNNER_TEMP\original-wallpaper.bmp"
        $bitmap = New-Object Drawing.Bitmap(1024, 768)
        $graphics = [Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.Clear([Drawing.Color]::DarkSlateBlue)
            $graphics.FillEllipse([Drawing.Brushes]::Gold, 100, 100, 300, 300)
            $bitmap.Save($path, [Drawing.Imaging.ImageFormat]::Bmp)
        } finally {
            $graphics.Dispose()
            $bitmap.Dispose()
        }
        if ([DesktopProbe]::Background($path) -ne "image $path") { throw 'Cannot set test wallpaper' }
    }
    $initial = [DesktopProbe]::Background('')
    Write-Host "Initial desktop $initial"
    return $initial
}
