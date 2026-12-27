using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Singularity.NativeGpuVideo;

namespace SingularityDesktop;

// Independent GDI startup presentation: no D3D, media decoder, main-form
// layout or shell icon enumeration on the first-frame critical path.
internal static class EarlyWallpaper
{
    static readonly ConcurrentDictionary<string, byte> visible = new(
        StringComparer.OrdinalIgnoreCase
    );
    static readonly ConcurrentDictionary<string, byte> live = new(StringComparer.OrdinalIgnoreCase);
    static volatile bool cancelled;
    static int launched;

    internal static string Key(string device, Rectangle b, SceneSettings s)
    {
        var spec = JsonSerializer.Serialize(
            new
            {
                renderVersion = 2,
                device,
                b.Width,
                b.Height,
                s.Style,
                s.Size,
                s.Rotation,
                s.Stars,
                s.OrbitStars,
                s.RealisticSpace,
                s.SpaceDebris,
                s.DebrisDensity,
                s.DebrisSize,
                s.DebrisDrift,
                s.SpaceDust,
                s.Palette,
                s.Temperature,
                s.Brightness,
                s.Glow,
                s.Contrast,
                s.Saturation,
                s.HueShift,
                s.StarBrightness,
                s.DiscSpan,
                s.DiscStyle,
                s.Renderer,
                s.GpuQuality,
                s.HoleEnabled,
                s.RadiusRatio,
            }
        );
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(spec)));
    }

    static string Prefix(string device) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(device)))[..16];

    static string PathFor(string device, Rectangle b, SceneSettings s) =>
        Path.Combine(
            DesktopIntegration.Root,
            "native-startup-" + Prefix(device) + "-" + Key(device, b, s) + ".png"
        );

    internal static void Save(string device, Rectangle b, SceneSettings s, byte[] png)
    {
        if (png.Length > 32 * 1024 * 1024 || s.Active || s.Hold || s.GravityStrength > 0)
            return;
        try
        {
            Directory.CreateDirectory(DesktopIntegration.Root);
            var p = PathFor(device, b, s);
            var tmp = p + ".tmp";
            File.WriteAllBytes(tmp, png);
            File.Move(tmp, p, true);
            foreach (
                var f in Directory.GetFiles(
                    DesktopIntegration.Root,
                    "native-startup-" + Prefix(device) + "-*.png"
                )
            )
                if (f != p)
                    try
                    {
                        File.Delete(f);
                    }
                    catch { }
        }
        catch (Exception ex)
        {
            Program.LogUnhandled("Native startup cache", ex);
        }
    }

    internal static bool HasFrame(string device) =>
        visible.ContainsKey(device) && !live.ContainsKey(device);

    internal static void MarkLive(string device) => live[device] = 0;

    internal static void Cancel() => cancelled = true;

    internal static void Start(Config cfg)
    {
        if (Interlocked.Exchange(ref launched, 1) != 0)
            return;
        var snapshot = cfg.Snapshot();
        var thread = new Thread(() => Run(snapshot))
        {
            IsBackground = true,
            Name = "Singularity early wallpaper",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    sealed class Frame : Form
    {
        readonly Bitmap bitmap;
        internal readonly string Device;
        internal readonly Rectangle Area;
        internal IntPtr ParentLayer;

        internal Frame(string device, Rectangle area, Bitmap image)
        {
            Device = device;
            Area = area;
            bitmap = image;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(-10000, -10000, area.Width, area.Height);
            BackgroundImage = image;
            BackgroundImageLayout = ImageLayout.Stretch;
            BackColor = Color.Black;
            Text = "Singularity early wallpaper";
        }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x80 | 0x20;
                return p;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                BackgroundImage = null;
                bitmap.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    static void Run(Config cfg)
    {
        var frames = new Dictionary<string, Frame>();
        var prepared = new Dictionary<string, (Rectangle Area, Bitmap Image)>();
        var checkedFiles = new HashSet<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var context = new ApplicationContext();
        using var timer = new System.Windows.Forms.Timer { Interval = 100 };
        void Tick()
        {
            if (cancelled || clock.Elapsed.TotalSeconds > 90)
            {
                timer.Stop();
                context.ExitThread();
                return;
            }
            bool shellReady =
                DesktopIntegration.IsInteractiveDesktop() && Native.ListView() != IntPtr.Zero;
            foreach (var screen in Screen.AllScreens)
            {
                string device = screen.DeviceName;
                if (live.ContainsKey(device))
                {
                    if (frames.Remove(device, out var gone))
                        gone.Dispose();
                    if (prepared.Remove(device, out var unused))
                        unused.Image.Dispose();
                    continue;
                }
                if (
                    !screen.Primary
                    && (!cfg.DisplayProfiles.TryGetValue(device, out var p) || !p.Enabled)
                )
                    continue;
                try
                {
                    if (!frames.TryGetValue(device, out var frame))
                    {
                        if (
                            !prepared.TryGetValue(device, out var cached)
                            || cached.Area != screen.Bounds
                        )
                        {
                            if (prepared.Remove(device, out var previous))
                                previous.Image.Dispose();
                            var profile = screen.Primary
                                ? cfg
                                : cfg.DisplayProfiles[device].ToConfig();
                            var state = SceneSettings.Parse(
                                new Scene(profile, screen.Bounds.Size).StateJson()
                            );
                            var file = PathFor(device, screen.Bounds, state);
                            if (checkedFiles.Contains(file))
                                continue;
                            if (!File.Exists(file) || new FileInfo(file).Length > 32 * 1024 * 1024)
                            {
                                checkedFiles.Add(file);
                                continue;
                            }
                            using var image = Image.FromFile(file);
                            if (
                                image.Width != screen.Bounds.Width
                                || image.Height != screen.Bounds.Height
                            )
                                continue;
                            cached = (screen.Bounds, new Bitmap(image));
                            prepared[device] = cached;
                            Program.LogUnhandled(
                                "Native startup cache decoded ("
                                    + clock.ElapsedMilliseconds
                                    + " ms from early startup)",
                                null
                            );
                        }
                        if (!shellReady)
                            continue;
                        prepared.Remove(device);
                        frame = new Frame(device, screen.Bounds, cached.Image);
                        frames.Add(device, frame);
                        frame.Show();
                        frame.ParentLayer = DesktopWallpaperLayer
                            .Attach(frame.Handle, frame.Area)
                            .Parent;
                        frame.Update();
                        visible[device] = 0;
                        Program.LogUnhandled(
                            "Cached native wallpaper visible ("
                                + clock.ElapsedMilliseconds
                                + " ms from early startup)",
                            null
                        );
                    }
                    else if (
                        shellReady
                        && !DesktopWallpaperLayer.Owns(frame.Handle, frame.ParentLayer, frame.Area)
                    )
                        frame.ParentLayer = DesktopWallpaperLayer
                            .Attach(frame.Handle, frame.Area)
                            .Parent;
                }
                catch (Exception ex)
                {
                    visible.TryRemove(device, out _);
                    if (frames.Remove(device, out var bad))
                        bad.Dispose();
                    Program.LogUnhandled("Early wallpaper attachment retry", ex);
                }
            }
            if (live.ContainsKey(Screen.PrimaryScreen?.DeviceName ?? "") && frames.Count == 0)
            {
                timer.Stop();
                context.ExitThread();
            }
        }
        timer.Tick += (s, e) => Tick();
        try
        {
            timer.Start();
            Tick();
            if (!cancelled)
                Application.Run(context);
        }
        catch (Exception ex)
        {
            Program.LogUnhandled("Early wallpaper", ex);
        }
        finally
        {
            visible.Clear();
            foreach (var f in frames.Values)
                f.Dispose();
            foreach (var p in prepared.Values)
                p.Image.Dispose();
        }
    }
}
