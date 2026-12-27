using System.Text.Json;

namespace Singularity.NativeGpuVideo;

// Original fragment timings and deterministic path sampling; all actual icon
// pixels are kept in a single GPU texture per active event. No full-screen CPU
// bitmap and no idle effect resources.
internal sealed class NativeIconLayer : IDisposable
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

    void Trail(
        NativeIconPaths.SlingSample sample,
        double start,
        double end,
        int count,
        int j,
        Color c,
        double alpha,
        double width
    )
    {
        if (alpha <= 0 || end <= start)
            return;
        var points = new PointF[count + 1];
        for (int i = 0; i <= count; i++)
        {
            var p = sample(M(start, end, i / (double)count), j);
            points[i] = new((float)p.X, (float)p.Y);
        }
        batch.Trail(points, c, alpha, width);
    }

    void Tile(Asset a, double x, double y, double sz, int j, double rot, double alpha)
    {
        if (a.Image == null || a.Event.Landed)
            return;
        double u = j % 8 / 8d,
            v = (j / 8) % 8 / 8d;
        batch.Sprite(
            a.Image,
            x,
            y,
            sz,
            sz,
            rot,
            Color.White,
            alpha,
            false,
            u,
            v,
            u + .125,
            v + .125
        );
    }

    void Whole(Asset a, double x, double y, double sz, double alpha)
    {
        if (a.Image != null && !a.Event.Landed)
            batch.Sprite(a.Image, x, y, sz, sz, 0, Color.White, alpha);
    }

    void Continuous(
        Asset asset,
        NativeIconPaths.SlingSample p,
        double t,
        Color col,
        double sz,
        double disk,
        double quality,
        double sx,
        double sy,
        double x,
        double y
    )
    {
        bool eject = asset.Event.Eject;
        double end = eject ? 7.35 : 3.35,
            age = Math.Clamp(t, 0, end),
            env = S(age / .32) * S(((eject ? 7.80 : end) - t) / (eject ? .72 : .62)),
            width = Math.Clamp(disk / 538, .85, 2);
        if (t >= (eject ? 7.80 : end))
            return;
        Color hot = Hot(col, .74);
        if (eject && t > 3.56)
        {
            double head = Math.Min(t, 7.35),
                start = 3.56 - .32;
            Trail(
                p,
                start,
                head,
                Math.Max(64, (int)Math.Ceiling((head - start) * 32)),
                0,
                col,
                env * .37,
                width * 2.2
            );
        }
        for (int j = 0; j < Math.Max(3, (int)Math.Floor(7 * quality + .5)); j++)
        {
            double head = Math.Clamp(t - .045 - j * .047, 0, end),
                len =
                    (eject && age > 3.56 ? 1.12 + j * .065 : .32 + j * .045)
                    * (age > 1.25 && age < 3.5 ? 1.35 : 1);
            Trail(
                p,
                Math.Max(0, head - len),
                head,
                eject && age > 3.56 ? 40 : 16,
                j * 7,
                j % 3 == 0 ? hot : col,
                env * (.50 + .25 * R(j + 81)),
                width * (1.6 + j * .18)
            );
        }
        for (int j = 0; j < Math.Max(12, (int)Math.Floor(36 * quality + .5)); j++)
        {
            double f = Math.Clamp(t - R(j + 29) * .35, 0, end);
            if (f <= 0)
                continue;
            var q = p(f, j);
            batch.Dot(q.X, q.Y, width * (.7 + R(j + 7) * 1.2), hot, env * (.35 + .55 * R(j + 11)));
        }
        if (eject && age > .62)
        {
            double aEnv = S((age - .62) / .9) * env;
            for (int j = 0; j < 3; j++)
            {
                double head = Math.Clamp(t - j * .045, 0, end),
                    len = (age > 3.56 ? 1.10 : .64) + j * .14;
                Trail(
                    p,
                    Math.Max(0, head - len),
                    head,
                    36,
                    j * 7,
                    j == 0 ? hot : col,
                    aEnv * (.46 - j * .09),
                    width * (2.6 + j * .65)
                );
            }
        }
        else if (!eject && age > .62 && age < Math.Min(end, 4.3))
        {
            double ae = S((age - .62) / 1.12) * S((4.3 - age) / .92) * env,
                rr = disk * (s.Top ? .224 : .174),
                aspect = s.Top ? 1 : .94,
                phase = -2 * Math.PI * (age * .48 + age * age * .17),
                co = Math.Cos(s.Angle),
                si = Math.Sin(s.Angle);
            for (int j = 0; j < 5; j++)
            {
                double r = rr * (.84 + j * .047),
                    a = phase + j * .82,
                    len = 1.15 + j * .14;
                var points = new PointF[33];
                for (int k = 0; k < points.Length; k++)
                {
                    double th = a + len * k / 32,
                        xx = Math.Cos(th) * r,
                        yy = Math.Sin(th) * r * aspect;
                    points[k] = new((float)(x + xx * co - yy * si), (float)(y + xx * si + yy * co));
                }
                batch.Stroke(points, col, ae * .10, width * 6);
                batch.Stroke(
                    points,
                    hot,
                    ae * (!s.Top && Math.Sin(a) < 0 ? .36 : .69),
                    width * (1.2 + j * .22)
                );
            }
        }
        double inFade = 1 - S(age / 1.92),
            outFade = eject ? S((age - 3.56) / (7.35 - 3.56)) : 0;
        if (age < .2)
            Whole(asset, sx, sy, sz, 1 - S(age / .2));
        for (int j = 0; j < 64; j += Math.Max(1, (int)Math.Floor(1 / quality)))
        {
            double tt = Math.Max(0, age - R(j + 7) * .14 * Math.Sin(Math.PI * age / end)),
                f = age < 3.56
                    ? M(1, .07, S(age / 1.92))
                    : M(.07, 1, S((age - 3.56) / (7.35 - 3.56)));
            var q = p(tt, j);
            double ox = (j % 8 - 3.5) * sz / 8,
                oy = (j / 8 - 3.5) * sz / 8,
                opacity = age < 3.56 ? inFade : outFade * (1 - S((age - (7.35 - .31)) / .31));
            Tile(
                asset,
                q.X + ox * f,
                q.Y + oy * f,
                sz / 8 * f,
                j,
                (R(j + 44) - .5) * 1.8 * Math.Sin(Math.PI * age / end),
                opacity
            );
        }
        if (eject && age > 7.35 - .35)
        {
            var q = p(age, 0);
            Whole(asset, q.X, q.Y, sz, S((age - (7.35 - .35)) / .35));
        }
    }

    void Top(
        Asset a,
        NativeIconPaths.SlingSample p,
        double t,
        Color col,
        double sz,
        double disk,
        double quality,
        double sx,
        double sy,
        double x,
        double y
    )
    {
        double horizon = disk * .132,
            arrival = H(sx - x, sy - y) < horizon * .92 * .15 ? .72 : 3.12,
            width = Math.Clamp(disk / 538, .9, 2.2);
        if (t >= arrival)
            return;
        double age = Math.Min(t, arrival),
            env = S(age / .19) * S((arrival - age) / .32),
            u = C(age / arrival),
            fragFade = 1 - S((u - .46) / .54),
            size = M(1, .025, S(u));
        Color hot = Hot(col, .75);
        for (int j = 0; j < Math.Max(3, (int)Math.Floor(7 * quality + .5)); j++)
        {
            double head = Math.Clamp(age - .035 * j, 0, arrival),
                len = .25 + j * .039;
            Trail(
                p,
                Math.Max(0, head - len),
                head,
                24,
                j * 7,
                j % 3 == 0 ? hot : col,
                env * (.64 + .25 * R(j + 81)),
                width * (1.6 + j * .22)
            );
        }
        for (int j = 0; j < Math.Max(12, (int)Math.Floor(36 * quality + .5)); j++)
        {
            double v = Math.Clamp(age - R(j + 29) * .24, 0, arrival);
            if (v <= 0)
                continue;
            var q = p(v, j);
            batch.Dot(q.X, q.Y, width * (.65 + R(j + 7) * 1.1), hot, env * (.35 + .55 * R(j + 11)));
        }
        if (age < .18)
            Whole(a, sx, sy, sz, 1 - S(age / .18));
        for (int j = 0; j < 64; j += Math.Max(1, (int)Math.Floor(1 / quality)))
        {
            var q = p(Math.Clamp(age - R(j + 7) * .12 * Math.Sin(Math.PI * u), 0, arrival), j);
            double ox = (j % 8 - 3.5) * sz / 8,
                oy = (j / 8 - 3.5) * sz / 8;
            Tile(
                a,
                q.X + ox * size,
                q.Y + oy * size,
                sz / 8 * size,
                j,
                (R(j + 44) - .5) * 1.8 * Math.Sin(Math.PI * u),
                fragFade * S(age / .18)
            );
        }
    }

    internal void Clear()
    {
        foreach (var a in assets.Values)
        {
            stop?.Invoke("icon:" + a.Event.EventId);
            a.Dispose();
        }
        assets.Clear();
    }

    public void Dispose() => Clear();
}
