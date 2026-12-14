using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed class Scene
{
    readonly Config cfg;
    readonly Size size;
    readonly string? effectiveAdapter;
    readonly Stopwatch clock = Stopwatch.StartNew();

    sealed class Effect
    {
        public long Id,
            StartMs;
        public double Start;
        public Point Source,
            Exit;
        public string? Icon;
        public Color Hue;
        public bool Eject,
            Landed;
        public int Animation,
            IconSize;
        public double Arrival = 5.5,
            Duration = 5.5;
    }

    readonly List<Effect> effects = [];
    long eventId,
        revision;
    readonly string session = Guid.NewGuid().ToString("N");
    string effectStyle = "edge";
    double effectSize = 28;
    int effectRotation;
    public bool SettingsOpen,
        Hold;
    public RenderBudget Budget;
    public double GravityX = .5,
        GravityY = .5,
        GravityStrength;

    public Scene(Config c, Size z, string? adapter = null)
    {
        cfg = c;
        size = z;
        effectiveAdapter = adapter;
        Budget = new(c.Fps, false, false);
    }

    public PointF Center =>
        new((float)(size.Width * cfg.CaptureX), (float)(size.Height * cfg.CaptureY));
    public int Radius => cfg.EffectiveRadius(size.Width);

    public bool Within(Point p) =>
        Math.Sqrt(Math.Pow(p.X - Center.X, 2) + Math.Pow(p.Y - Center.Y, 2)) <= Radius;

    public bool Playing => effects.Count > 0;

    public static Color IconHue(Bitmap b)
    {
        var w = new double[24];
        var r = new double[24];
        var g = new double[24];
        var bl = new double[24];
        for (int y = 0; y < b.Height; y++)
        for (int x = 0; x < b.Width; x++)
        {
            var c = b.GetPixel(x, y);
            if (c.A < 100)
                continue;
            float sat = c.GetSaturation(),
                v = c.GetBrightness();
            if (sat < .24 || v < .10)
                continue;
            int k = ((int)Math.Round(c.GetHue() / 15)) % 24;
            double q = sat * sat * c.A;
            w[k] += q;
            r[k] += q * c.R;
            g[k] += q * c.G;
            bl[k] += q * c.B;
        }
        int n = Array.IndexOf(w, w.Max());
        if (w[n] < 500)
            return Color.White;
        double m = Math.Max(r[n], Math.Max(g[n], bl[n]));
        return Color.FromArgb(
            (int)Math.Clamp(255 * r[n] / m, 0, 255),
            (int)Math.Clamp(255 * g[n] / m, 0, 255),
            (int)Math.Clamp(255 * bl[n] / m, 0, 255)
        );
    }

    public long Trigger(Bitmap? b, Point from, Point to, bool isEject, int iconSize = 40)
    {
        if (effects.Count == 0)
        {
            effectStyle = cfg.Style;
            effectSize = cfg.Size;
            effectRotation = cfg.Rotation;
        }
        string? data = null;
        if (b != null)
        {
            using var ms = new MemoryStream();
            b.Save(ms, ImageFormat.Png);
            data = "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
        }
        var e = new Effect
        {
            Id = ++eventId,
            Start = clock.Elapsed.TotalSeconds,
            StartMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Source = from,
            Exit = to,
            Eject = isEject,
            Animation = 2,
            IconSize = iconSize,
            Icon = data,
            Hue = cfg.WhiteEffect || b == null ? Color.White : IconHue(b),
        };
        if (isEject)
        {
            e.Arrival = 7.35;
            e.Duration = 7.80;
        }
        effects.Add(e);
        return e.Id;
    }

    public void SetExit(long id, Point p)
    {
        var e = effects.Find(x => x.Id == id);
        if (e != null)
            e.Exit = p;
    }

    public (double Arrival, double Duration) Timing(long id)
    {
        var e = effects.First(x => x.Id == id);
        return (e.Arrival, e.Duration);
    }

    public void Land(long id, Point p)
    {
        var e = effects.Find(x => x.Id == id);
        if (e != null)
        {
            e.Exit = p;
            e.Landed = true;
        }
    }

    public void Complete(long id) => effects.RemoveAll(x => x.Id == id);

    public void Cancel()
    {
        Hold = false;
        effects.Clear();
    }

    public string StateJson()
    {
        bool active = effects.Count > 0;
        var e = effects.FirstOrDefault();
        var now = clock.Elapsed.TotalSeconds;
        return JsonSerializer.Serialize(
            new
            {
                size = active ? effectSize : cfg.Size,
                style = active ? effectStyle : cfg.Style,
                rotation = (active ? effectStyle : cfg.Style) == "edge"
                    ? (active ? effectRotation : cfg.Rotation)
                    : 0,
                stars = cfg.Stars,
                orbitStars = cfg.OrbitStars,
                realisticSpace = cfg.RealisticSpace,
                spaceDebris = cfg.SpaceDebris,
                debrisDensity = cfg.DebrisDensity,
                debrisSize = cfg.DebrisSize,
                debrisDrift = cfg.DebrisDrift,
                spaceDust = cfg.SpaceDust,
                topSpeed = cfg.TopSpeed,
                edgeSpeed = cfg.EdgeSpeed,
                topStarSpeed = cfg.TopStarSpeed,
                edgeStarSpeed = cfg.EdgeStarSpeed,
                palette = cfg.Palette,
                temperature = cfg.Temperature,
                brightness = cfg.Brightness,
                glow = cfg.Glow,
                discSpan = cfg.DiscSpan,
                lightSpeed = cfg.LightSpeed,
                contrast = cfg.Contrast,
                saturation = cfg.Saturation,
                hueShift = cfg.HueShift,
                starBrightness = cfg.StarBrightness,
                gpuAdapter = effectiveAdapter ?? cfg.GpuAdapter,
                discStyle = cfg.DiscStyle,
                renderer = cfg.Renderer,
                gpuQuality = cfg.Quality,
                dynamicGravity = true,
                gravityX = GravityX,
                gravityY = GravityY,
                gravityStrength = GravityStrength,
                holeEnabled = cfg.HoleEnabled,
                renderFps = Budget.Fps,
                renderPaused = Budget.Paused,
                batteryRestricted = Budget.BatteryRestricted,
                x = 50,
                y = 50,
                cx = cfg.CaptureX,
                cy = cfg.CaptureY,
                radius = Radius,
                radiusRatio = Radius / (double)Math.Max(1, size.Height),
                ring = false,
                animation = 2,
                devourEnabled = cfg.DevourEnabled,
                vibration = cfg.Vibration,
                soundEnabled = cfg.IconSoundEnabled,
                soundVolume = cfg.IconSoundVolume,
                active,
                t = e == null ? 0 : now - e.Start,
                hold = Hold,
                eventStartMs = e?.StartMs ?? 0,
                session,
                revision = ++revision,
                eventId = e?.Id ?? 0,
                events = effects
                    .Select(v => new
                    {
                        eventId = v.Id,
                        eventStartMs = v.StartMs,
                        t = now - v.Start,
                        hue = $"#{v.Hue.R:X2}{v.Hue.G:X2}{v.Hue.B:X2}",
                        icon = v.Icon,
                        iconSize = v.IconSize,
                        sx = v.Source.X / (double)size.Width,
                        sy = v.Source.Y / (double)size.Height,
                        ex = v.Exit.X / (double)size.Width,
                        ey = v.Exit.Y / (double)size.Height,
                        eject = v.Eject,
                        animation = v.Animation,
                        arrival = v.Arrival,
                        duration = v.Duration,
                        landed = v.Landed,
                    })
                    .ToArray(),
            }
        );
    }
}
