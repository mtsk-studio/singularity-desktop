namespace Singularity.NativeGpuVideo;

// CPU reference star raster, matching the original JS Float32 input positions,
// projection, line sampling and maximum-alpha writes. The GPU owns composition.
internal sealed class NativeStarRaster
{
    const int N = 720,
        MaxStars = 10000;
    const double Tau = 2 * Math.PI;
    readonly float[] positions;
    readonly int width,
        height;
    readonly Region edge,
        top;
    Region? stretched;
    double stretchedSpan;
    (int Count, bool Top, double Disk, double Rotation, double Span)? candidateKey;
    Star[] candidates = Array.Empty<Star>();

    readonly record struct Region(double[] Rad, double[] Length);

    readonly record struct Star(
        int Id,
        double Theta,
        double Rad,
        double Stretch,
        double Alpha,
        bool Big
    );

    static double Clamp(double t, double min = 0, double max = 1) => Math.Clamp(t, min, max);

    static double Smooth(double t)
    {
        t = Clamp(t);
        return t * t * (3 - 2 * t);
    }

    static double Rnd(int i)
    {
        double x = Math.Sin(i * 127.1 + 311.7) * 43758.5453;
        return x - Math.Floor(x);
    }

    static double H(double x, double y) => Math.Sqrt(x * x + y * y);

    static int Round(double x) => (int)Math.Floor(x + .5);

    static double Wrap(double x, double period) => (x % period + period) % period;

    internal NativeStarRaster(int w, int h)
    {
        if (w <= 0 || h <= 0)
            throw new ArgumentOutOfRangeException();
        width = w;
        height = h;
        positions = new float[MaxStars * 4];
        for (int i = 0; i < MaxStars; i++)
        {
            int j = i * 4;
            positions[j] = (float)(Rnd(j + 1) * w);
            positions[j + 1] = (float)(Rnd(j + 2) * h);
            positions[j + 2] = Round((.14 + Rnd(j + 3) * .61) * 255);
            positions[j + 3] = Rnd(j + 4) > .975 ? 1 : 0;
        }
        edge = BuildRegion(false);
        top = BuildRegion(true);
    }

    static Region BuildRegion(bool isTop)
    {
        var polygon = new (double X, double Y)[]
        {
            (-.549, .002),
            (-.506, .011),
            (-.426, -.007),
            (-.337, -.045),
            (-.249, -.066),
            (-.207, -.084),
            (-.145, -.153),
            (-.065, -.187),
            (.007, -.209),
            (.08, -.185),
            (.141, -.152),
            (.198, -.098),
            (.237, -.048),
            (.295, -.037),
            (.367, -.023),
            (.441, -.011),
            (.468, .006),
            (.489, .039),
            (.416, .029),
            (.338, .024),
            (.255, .032),
            (.23, .04),
            (.22, .098),
            (.185, .145),
            (.134, .187),
            (.072, .215),
            (-.014, .224),
            (-.076, .219),
            (-.126, .199),
            (-.177, .153),
            (-.216, .103),
            (-.245, .067),
            (-.244, .037),
            (-.29, .036),
            (-.358, .035),
            (-.434, .029),
            (-.504, .024),
        };
        var rad = new double[N + 1];
        var length = new double[N + 1];
        for (int i = 0; i < N; i++)
        {
            if (isTop)
            {
                rad[i] = .535;
                continue;
            }
            double a = i * Tau / N,
                dx = Math.Cos(a),
                dy = Math.Sin(a),
                max = 0;
            for (int j = 0; j < polygon.Length; j++)
            {
                var (x, y) = polygon[j];
                var (ex, ey) = polygon[(j + 1) % polygon.Length];
                double vx = ex - x,
                    vy = ey - y,
                    den = dx * vy - dy * vx;
                if (Math.Abs(den) < 1e-9)
                    continue;
                double t = (x * vy - y * vx) / den,
                    u = (x * dy - y * dx) / den;
                if (t >= 0 && u >= -1e-7 && u <= 1 + 1e-7)
                    max = Math.Max(max, t);
            }
            rad[i] = max == 0 ? .16 : max;
        }
        rad[N] = rad[0];
        FillLength(rad, length, false);
        return new(rad, length);
    }

    static void FillLength(double[] rad, double[] length, bool single)
    {
        for (int i = 1; i <= N; i++)
        {
            double a = i * Tau / N,
                b = (i - 1) * Tau / N;
            double v =
                length[i - 1]
                + H(
                    rad[i] * Math.Cos(a) - rad[i - 1] * Math.Cos(b),
                    rad[i] * Math.Sin(a) - rad[i - 1] * Math.Sin(b)
                );
            length[i] = single ? (float)v : v;
        }
    }

    Region GetRegion(bool isTop, double span)
    {
        if (isTop)
            return top;
        if (span == 1)
            return edge;
        if (stretched is Region existing && span == stretchedSpan)
            return existing;
        var r = new double[N + 1];
        var l = new double[N + 1];
        for (int i = 0; i <= N; i++)
        {
            double a = i * Tau / N,
                dx = Math.Cos(a) / span,
                dy = Math.Sin(a);
            double u = Wrap(Math.Atan2(dy, dx), Tau) * N / Tau;
            int j = Math.Min(N - 1, (int)Math.Floor(u));
            double f = u - j;
            r[i] = (float)((edge.Rad[j] + (edge.Rad[j + 1] - edge.Rad[j]) * f) / H(dx, dy));
        }
        FillLength(r, l, true);
        stretchedSpan = span;
        stretched = new(r, l);
        return stretched.Value;
    }

    static (double radius, double distance) Sample(Region reg, double angle, double rotation)
    {
        double u = Wrap(angle - rotation, Tau) * N / Tau;
        int i = Math.Min(N - 1, (int)Math.Floor(u));
        double f = u - i;
        return (
            reg.Rad[i] + (reg.Rad[i + 1] - reg.Rad[i]) * f,
            reg.Length[i] + (reg.Length[i + 1] - reg.Length[i]) * f
        );
    }

    internal double RegionRadius(bool top, double span, double angle, double rotation) =>
        Sample(GetRegion(top, span), angle, rotation).radius;

    Star Project(int i, bool isTop, double disk)
    {
        int j = i * 4;
        double x = width / 2d,
            y = height / 2d,
            E = disk * (isTop ? .127 : .111),
            dx = positions[j] - x,
            dy = positions[j + 1] - y,
            b = Math.Max(.001, H(dx, dy)),
            theta = Math.Atan2(dy, dx);
        double strength = 1 - Smooth((b - disk * .63) / (disk * .72)),
            rad = b + (.5 * (b + Math.Sqrt(b * b + 4 * E * E)) - b) * strength;
        double mag = rad / b,
            band = 1 - Smooth(Math.Abs(rad / disk - (isTop ? .50 : .20)) / (isTop ? .28 : .30)),
            stretch = Math.Min(10, Math.Max(0, (mag - 1) * 12 * strength + band * 2.5)),
            alpha = Math.Min(220, positions[j + 2] * (1 + .18 * Math.Min(1, stretch / 4)));
        return new(i, theta, rad, stretch, alpha, positions[j + 3] != 0);
    }

    static Star Move(Star v, Region reg, double disk, double rotation, double seconds)
    {
        var s = Sample(reg, v.Theta, rotation);
        double ratio = v.Rad / (disk * s.radius);
        double seed = Wrap(Math.Sin((v.Id + 17) * 78.233) * 43758.5453, 1),
            speed = (.7 + 2.2 * seed) * disk / 760;
        double distance = Wrap(
            s.distance - seconds * speed / (disk * Math.Max(.12, ratio)),
            reg.Length[N]
        );
        int lo = 0,
            hi = N;
        while (hi - lo > 1)
        {
            int m = (lo + hi) >> 1;
            if (reg.Length[m] <= distance)
                lo = m;
            else
                hi = m;
        }
        double f =
                (distance - reg.Length[lo]) / Math.Max(1e-9, reg.Length[lo + 1] - reg.Length[lo]),
            a = (lo + f) * Tau / N + rotation,
            r = (reg.Rad[lo] + (reg.Rad[lo + 1] - reg.Rad[lo]) * f) * ratio * disk;
        return v with { Theta = a, Rad = r };
    }

    internal void Draw(
        uint[] pixels,
        int count,
        double disk,
        bool isTop,
        double rotation,
        double span,
        bool holeEnabled,
        bool motion = false,
        bool animated = false,
        double seconds = 0,
        Rectangle? area = null,
        byte[]? pixelMask = null
    ) =>
        Raster(
            pixels,
            null,
            count,
            disk,
            isTop,
            rotation,
            span,
            holeEnabled,
            motion,
            animated,
            seconds,
            area,
            pixelMask
        );

    internal void DrawAlpha(
        byte[] pixels,
        int count,
        double disk,
        bool isTop,
        double rotation,
        double span,
        bool holeEnabled,
        bool motion = false,
        bool animated = false,
        double seconds = 0,
        Rectangle? area = null,
        byte[]? pixelMask = null
    ) =>
        Raster(
            null,
            pixels,
            count,
            disk,
            isTop,
            rotation,
            span,
            holeEnabled,
            motion,
            animated,
            seconds,
            area,
            pixelMask
        );

    void Raster(
        uint[]? pixels,
        byte[]? alphaPixels,
        int count,
        double disk,
        bool isTop,
        double rotation,
        double span,
        bool holeEnabled,
        bool motion,
        bool animated,
        double seconds,
        Rectangle? area,
        byte[]? pixelMask
    )
    {
        var bounds = area ?? new Rectangle(0, 0, width, height);
        int length = pixels?.Length ?? alphaPixels!.Length;
        if (
            length != bounds.Width * bounds.Height
            || pixelMask != null && pixelMask.Length != length
            || !double.IsFinite(disk)
            || disk <= 0
            || !double.IsFinite(span)
            || span <= 0
        )
            throw new ArgumentException();
        if (pixels != null)
            Array.Clear(pixels);
        else
            Array.Clear(alphaPixels!);
        count = Math.Clamp(count, 0, MaxStars);
        double x = width / 2d,
            y = height / 2d;
        var reg = GetRegion(isTop, span);
        bool Contains(double px, double py)
        {
            double dx = px - x,
                dy = py - y,
                r = H(dx, dy) / disk;
            if (r > .551 * Math.Max(1, span))
                return false;
            if (r < .145 * Math.Min(1, span))
                return true;
            return r <= Sample(reg, Math.Atan2(dy, dx), rotation).radius;
        }
        void Put(int px, int py, double a)
        {
            if (px < bounds.X || py < bounds.Y || px >= bounds.Right || py >= bounds.Bottom)
                return;
            int j = (py - bounds.Y) * bounds.Width + px - bounds.X;
            if (motion && holeEnabled)
            {
                bool inside;
                if (pixelMask != null)
                {
                    byte hit = pixelMask[j];
                    if (hit == 0)
                    {
                        hit = (byte)(Contains(px + .5, py + .5) ? 1 : 2);
                        pixelMask[j] = hit;
                    }
                    inside = hit == 1;
                }
                else
                    inside = Contains(px + .5, py + .5);
                if (inside != animated)
                    return;
            }
            int alpha = Round(a);
            if (alpha <= 0)
                return;
            if (pixels != null)
            {
                if (alpha > (pixels[j] >> 24))
                    pixels[j] = ((uint)alpha << 24) | 0xF6E9E1u;
            }
            else if (alpha > alphaPixels![j])
                alphaPixels[j] = (byte)alpha; // little-endian RGBA, identical to JS Uint32Array
        }
        void Paint(Star v)
        {
            double px = x + Math.Cos(v.Theta) * v.Rad,
                py = y + Math.Sin(v.Theta) * v.Rad;
            if (v.Stretch < .45)
            {
                int ix = (int)Math.Floor(px),
                    iy = (int)Math.Floor(py);
                Put(ix, iy, v.Alpha);
                if (v.Big)
                {
                    Put(ix + 1, iy, v.Alpha * .65);
                    Put(ix, iy + 1, v.Alpha * .65);
                    Put(ix + 1, iy + 1, v.Alpha * .3);
                }
                return;
            }
            double len = 1 + v.Stretch * (v.Big ? 1.35 : 1);
            int steps = (int)Math.Ceiling(len * 1.7);
            for (int k = 0; k <= steps; k++)
            {
                double f = k / (double)steps - .5,
                    a = v.Theta + f * len / Math.Max(v.Rad, 1),
                    sx = x + Math.Cos(a) * v.Rad,
                    sy = y + Math.Sin(a) * v.Rad;
                double fade = .22 + .78 * Math.Pow(Math.Cos(f * Math.PI), .7);
                int ix = (int)Math.Floor(sx),
                    iy = (int)Math.Floor(sy);
                double fx = sx - ix,
                    fy = sy - iy;
                Put(ix, iy, v.Alpha * fade * (1 - fx) * (1 - fy));
                Put(ix + 1, iy, v.Alpha * fade * fx * (1 - fy));
                Put(ix, iy + 1, v.Alpha * fade * (1 - fx) * fy);
                Put(ix + 1, iy + 1, v.Alpha * fade * fx * fy);
            }
        }
        if (animated && holeEnabled)
        {
            var key = (count, isTop, disk, rotation, span);
            if (candidateKey != key)
            {
                var list = new List<Star>();
                for (int i = 0; i < count; i++)
                {
                    var v = Project(i, isTop, disk);
                    if (v.Rad <= Sample(reg, v.Theta, rotation).radius * disk + 9)
                        list.Add(v);
                }
                candidates = list.ToArray();
                candidateKey = key;
            }
            foreach (var v in candidates)
                Paint(Move(v, reg, disk, rotation, seconds));
            return;
        }
        for (int i = 0; i < count; i++)
        {
            if (!holeEnabled)
            {
                int j = i * 4,
                    ix = (int)Math.Floor(positions[j]),
                    iy = (int)Math.Floor(positions[j + 1]);
                double a = positions[j + 2];
                Put(ix, iy, a);
                if (positions[j + 3] != 0)
                {
                    Put(ix + 1, iy, a * .65);
                    Put(ix, iy + 1, a * .65);
                    Put(ix + 1, iy + 1, a * .3);
                }
                continue;
            }
            Star v = Project(i, isTop, disk);
            if (animated)
            {
                if (v.Rad <= Sample(reg, v.Theta, rotation).radius * disk + 9)
                    Paint(Move(v, reg, disk, rotation, seconds));
            }
            else
                Paint(v);
        }
    }
}
