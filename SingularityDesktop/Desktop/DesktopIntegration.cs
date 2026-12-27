using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace SingularityDesktop;

internal static class DesktopIntegration
{
    internal static string Root =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Singularity",
            "DesktopIntegration"
        );
    const string BinKey =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\CLSID\{645FF040-5081-101B-9F08-00AA002F954E}\DefaultIcon";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run",
        RunName = "SingularityInteractiveDesktop";
    const string BackgroundKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers";
    static string IconPath => Path.Combine(Root, "black-hole.ico");
    static string BinJournal => Path.Combine(Root, "recycle-original.json");
    static string WallpaperJournal => Path.Combine(Root, "wallpaper-original.json");
    static readonly string[] Names = ["", "empty", "full"];

    record IconValue(string Name, string? Value, int Kind);

    record WallpaperBackup(
        string Monitor,
        string Original,
        string? Applied,
        bool Solid = false,
        uint Color = 0,
        int? BackgroundType = null
    );

    static void Write<T>(string p, T v)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(v));
        File.Move(p + ".tmp", p, true);
    }

    static T? Read<T>(string p) =>
        File.Exists(p) ? JsonSerializer.Deserialize<T>(File.ReadAllText(p)) : default;

    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int ev, uint flags, IntPtr a, IntPtr b);

    internal static bool DesktopIconsEnabled =>
        Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced",
            "HideIcons",
            0
        )
            is not int n
        || n == 0;

    internal static void RefreshIcons() => SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);

    public static bool StartupEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunName) is string;
        }
    }
    public static bool StartupAllowed
    {
        get
        {
            if (!StartupEnabled)
                return false;
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"
            );
            var approval = key?.GetValue(RunName) as byte[];
            return approval == null
                || approval.Length > 0 && (approval[0] == 2 || approval[0] == 6);
        }
    }

    public static void OpenStartupSettings() =>
        System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo("ms-settings:startupapps")
            {
                UseShellExecute = true,
            }
        );

    // Secondary, one-shot, current-user logon route. No elevation, service, or relaunch
    // after explicit Exit. The process checks both opt-in and Windows startup approval.
    static string StartupTaskName =>
        "SingularityInteractiveDesktop-"
        + System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;

    internal static void SyncStartupTask(bool enabled, bool validateOnly = false)
    {
        var type = Type.GetTypeFromProgID("Schedule.Service")
            ?? throw new InvalidOperationException("Task Scheduler unavailable.");
        dynamic service = Activator.CreateInstance(type)!;
        service.Connect();
        dynamic folder = service.GetFolder("\\");
        if (!enabled)
        {
            try
            {
                dynamic task = folder.GetTask(StartupTaskName);
                dynamic actions = task.Definition.Actions;
                if (
                    (int)actions.Count != 1
                    || !string.Equals(
                        (string)actions.Item(1).Path,
                        Environment.ProcessPath,
                        StringComparison.OrdinalIgnoreCase
                    )
                    || (string)actions.Item(1).Arguments != "--startup"
                )
                    throw new IOException(
                        "A different task uses the Singularity startup name. It was retained."
                    );
                if (!validateOnly)
                    folder.DeleteTask(StartupTaskName, 0);
            }
            catch (Exception ex) when (unchecked((uint)ex.HResult) == 0x80070002) { }
            return;
        }
        var exe = Environment.ProcessPath
            ?? throw new InvalidOperationException("Executable path unavailable.");
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
        try
        {
            dynamic old = folder.GetTask(StartupTaskName);
            dynamic oldDef = old.Definition;
            dynamic oldAction = oldDef.Actions.Item(1);
            if (
                (bool)old.Enabled
                && string.Equals((string)oldAction.Path, exe, StringComparison.OrdinalIgnoreCase)
                && (string)oldAction.Arguments == "--startup"
                && (int)oldDef.Principal.RunLevel == 0
                && (int)oldDef.Settings.Priority == 4
                && ((string)oldDef.Triggers.Item(1).Delay is "" or "PT0S")
            )
                return;
        }
        catch (Exception ex) when (unchecked((uint)ex.HResult) == 0x80070002) { }
        dynamic def = service.NewTask(0);
        def.RegistrationInfo.Description =
            "Singularity: immediate per-user logon startup, honoring Startup Apps.";
        def.Principal.UserId = user;
        def.Principal.LogonType = 3;
        def.Principal.RunLevel = 0;
        dynamic trigger = def.Triggers.Create(9);
        trigger.UserId = user;
        trigger.Delay = "PT0S";
        dynamic action = def.Actions.Create(0);
        action.Path = exe;
        action.Arguments = "--startup";
        action.WorkingDirectory = Path.GetDirectoryName(exe);
        def.Settings.Enabled = true;
        def.Settings.Priority = 4;
        def.Settings.StartWhenAvailable = false;
        def.Settings.DisallowStartIfOnBatteries = false;
        def.Settings.StopIfGoingOnBatteries = false;
        def.Settings.ExecutionTimeLimit = "PT0S";
        def.Settings.MultipleInstances = 2;
        folder.RegisterTaskDefinition(StartupTaskName, def, 6, user, null, 3, null);
    }

    public static void SetStartup(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
        {
            var exe = Environment.ProcessPath
                ?? throw new InvalidOperationException("Executable path unavailable");
            var command = "\"" + exe + "\" --startup";
            key.SetValue(RunName, command, RegistryValueKind.String);
            if (!Equals(key.GetValue(RunName), command))
                throw new IOException("Startup registration did not persist");
        }
        else
            key.DeleteValue(RunName, false);
        try
        {
            SyncStartupTask(enabled);
        }
        catch (Exception ex)
        {
            Program.LogUnhandled("Startup fallback registration", ex);
        }
    }

    static string ArtworkPath(int size, int offset, int rotation) =>
        Path.Combine(
            Root,
            "black-hole-v4-" + Math.Clamp(size, 0, 50) + "-" + offset + "-" + rotation + ".ico"
        );

    static bool OwnedIcon(object? value)
    {
        if (value is not string text || !text.EndsWith(",0"))
            return false;
        var p = text[..^2];
        return string.Equals(Path.GetDirectoryName(p), Root, StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(p).StartsWith("black-hole", StringComparison.OrdinalIgnoreCase)
            && Path.GetExtension(p).Equals(".ico", StringComparison.OrdinalIgnoreCase);
    }

    // A nonzero minimum keeps the Recycle Bin recognizable; Windows itself owns the icon slot.
    internal static double ArtworkFraction(int size)
    {
        size = Math.Clamp(size, 0, 150);
        return .8175 + .1675 * Math.Clamp(size, 0, 50) / 50.0;
    }

    // Fit the rotated alpha crop inside the original artwork box. Offset never
    // changes the Shell slot or label. Large shifts trade a little scale for clearance.
    internal static void DrawArtwork(
        Graphics g,
        Bitmap src,
        RectangleF box,
        double fraction,
        int offset,
        int rotation
    )
    {
        double a = rotation * Math.PI / 180,
            co = Math.Abs(Math.Cos(a)),
            si = Math.Abs(Math.Sin(a)),
            rw = src.Width * co + src.Height * si,
            rh = src.Width * si + src.Height * co;
        float dx = (float)(box.Width * .20 * Math.Clamp(offset, -100, 100) / 100.0);
        double w = Math.Max(1, box.Width - 2 * Math.Abs(dx) - 2),
            h = Math.Max(1, box.Height - 2);
        float scale = (float)
            Math.Min(
                fraction * Math.Max(box.Width, box.Height) / Math.Max(src.Width, src.Height),
                Math.Min(w / rw, h / rh)
            );
        var state = g.Save();
        g.TranslateTransform(box.X + box.Width / 2 + dx, box.Y + box.Height / 2);
        g.RotateTransform(rotation);
        g.DrawImage(
            src,
            new RectangleF(
                -src.Width * scale / 2,
                -src.Height * scale / 2,
                src.Width * scale,
                src.Height * scale
            ),
            new RectangleF(0, 0, src.Width, src.Height),
            GraphicsUnit.Pixel
        );
        g.Restore(state);
    }

    internal static Bitmap LoadArtwork()
    {
        using var src = new Bitmap(
            Path.Combine(AppContext.BaseDirectory, "WebWallpaper", "app-icon.png")
        );
        int left = src.Width,
            top = src.Height,
            right = 0,
            bottom = 0;
        for (int y = 0; y < src.Height; y++)
        for (int x = 0; x < src.Width; x++)
        {
            var c = src.GetPixel(x, y);
            if (c.A > 0)
            {
                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x + 1);
                bottom = Math.Max(bottom, y + 1);
            }
        }
        if (right <= left || bottom <= top)
            throw new IOException("Logo artwork is empty");
        return src.Clone(Rectangle.FromLTRB(left, top, right, bottom), PixelFormat.Format32bppArgb);
    }

    internal static void CreateArtwork(string path, int size, int offset, int rotation)
    {
        using var src = LoadArtwork();
        var crop = new Rectangle(0, 0, src.Width, src.Height);
        int[] sizes = [16, 24, 32, 48, 64, 96, 128, 256];
        var images = new List<byte[]>();
        foreach (int n in sizes)
        {
            using var bm = new Bitmap(n, n, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bm);
            g.Clear(Color.Transparent);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            DrawArtwork(
                g,
                src,
                new RectangleF(0, 0, n, n),
                ArtworkFraction(size),
                offset,
                rotation
            );
            using var ms = new MemoryStream();
            bm.Save(ms, ImageFormat.Png);
            images.Add(ms.ToArray());
        }
        using (var w = new BinaryWriter(File.Create(path + ".tmp")))
        {
            w.Write((ushort)0);
            w.Write((ushort)1);
            w.Write((ushort)sizes.Length);
            int payloadOffset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
                w.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
                w.Write((byte)0);
                w.Write((byte)0);
                w.Write((ushort)1);
                w.Write((ushort)32);
                w.Write(images[i].Length);
                w.Write(payloadOffset);
                payloadOffset += images[i].Length;
            }
            foreach (var b in images)
                w.Write(b);
        }
        File.Move(path + ".tmp", path, true);
    }

    public static void SetRecycle(
        bool enabled,
        int artworkSize = 50,
        int offset = 0,
        int rotation = 0
    )
    {
        offset = Math.Clamp(offset, -100, 100);
        rotation = ((rotation % 360) + 360) % 360;
        if (!enabled && !File.Exists(BinJournal))
            return;
        Directory.CreateDirectory(Root);
        using var key = Registry.CurrentUser.CreateSubKey(BinKey);
        if (enabled)
        {
            string artwork = ArtworkPath(artworkSize, offset, rotation);
            if (!File.Exists(artwork))
                CreateArtwork(artwork, artworkSize, offset, rotation);
            if (!File.Exists(BinJournal))
                Write(
                    BinJournal,
                    Names
                        .Select(n => new IconValue(
                            n,
                            key.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames)
                                as string,
                            key.GetValueNames().Contains(n)
                                ? (int)key.GetValueKind(n)
                                : (int)RegistryValueKind.String
                        ))
                        .ToArray()
                );
            string value = artwork + ",0";
            bool changed = false;
            try
            {
                foreach (string n in Names)
                    if (!Equals(key.GetValue(n), value))
                    {
                        key.SetValue(n, value, RegistryValueKind.String);
                        changed = true;
                    }
                if (Names.Any(n => !Equals(key.GetValue(n), value)))
                    throw new IOException("Recycle Bin icon verification failed");
            }
            catch
            {
                try
                {
                    SetRecycle(false);
                }
                catch { }
                throw;
            }
            if (changed)
                SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
            try
            {
                foreach (
                    var f in new DirectoryInfo(Root)
                        .GetFiles("black-hole-v4-*.ico")
                        .OrderByDescending(x => x.LastWriteTimeUtc)
                        .Skip(96)
                )
                    if (!string.Equals(f.FullName, artwork, StringComparison.OrdinalIgnoreCase))
                        f.Delete();
            }
            catch { }
        }
        else if (File.Exists(BinJournal))
        {
            var originals = Read<IconValue[]>(BinJournal)
                ?? throw new IOException("Invalid Recycle Bin icon backup");
            foreach (var v in originals)
                if (OwnedIcon(key.GetValue(v.Name)))
                {
                    if (v.Value == null)
                        key.DeleteValue(v.Name, false);
                    else
                        key.SetValue(v.Name, v.Value, (RegistryValueKind)v.Kind);
                }
            File.Delete(BinJournal);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
    }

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

    static bool Owned(string? path) =>
        path != null
        && Path.GetDirectoryName(path)?.Equals(Root, StringComparison.OrdinalIgnoreCase) == true
        && Path.GetFileName(path).StartsWith("fallback-", StringComparison.OrdinalIgnoreCase);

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

    public static string ApplyFallback(byte[] png, Rectangle? target = null)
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
                if ((actualStatus & 1) == 0)
                    throw new IOException("Windows wallpaper not enabled");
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
            var protectedFiles = records
                .Select(x => x.Applied)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            protectedFiles.Add(current);
            protectedFiles.Add(path);
            foreach (var f in Directory.GetFiles(Root, "fallback-*.png"))
                if (!protectedFiles.Contains(f))
                    try
                    {
                        File.Delete(f);
                    }
                    catch { }
            return path;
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
