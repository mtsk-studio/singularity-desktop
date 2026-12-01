using System;

namespace Singularity.NativeGpuVideo
{
    internal static class NativeIconPaths
    {
        private const double Tau = 2.0 * Math.PI;
        private const double Turn = -1.0;

        internal const double SlingRelease = 3.56;
        internal const double SlingEnd = 7.35;
        internal const double SlingTail = 7.80;

        private const double TopIn = 2.45;
        private const double TopCenter = 3.12;
        private const double TopExit = 3.56;
        private const double TopEnd = 6.10;
        internal const double TopTail = 6.50;

        internal static (double X, double Y, double Angle, double Radius) Edge(
            double x, double y, double sx, double sy, double ex, double ey,
            double t, double disk, int j, double rotation, double span, bool eject)
        {
            return ContinuousPath(x, y, sx, sy, ex, ey, t, disk, j, true, rotation, span, eject);
        }

        internal static (double X, double Y, double Angle, double Radius) Top(
            double x, double y, double sx, double sy, double ex, double ey,
            double t, double disk, int j, bool eject)
        {
            if (eject)
                return ContinuousPath(x, y, sx, sy, ex, ey, t, disk, j, false, 0.0, 1.0, true);

            double dx = sx - x;
            double dy = sy - y;
            double startR = Hypot(dx, dy);
            double a0 = Math.Atan2(dy, dx);
            double destR = Hypot(ex - x, ey - y);
            double destA = Math.Atan2(ey - y, ex - x);
            double horizon = disk * .132;

            double near = Clamp(startR / (horizon * .92));
            bool direct = near < .15;
            double turns = (1.15 + .55 * Clamp((startR - horizon) / (disk * .30))) * near;
            double inner = Math.Min(startR, horizon * .94);
            double orbitR = Math.Max(inner, Math.Min(startR, horizon * 1.19));
            double endIn = direct ? .72 : TopCenter;

            double r;
            double a;
            if (t < endIn)
            {
                double u = Clamp(t / endIn);
                double f = Smooth(u);
                if (direct)
                {
                    r = startR * (1.0 - f);
                    a = a0 - Tau * .12 * f * near;
                }
                else if (t < TopIn)
                {
                    double v = Clamp(t / TopIn);
                    double w = Smooth(v);
                    r = Mix(startR, orbitR, w);
                    a = a0 - Tau * turns * (v * v * (2.0 - v));
                }
                else
                {
                    double v = Clamp((t - TopIn) / (TopCenter - TopIn));
                    r = orbitR * (1.0 - Smooth(v));
                    a = a0 - Tau * turns - Tau * .24 * (v - v * v * .5) * near;
                }
            }
            else if (!eject || t <= TopExit)
            {
                return (x, y, 0.0, 0.0);
            }
            else
            {
                double u = Clamp((t - TopExit) / (TopEnd - TopExit));
                const double split = .59;
                double exitTurns = 1.15 + .30 * Clamp((destR - horizon) / (disk * .45));
                double rim = Math.Min(destR * .82, horizon * 1.18);
                if (u <= split)
                {
                    double v = u / split;
                    r = rim * Smooth(v);
                }
                else
                {
                    double v = (u - split) / (1.0 - split);
                    r = Mix(rim, destR, Smooth(v));
                }

                a = destA + Tau * exitTurns * Math.Pow(1.0 - u, 2.15);
            }

            double spread = (Random(j + 17.0) - .5)
                * Math.Min(r * .15, disk * .014)
                * Math.Sin(Math.PI * Clamp(t / (t <= TopCenter ? 5.5 : TopEnd)));
            return (x + Math.Cos(a) * (r + spread), y + Math.Sin(a) * (r + spread), a, r);
        }

        internal sealed class SlingPlan
        {
            internal readonly double X;
            internal readonly double Y;
            internal readonly double Angle;
            internal readonly double Aspect;
            internal readonly double Span;
            internal readonly double R0;
            internal readonly double DestR;
            internal readonly double A0;
            internal readonly double DestA;
            internal readonly double Rim;
            internal readonly double Outer;
            internal readonly double Sweep;
            internal readonly double Launch;
            internal readonly double Omega;
            internal readonly double Travel;

            internal SlingPlan(
                double x, double y, double sx, double sy, double ex, double ey,
                double disk, bool edge, double rotation, double span)
            {
                X = x;
                Y = y;
                Angle = edge ? rotation : 0.0;
                Aspect = edge ? .94 : 1.0;
                Span = edge ? span : 1.0;

                var q = RotatePoint(sx, sy, x, y, -Angle);
                var z = RotatePoint(ex, ey, x, y, -Angle);
                double ax = (q.X - x) / Span;
                double ay = (q.Y - y) / Aspect;
                double bx = (z.X - x) / Span;
                double by = (z.Y - y) / Aspect;
                R0 = Hypot(ax, ay);
                DestR = Hypot(bx, by);
                A0 = Math.Atan2(ay, ax);
                DestA = Math.Atan2(by, bx);

                double co = Math.Cos(Angle);
                double si = Math.Sin(Angle);
                double limitX = Math.Max(1.0, x - 12.0) / Hypot(Span * co, Aspect * si);
                double limitY = Math.Max(1.0, y - 12.0) / Hypot(Span * si, Aspect * co);
                double cap = Math.Min(limitX, limitY);
                Rim = Math.Min(disk * (edge ? .147 : .156), cap * .62);
                Outer = Math.Min(cap, Math.Max(Rim + disk * .09, DestR));

                Sweep = Tau * 1.25;
                double launchBase = DestA - Turn * Sweep;
                Travel = WrapTurn(Turn * (launchBase - A0)) + Tau;
                Launch = A0 + Turn * Travel;
                double duration = SlingEnd - SlingRelease;
                Omega = Turn * Sweep / duration;
            }
        }

        internal static (double X, double Y, double Angle, double Radius) SlingPoint(
            SlingPlan p, double t, double disk, int j, bool eject)
        {
            const double release = SlingRelease;
            const double end = SlingEnd;
            const double approach = 1.82;

            double a;
            double r;
            if (!eject)
            {
                double u = Clamp(t / 3.35);
                double f = Smooth(u);
                r = Mix(p.R0, 0.0, f);
                a = p.A0 + Turn * Tau * 1.12 * f;
            }
            else if (t <= release)
            {
                double u = Clamp(t / release);
                double u2 = u * u;
                double u3 = u2 * u;
                a = p.A0 + Turn * p.Travel * Smoother(u)
                    + p.Omega * release * u3 * (-4.0 + 7.0 * u - 3.0 * u2);
                r = Mix(p.R0, p.Rim, Smoother(Clamp(t / approach)));
            }
            else
            {
                double u = Clamp((t - release) / (end - release));
                double u2 = u * u;
                double u3 = u2 * u;
                double q = u + u3 * (4.0 - 7.0 * u + 3.0 * u2);
                a = p.Launch + Turn * p.Sweep * q;
                double baseRadius = p.Rim + (p.Outer - p.Rim) * Smoother(q);
                double correction = Smoother((q - .80) / .20);

                if (p.DestR > p.Outer)
                {
                    double finalLimit = SlingBoundary(p, p.DestA);
                    double fraction = (p.DestR - p.Outer) / Math.Max(.0001, finalLimit - p.Outer);
                    r = baseRadius + (SlingBoundary(p, a) - baseRadius) * fraction * correction;
                }
                else
                {
                    r = baseRadius + (p.DestR - p.Outer) * correction;
                }
            }

            double phase = t <= release ? Clamp(t / release) : Clamp((t - release) / (end - release));
            double envelope = Math.Pow(Math.Sin(Math.PI * phase), 4.0);
            double spread = (Random(j + 17.0) - .5) * Math.Min(r * .10, disk * .015) * envelope;
            double px = p.X + Math.Cos(a) * (r + spread) * p.Span;
            double py = p.Y + Math.Sin(a) * (r + spread) * p.Aspect;
            var point = RotatePoint(px, py, p.X, p.Y, p.Angle);
            return (point.X, point.Y, a + p.Angle, r);
        }

        internal delegate (double X, double Y, double Angle, double Radius) SlingSample(
            double time, int j);

        internal sealed class SlingSampler
        {
            private (double X, double Y, double Sx, double Sy, double Ex, double Ey,
                double Disk, bool Edge, double Rotation, double Span) pathKey;

            private SlingSample pathSample = null!;

            internal SlingSample Update(
                double x, double y, double sx, double sy, double ex, double ey,
                double t, double disk, bool edge, double rotation, double span, bool landed)
            {
                var key = (x, y, sx, sy, ex, ey, disk, edge, rotation, span);
                SlingSample prior = pathSample;
                if (prior != null && (pathKey.Equals(key) || landed))
                    return prior;

                var plan = new SlingPlan(x, y, sx, sy, ex, ey, disk, edge, rotation, span);
                SlingSample fresh = (time, j) => SlingPoint(plan, time, disk, j, true);

                if (prior == null || t < .02)
                {
                    pathSample = fresh;
                }
                else
                {
                    double start = t;
                    double finish = Math.Max(start + .001, Math.Min(SlingEnd, start + .65));
                    pathSample = (time, j) =>
                    {
                        if (time <= start)
                            return prior(time, j);
                        if (time >= finish)
                            return fresh(time, j);

                        var a = prior(time, j);
                        var b = fresh(time, j);
                        double f = Smooth(Clamp((time - start) / (finish - start)));
                        return (Mix(a.X, b.X, f), Mix(a.Y, b.Y, f),
                            Mix(a.Angle, b.Angle, f), Mix(a.Radius, b.Radius, f));
                    };
                }

                pathKey = key;
                return pathSample;
            }
        }

        private static (double X, double Y, double Angle, double Radius) ContinuousPath(
            double x, double y, double sx, double sy, double ex, double ey,
            double t, double disk, int j, bool edge, double rotation, double span, bool eject)
        {
            return eject
                ? SlingPoint(new SlingPlan(x, y, sx, sy, ex, ey, disk, edge, rotation, span),
                    t, disk, j, true)
                : LegacyAbsorptionPath(x, y, sx, sy, ex, ey, t, disk, j, edge, rotation, false);
        }

        private static (double X, double Y, double Angle, double Radius) LegacyAbsorptionPath(
            double x, double y, double sx, double sy, double ex, double ey,
            double t, double disk, int j, bool edge, double rotation, bool eject)
        {
            double angle = edge ? rotation : 0.0;
            double aspect = edge ? .94 : 1.0;
            var q = RotatePoint(sx, sy, x, y, -angle);
            var z = RotatePoint(ex, ey, x, y, -angle);
            double ax = q.X - x;
            double ay = (q.Y - y) / aspect;
            double bx = z.X - x;
            double by = (z.Y - y) / aspect;
            double r0 = Hypot(ax, ay);
            double r1 = Hypot(bx, by);
            double a0 = Math.Atan2(ay, ax);
            double dest = Math.Atan2(by, bx);
            double seed = Random(j + 17.0);

            double rOuter = disk * (edge ? .179 : .32);
            double rInner = disk * (edge ? .137 : .14);
            double rHorizon = disk * (edge ? .104 : .102);
            const double sign = Turn;
            const double A = 1.82;
            const double B = 3.35;
            const double C = 5.5;

            double aA = a0 + sign * (edge ? 1.8 : 2.05);
            double aB = aA + sign * (edge ? Tau : Tau * .73);
            double delta = WrapTurn(sign * (dest - aB));
            double aC = aB + sign * (delta + (delta < .55 ? Tau : 0.0));
            double speedA = (aA - a0) / A * .85;
            double speedB = (aC - aB) / (C - B) * .85;

            double a;
            double r;
            if (t <= A)
            {
                double u = Clamp(t / A);
                double f = Smooth(u);
                double rApproach = Math.Min(Math.Max(r0, rInner), rOuter);
                r = Mix(r0, rInner, f) + Math.Max(0.0, rApproach - rInner) * Math.Sin(Math.PI * f) * .24;
                a = Hermite(a0, aA, 0.0, speedA, A, u);
            }
            else if (t <= B)
            {
                double u = Clamp((t - A) / (B - A));
                double f = Smooth(u);
                a = Hermite(aA, aB, speedA, speedB, B - A, u);
                r = Mix(rInner, rHorizon, f) + Math.Sin(Math.PI * f) * (rOuter - rInner) * .85;
            }
            else
            {
                double u = Clamp((t - B) / (C - B));
                double f = Smooth(u);
                a = Hermite(aB, aC, speedB, 0.0, C - B, u);
                r = Mix(rHorizon, eject ? r1 : 0.0, f);
            }

            double spread = (seed - .5) * disk * .024 * Math.Sin(Math.PI * Clamp(t / C));
            double jitter = (Math.Sin(t * 35.0 + j * .5) + Math.Sin(t * 51.0 + j))
                * .52 * Math.Sin(Math.PI * Clamp(t / B))
                * Clamp(disk / 538.0, .8, 2.3) * (t < B ? 1.0 : 0.0);
            var p = RotatePoint(
                x + Math.Cos(a) * (r + spread + jitter),
                y + Math.Sin(a) * (r + spread + jitter) * aspect,
                x, y, angle);
            return (p.X, p.Y, a + angle, r);
        }

        private static double SlingBoundary(SlingPlan p, double a)
        {
            double co = Math.Cos(p.Angle);
            double si = Math.Sin(p.Angle);
            double dx = Math.Cos(a) * p.Span;
            double dy = Math.Sin(a) * p.Aspect;
            double bx = Math.Max(1.0, p.X - 3.0) / Math.Max(1e-9, Math.Abs(dx * co - dy * si));
            double by = Math.Max(1.0, p.Y - 3.0) / Math.Max(1e-9, Math.Abs(dx * si + dy * co));
            double lo = Math.Min(bx, by);
            double hi = Math.Max(bx, by);
            return lo / Math.Pow(1.0 + Math.Pow(lo / hi, 64.0), 1.0 / 64.0);
        }

        private static double Clamp(double value, double min = 0.0, double max = 1.0)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        private static double Mix(double a, double b, double t)
        {
            return a + (b - a) * t;
        }

        private static double Smooth(double u)
        {
            return u * u * (3.0 - 2.0 * u);
        }

        private static double Smoother(double u)
        {
            u = Clamp(u);
            return u * u * u * (10.0 + u * (-15.0 + 6.0 * u));
        }

        private static double Random(double i)
        {
            double value = Math.Sin(i * 127.1 + 311.7) * 43758.5453;
            return value - Math.Floor(value);
        }

        private static double WrapTurn(double value)
        {
            return ((value % Tau) + Tau) % Tau;
        }

        private static (double X, double Y) RotatePoint(
            double px, double py, double x, double y, double angle)
        {
            double dx = px - x;
            double dy = py - y;
            double co = Math.Cos(angle);
            double si = Math.Sin(angle);
            return (x + (dx * co - dy * si), y + (dx * si + dy * co));
        }

        private static double Hypot(double x, double y)
        {
            if (double.IsInfinity(x) || double.IsInfinity(y))
                return double.PositiveInfinity;

            double scale = Math.Max(Math.Abs(x), Math.Abs(y));
            if (scale == 0.0)
                return 0.0;

            x /= scale;
            y /= scale;
            return Math.Sqrt(x * x + y * y) * scale;
        }

        private static double Hermite(double a, double b, double va, double vb, double d, double u)
        {
            double u2 = u * u;
            double u3 = u2 * u;
            return (2.0 * u3 - 3.0 * u2 + 1.0) * a
                + (u3 - 2.0 * u2 + u) * d * va
                + (-2.0 * u3 + 3.0 * u2) * b
                + (u3 - u2) * d * vb;
        }
    }
}
