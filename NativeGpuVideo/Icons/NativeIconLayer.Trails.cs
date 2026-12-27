using System.Text.Json;

namespace Singularity.NativeGpuVideo;

internal sealed partial class NativeIconLayer
{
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
