using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace SingularityDesktop;

internal static partial class DesktopIntegration
{
    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public int Left,
            Top,
            Right,
            Bottom;
    }

    [
        ComImport,
        Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IDesktopWallpaper
    {
        void SetWallpaper(
            [MarshalAs(UnmanagedType.LPWStr)] string monitor,
            [MarshalAs(UnmanagedType.LPWStr)] string wallpaper
        );
        void GetWallpaper(
            [MarshalAs(UnmanagedType.LPWStr)] string monitor,
            [MarshalAs(UnmanagedType.LPWStr)] out string wallpaper
        );
        void GetMonitorDevicePathAt(
            uint index,
            [MarshalAs(UnmanagedType.LPWStr)] out string monitor
        );
        void GetMonitorDevicePathCount(out uint count);
        void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out Rect rect);
        void SetBackgroundColor(uint color);
        void GetBackgroundColor(out uint color);
        void SetPosition(int position);
        void GetPosition(out int position);
        void SetSlideshow(IntPtr items);
        void GetSlideshow(out IntPtr items);
        void SetSlideshowOptions(uint options, uint tick);
        void GetSlideshowOptions(out uint options, out uint tick);
        void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string monitor, int direction);
        void GetStatus(out uint state);
        void Enable([MarshalAs(UnmanagedType.Bool)] bool enabled);
    }

    static IDesktopWallpaper OpenWallpaper() =>
        (IDesktopWallpaper)
            Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"))!
            )!;

    static Dictionary<string, Rectangle> Monitors(IDesktopWallpaper api)
    {
        var result = new Dictionary<string, Rectangle>(StringComparer.OrdinalIgnoreCase);
        api.GetMonitorDevicePathCount(out uint n);
        for (uint i = 0; i < n; i++)
        {
            try
            {
                api.GetMonitorDevicePathAt(i, out var path);
                if (string.IsNullOrWhiteSpace(path))
                    continue;
                api.GetMonitorRECT(path, out var r);
                if (r.Right <= r.Left || r.Bottom <= r.Top)
                    continue;
                result[path] = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            }
            catch (COMException)
            { /* Windows can retain unavailable monitor entries; the requested active display is still validated by MonitorAt. */
            }
        }
        return result;
    }

    static string MonitorAt(IDesktopWallpaper api, Rectangle bounds) =>
        Monitors(api).FirstOrDefault(x => x.Value == bounds).Key
        ?? throw new InvalidOperationException("Requested monitor unavailable.");

    static string Primary(IDesktopWallpaper api) => MonitorAt(api, Screen.PrimaryScreen!.Bounds);

    static List<WallpaperBackup> ReadBackups()
    {
        if (!File.Exists(WallpaperJournal))
            return [];
        var raw = File.ReadAllText(WallpaperJournal);
        return raw.TrimStart().StartsWith("[")
            ? JsonSerializer.Deserialize<List<WallpaperBackup>>(raw) ?? []
            :
            [
                JsonSerializer.Deserialize<WallpaperBackup>(raw)
                    ?? throw new IOException("Invalid wallpaper backup"),
            ];
    }

    static void WriteBackups(List<WallpaperBackup> records)
    {
        if (records.Count == 0)
        {
            File.Delete(WallpaperJournal);
            return;
        }
        Write(WallpaperJournal, records);
    }

    static bool Owned(string? path) => IsGeneratedFallback(Root, path);

    internal static bool IsGeneratedFallback(string directory, string? path)
    {
        if (!string.Equals(Path.GetDirectoryName(path), directory, StringComparison.OrdinalIgnoreCase))
            return false;
        const string prefix = "fallback-";
        const string suffix = ".png";
        string name = Path.GetFileName(path)!;
        return name.Length == prefix.Length + 32 + suffix.Length
            && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            && Guid.TryParseExact(name.AsSpan(prefix.Length, 32), "N", out _);
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr OpenInputDesktop(
        uint flags,
        [MarshalAs(UnmanagedType.Bool)] bool inherit,
        uint access
    );

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool CloseDesktop(IntPtr desktop);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool GetUserObjectInformation(
        IntPtr handle,
        int index,
        System.Text.StringBuilder value,
        int length,
        out int needed
    );

    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    static extern IntPtr GetThreadDesktop(uint id);

    internal static bool IsUserDesktop()
    {
        var h = GetThreadDesktop(GetCurrentThreadId());
        if (h == IntPtr.Zero)
            return false;
        var name = new System.Text.StringBuilder(128);
        return GetUserObjectInformation(h, 2, name, name.Capacity * 2, out _)
            && string.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsInteractiveDesktop()
    {
        var h = OpenInputDesktop(0, false, 0x0001);
        if (h == IntPtr.Zero)
            return false;
        try
        {
            var name = new System.Text.StringBuilder(128);
            return GetUserObjectInformation(h, 2, name, name.Capacity * 2, out _)
                && string.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            CloseDesktop(h);
        }
    }

    public static async Task<string> ApplyFallbackAsync(byte[] png, Rectangle? target = null)
    {
        var (path, previous, enabled) = WriteFallback(png, target);
        if (!enabled)
        {
            // Explorer can acknowledge a new path before enabling the background
            // on a previously solid desktop. Do not write another image while waiting.
            await ConfirmFallbackAsync(() => IsFallbackCurrent(path, target), Task.Delay);
        }

        // Other displays or shutdown can change the journal during the wait.
        var protectedFiles = ReadBackups()
            .SelectMany(x => new[] { x.Original, x.Applied })
            .Append(previous)
            .Append(path);
        CleanFallbacks(Root, protectedFiles);
        return path;
    }

    internal static void CleanFallbacks(string directory, IEnumerable<string?> protectedFiles)
    {
        var keep = protectedFiles
            .Where(file => !string.IsNullOrWhiteSpace(file))
            .Select(file => Path.GetFullPath(file!))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Directory.GetFiles(directory, "fallback-*.png"))
            if (IsGeneratedFallback(directory, f) && !keep.Contains(Path.GetFullPath(f)))
                try
                {
                    if ((File.GetAttributes(f) & FileAttributes.ReparsePoint) == 0)
                        File.Delete(f);
                }
                catch { }
    }

    internal static async Task ConfirmFallbackAsync(Func<bool> isCurrent, Func<int, Task> delay)
    {
        foreach (int milliseconds in new[] { 100, 200, 400, 800, 1000 })
        {
            await delay(milliseconds);
            if (isCurrent())
                return;
        }
        throw new IOException("Windows did not confirm the requested wallpaper.");
    }

    static (string Path, string Previous, bool Enabled) WriteFallback(byte[] png, Rectangle? target)
    {
        Directory.CreateDirectory(Root);
        var api = OpenWallpaper();
        try
        {
            api.GetStatus(out uint status);
            api.GetPosition(out int position);
            if ((status & 2) != 0)
                throw new InvalidOperationException(
                    "Windows slideshow is active; native fallback not applied to avoid replacing it."
                );
            if (position == 5 && Screen.AllScreens.Length > 1)
                throw new InvalidOperationException(
                    "Spanned multi-monitor wallpaper is active; fallback not applied."
                );
            var bounds = target ?? Screen.PrimaryScreen!.Bounds;
            string monitor = MonitorAt(api, bounds);
            api.GetWallpaper(monitor, out var current);
            var records = ReadBackups();
            var backup = records.FirstOrDefault(x =>
                string.Equals(x.Monitor, monitor, StringComparison.OrdinalIgnoreCase)
            );
            if (backup == null || !Owned(current))
            {
                using var personalize = Registry.CurrentUser.OpenSubKey(BackgroundKey);
                int? kind = personalize?.GetValue("BackgroundType") as int?;
                bool solid = kind == 1 || string.IsNullOrWhiteSpace(current);
                if (kind is 2 or 3)
                    throw new InvalidOperationException(
                        "Slideshow or Spotlight active; fallback not applied."
                    );
                if (solid && Screen.AllScreens.Length > 1)
                    throw new InvalidOperationException(
                        "Multi-monitor solid-color mode cannot be safely replaced."
                    );
                if (!solid && !File.Exists(current))
                    throw new InvalidOperationException(
                        "Original wallpaper unavailable; fallback not applied."
                    );
                api.GetBackgroundColor(out uint color);
                backup = new WallpaperBackup(monitor, current, null, solid, color, kind);
            }
            using var stream = new MemoryStream(png);
            using var image = Image.FromStream(stream);
            if (image.Width != bounds.Width || image.Height != bounds.Height)
                throw new IOException("Fallback dimensions mismatch");
            string path = Path.Combine(Root, "fallback-" + Guid.NewGuid().ToString("N") + ".png");
            image.Save(path, ImageFormat.Png);
            var before = records.ToList();
            records.RemoveAll(x => x.Monitor.Equals(monitor, StringComparison.OrdinalIgnoreCase));
            records.Add(backup with { Applied = path });
            WriteBackups(records);
            try
            {
                api.SetWallpaper(monitor, path);
                using (var key = Registry.CurrentUser.CreateSubKey(BackgroundKey))
                    key.SetValue("BackgroundType", 0, RegistryValueKind.DWord);
                api.GetWallpaper(monitor, out var actual);
                if (!string.Equals(actual, path, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Windows wallpaper did not match requested fallback");
                api.GetStatus(out uint actualStatus);
                return (path, current, (actualStatus & 1) != 0);
            }
            catch
            {
                api.GetWallpaper(monitor, out var after);
                if (!string.Equals(after, path, StringComparison.OrdinalIgnoreCase))
                {
                    WriteBackups(before);
                    try
                    {
                        File.Delete(path);
                    }
                    catch { }
                }
                throw;
            }
        }
        finally
        {
            Marshal.ReleaseComObject(api);
        }
    }

    public static void RestoreFallbackFor(Rectangle bounds) => RestoreFallbackCore(bounds, false);

    public static void RestoreFallback() => RestoreFallbackCore(null, true);

    static void RestoreFallbackCore(Rectangle? bounds, bool all)
    {
        var records = ReadBackups();
        if (records.Count == 0)
            return;
        var api = OpenWallpaper();
        try
        {
            var monitors = Monitors(api);
            foreach (var backup in records.ToArray())
            {
                if (!monitors.TryGetValue(backup.Monitor, out var monitorBounds))
                {
                    continue;
                }
                if (!all && monitorBounds != bounds)
                    continue;
                api.GetWallpaper(backup.Monitor, out var current);
                if (Owned(current))
                {
                    if (backup.Solid)
                    {
                        if (monitors.Count > 1)
                            throw new IOException(
                                "Original solid-color state requires its original single-monitor configuration."
                            );
                        if (File.Exists(backup.Original))
                            api.SetWallpaper(backup.Monitor, backup.Original);
                        api.SetBackgroundColor(backup.Color);
                        api.Enable(false);
                        api.GetBackgroundColor(out uint color);
                        api.GetStatus(out uint state);
                        if (color != backup.Color || (state & 1) != 0)
                            throw new IOException(
                                "Original solid background restoration not confirmed"
                            );
                    }
                    else
                    {
                        api.SetWallpaper(backup.Monitor, backup.Original);
                        api.GetWallpaper(backup.Monitor, out var actual);
                        if (
                            !string.Equals(
                                actual,
                                backup.Original,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                            throw new IOException("Original wallpaper restoration not confirmed");
                    }
                    // BackgroundType is global. Restore it only once no other owned monitor remains.
                    if (records.Count == 1)
                    {
                        using var key = Registry.CurrentUser.CreateSubKey(BackgroundKey);
                        if (backup.BackgroundType.HasValue)
                            key.SetValue(
                                "BackgroundType",
                                backup.BackgroundType.Value,
                                RegistryValueKind.DWord
                            );
                        else
                            key.DeleteValue("BackgroundType", false);
                    }
                }
                records.Remove(backup);
                WriteBackups(records);
            }
            if (all && records.Count > 0)
                throw new IOException(
                    "A disconnected display has pending wallpaper recovery; its backup was retained."
                );
        }
        finally
        {
            Marshal.ReleaseComObject(api);
        }
    }

    public static bool IsFallbackCurrent(string path, Rectangle? target = null)
    {
        using var key = Registry.CurrentUser.OpenSubKey(BackgroundKey);
        if (key?.GetValue("BackgroundType") is not int kind || kind != 0)
            return false;
        var api = OpenWallpaper();
        try
        {
            api.GetStatus(out uint status);
            api.GetWallpaper(
                MonitorAt(api, target ?? Screen.PrimaryScreen!.Bounds),
                out var current
            );
            return (status & 1) != 0
                && string.Equals(current, path, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Marshal.ReleaseComObject(api);
        }
    }

    public static string CurrentWallpaper()
    {
        var api = OpenWallpaper();
        try
        {
            api.GetWallpaper(Primary(api), out var path);
            return path;
        }
        finally
        {
            Marshal.ReleaseComObject(api);
        }
    }
}
