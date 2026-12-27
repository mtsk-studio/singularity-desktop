using System.Text.Json;

namespace Singularity.NativeGpuVideo;

// Original fragment timings and deterministic path sampling; all actual icon
// pixels are kept in a single GPU texture per active event. No full-screen CPU
// bitmap and no idle effect resources.
internal sealed partial class NativeIconLayer : IDisposable
{
    internal sealed record Event(
        long EventId,
        long EventStartMs,
        double T,
        string? Hue,
        string? Icon,
        int IconSize,
        double Sx,
        double Sy,
        double Ex,
        double Ey,
        bool Eject,
        double Arrival,
        double Duration,
        bool Landed
    );

    sealed class Asset : IDisposable
    {
        internal Event Event;
        internal readonly NativeIconPaths.SlingSampler Sampler = new();
        internal readonly NativeEffectBatch.ImageAsset? Image;
        internal bool In,
            Out,
            Arrived;

        internal Asset(Event e, NativeEffectBatch batch)
        {
            Event = e;
            if (
                e.Icon != null
                && e.Icon.StartsWith("data:image/png;base64,", StringComparison.Ordinal)
                && e.Icon.Length < 2_000_000
            )
            {
                using var m = new MemoryStream(Convert.FromBase64String(e.Icon[22..]));
                using var b = new Bitmap(m);
                if (b.Width <= 1024 && b.Height <= 1024)
                    Image = batch.Load(b);
            }
        }

        public void Dispose() => Image?.Dispose();
    }

    readonly NativeEffectBatch batch;
    readonly int w,
        h;
    readonly Dictionary<long, Asset> assets = new();
    readonly Action<long>? arrival;
    readonly Action<string, string, double, double>? play;
    readonly Action<string>? stop;
    readonly JsonSerializerOptions options = new() { PropertyNameCaseInsensitive = true };
    SceneSettings s = new();
    string session = "";

    static double C(double x) => Math.Clamp(x, 0, 1);

    static double S(double x)
    {
        x = C(x);
        return x * x * (3 - 2 * x);
    }

    static double M(double a, double b, double t) => a + (b - a) * t;

    static double R(int i)
    {
        double x = Math.Sin(i * 127.1 + 311.7) * 43758.5453;
        return x - Math.Floor(x);
    }

    static double H(double x, double y) => Math.Sqrt(x * x + y * y);

    static Color Hot(Color c, double f) =>
        Color.FromArgb(
            (int)Math.Floor(M(255, c.R, f) + .5),
            (int)Math.Floor(M(255, c.G, f) + .5),
            (int)Math.Floor(M(255, c.B, f) + .5)
        );

    static Color Tint(string? s)
    {
        try
        {
            return ColorTranslator.FromHtml(s ?? "#ffffff");
        }
        catch
        {
            return Color.White;
        }
    }

    internal NativeIconLayer(
        NativeEffectBatch batch,
        int w,
        int h,
        Action<long>? arrival = null,
        Action<string, string, double, double>? play = null,
        Action<string>? stop = null
    )
    {
        this.batch = batch;
        this.w = w;
        this.h = h;
        this.arrival = arrival;
        this.play = play;
        this.stop = stop;
    }

    internal void Apply(SceneSettings q)
    {
        s = q;
        if (session != q.Session)
        {
            Clear();
            session = q.Session;
        }
        Event[] list =
            q.Events.ValueKind == JsonValueKind.Array
                ? JsonSerializer.Deserialize<Event[]>(q.Events.GetRawText(), options) ?? []
                : [];
        var ids = list.Select(x => x.EventId).ToHashSet();
        foreach (var id in assets.Keys.Where(id => !ids.Contains(id)).ToArray())
        {
            stop?.Invoke("icon:" + id);
            assets[id].Dispose();
            assets.Remove(id);
        }
        foreach (var e in list)
        {
            if (assets.TryGetValue(e.EventId, out var a))
                a.Event = e;
            else
                assets.Add(e.EventId, new Asset(e, batch));
        }
    }

    static double Age(Event e, long stamp) => Math.Max(0, (stamp - e.EventStartMs) / 1000d);

    internal (float X, float Y) Vibration(double disk, long stamp)
    {
        if (!s.Vibration)
            return default;
        double amp = 0,
            time = 0,
            x = w / 2d,
            y = h / 2d;
        foreach (var a in assets.Values)
        {
            var e = a.Event;
            double t = Age(e, stamp),
                f;
            if (s.Top)
            {
                double sx = e.Sx * w,
                    sy = e.Sy * h,
                    hr = disk * .132,
                    arr = H(sx - x, sy - y) < hr * .92 * .15 ? .72 : 3.12;
                if (t >= arr + .38)
                    continue;
                var p = NativeIconPaths.Top(x, y, sx, sy, x, y, t, disk, 0, false);
                f = S((hr * 1.55 - p.Radius) / (hr * .65)) * S(t / .23) * S((arr + .38 - t) / .42);
            }
            else
            {
                if (t >= 3.35)
                    continue;
                f = S(t / .45) * S((3.35 - t) / .65);
            }
            if (f > amp)
            {
                amp = f;
                time = t;
            }
        }
        double strength = Math.Min(2.7, 1.6 * disk / 538) * amp;
        return (
            (float)(Math.Sin(time * 43) * strength),
            (float)(Math.Sin(time * 57 + .9) * strength * .7)
        );
    }

    internal void Draw(double disk, long stamp)
    {
        var running = assets.Values.Where(a => Age(a.Event, stamp) < a.Event.Duration).ToArray();
        double quality = Math.Clamp(1.6 / Math.Max(1, running.Length), .12, 1),
            x = w / 2d,
            y = h / 2d;
        foreach (var a in running)
        {
            var e = a.Event;
            double t = Age(e, stamp),
                sx = e.Sx * w,
                sy = e.Sy * h,
                ex = e.Ex * w,
                ey = e.Ey * h,
                sz = Math.Clamp(e.IconSize, 16, 256);
            Color c = Tint(e.Hue);
            if (!a.In)
            {
                a.In = true;
                bool direct = s.Top && H(sx - x, sy - y) < disk * .132 * .92 * .15;
                if (s.SoundEnabled)
                    play?.Invoke(
                        "icon:" + e.EventId + ":in",
                        s.Top ? (direct ? "icon-direct-in" : "icon-top-in") : "icon-edge-in",
                        t,
                        Math.Clamp((sx - x) / w, -.65, .65)
                    );
            }
            if (e.Eject && t >= 3.56 && !a.Out)
            {
                a.Out = true;
                if (s.SoundEnabled)
                    play?.Invoke(
                        "icon:" + e.EventId + ":out",
                        s.Top ? "icon-top-out" : "icon-edge-out",
                        t - 3.56,
                        Math.Clamp((ex - x) / w, -.65, .65)
                    );
            }
            NativeIconPaths.SlingSample point =
                e.Eject
                    ? a.Sampler.Update(
                        x,
                        y,
                        sx,
                        sy,
                        ex,
                        ey,
                        t,
                        disk,
                        !s.Top,
                        s.Angle,
                        s.Span,
                        e.Landed
                    )
                : s.Top
                    ? (time, j) => NativeIconPaths.Top(x, y, sx, sy, ex, ey, time, disk, j, false)
                : (time, j) =>
                    NativeIconPaths.Edge(
                        x,
                        y,
                        sx,
                        sy,
                        ex,
                        ey,
                        time,
                        disk,
                        j,
                        s.Angle,
                        s.Span,
                        false
                    );
            if (s.Top && !e.Eject)
                Top(a, point, t, c, sz, disk, quality, sx, sy, x, y);
            else
                Continuous(a, point, t, c, sz, disk, quality, sx, sy, x, y);
            if (e.Eject && !e.Landed && !a.Arrived && e.Arrival < e.Duration && t >= e.Arrival)
            {
                a.Arrived = true;
                arrival?.Invoke(e.EventId);
            }
        }
        batch.Flush();
    }
}
