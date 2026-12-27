using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Singularity.NativeGpuVideo
{
    internal record struct RockSettings(
        int Stars,
        bool SpaceDebris,
        int DebrisDensity,
        int DebrisSize,
        int DebrisDrift,
        double RadiusRatio,
        bool BatteryRestricted,
        bool Static,
        int DevourSpeed = 100);

    internal sealed partial class NativeRockField
    {
        private const double Tau = 2 * Math.PI;
        private const double UintRange = 4294967296.0;
        private const int SnapshotLimit = 32;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            IncludeFields = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JavaScriptDoubleConverter() }
        };

        private readonly List<Rock> items = new();
        private int width;
        private int height;
        private double clock;
        private double next;
        private double nextGraze = 35;
        private int serial;
        private uint rng;
        private bool seeded;

        private int spawned;
        private int captured;
        private int absorbed;
        private int departed = 0;
        private SpawnInfo? lastSpawn;

        internal NativeRockField(uint seed = 18731)
        {
            rng = seed;
        }

        internal IReadOnlyList<Rock> Items => items; internal void RemoveWhere(Predicate<Rock> predicate)=>items.RemoveAll(predicate);
        internal int Spawned => spawned;
        internal int Captured => captured;
        internal int Absorbed => absorbed;
        internal int Departed => departed;
        internal SpawnInfo? LastSpawn => lastSpawn;

        internal sealed class Rock
        {
            public int Id;
            public double Z;
            public double Rx;
            public double Ry;
            public double A;
            public int Dir;
            public double Theta;
            public int Sprite;
            public string State = "drift";
            public double Scale = 1;
            public double Age;
            public double Size;
            public double X;
            public double Y;
            public EntryData? Entry;
            public GrazeData? Graze;
            public CaptureData? Capture;

            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
            public bool Pinned;
        }

        internal sealed class EntryData
        {
            public double X;
            public double Y;
            public double T;
            public double Duration;

            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
            public bool Reform = false;
        }

        internal sealed class GrazeData
        {
            public double T;
            public double Duration;
            public double Perigee;
        }

        internal sealed class CaptureData
        {
            public double T;
            public double R;
            public double Angle;
            public double Theta;
            public int Dir;
            public double Duration;
        }

        internal readonly record struct SpawnInfo(double X, double Y, double Size, int W, int H);

        internal void Advance(
            int W, int H, RockSettings s, double disk, double dt,
            string mode = "normal", double progress = 0)
        {
            int max = RockCount(s);
            var v = Geometry(W, H, s);
            double speed = Clamp(s.DebrisDrift / 100.0);
            bool normal = mode == "normal";

            if (!s.SpaceDebris)
            {
                if (width == 0 || height == 0)
                    Initialize(W, H, s, disk);

                return;
            }

            if (W != width || H != height)
                Initialize(W, H, s, disk);

            if (items.Count > max)
                items.RemoveRange(max, items.Count - max);

            if (max == 0)
            {
                seeded = false;
                return;
            }

            bool still = IsStatic(s) || speed == 0;
            if (!seeded)
            {
                for (int i = 0; i < max; i++)
                    // Always seed some visible rocks. A fully off-screen field can freeze
                    // before the first entry when the renderer is paused or switched.
                    items.Add(Spawn(W, H, s, disk, initial: still || i % 2 == 0, quickEntry: !still));

                seeded = true;
                next = clock + Range(5, 11);
            }

            if (normal && still)
                return;

            dt = Clamp(dt, 0, .1);
            clock += dt;

            if (normal && clock >= nextGraze)
            {
                if (v.Trigger > 0 && !items.Exists(o => o.State == "capture" || o.Graze != null))
                {
                    var pool = items.FindAll(o => o.State == "drift");
                    if (pool.Count > 0)
                    {
                        Rock o = pool[(int)Math.Floor(Random() * pool.Count)];
                        double r = Hypot(o.X - v.Cx, o.Y - v.Cy);
                        double perigee = Math.Max(0, v.Trigger - Math.Min(6, v.Trigger * .1));
                        double depth = Math.Max(0, Math.Max(r, Math.Max(
                            W * (.28 + .20 * o.Rx), H * (.31 + .15 * o.Ry))) - perigee);
                        o.Graze = new GrazeData
                        {
                            Duration = Math.Max(45, depth * .48),
                            Perigee = perigee
                        };
                    }
                }

                nextGraze = clock + Range(42, 85);
            }

            if ((normal || mode == "restore") && items.Count < max && clock >= next)
            {
                items.Add(Spawn(W, H, s, disk));
                next = clock + Range(5, 11);
            }

            for (int i = items.Count - 1; i >= 0; i--)
            {
                Rock o = items[i];
                if (o.Pinned && normal)
                    continue;

                o.Size = SizeOf(o, W, H, s);
                o.Age += dt;

                if (normal && o.State != "capture" &&
                    Hypot(o.X - v.Cx, o.Y - v.Cy) <= v.Trigger)
                {
                    BeginCapture(o, v.Cx, v.Cy);
                }

                if (mode == "absorb" && o.State != "capture" &&
                    progress >= .12 + (o.Id % 7) * .045)
                {
                    int devourSpeed = s.DevourSpeed == 0 ? 100 : s.DevourSpeed;
                    double duration = Math.Max(.12, Math.Min(
                        3.8 - progress * 2, (1 - progress) * 12 / devourSpeed * 100 - .08));
                    BeginCapture(o, v.Cx, v.Cy, duration);
                }

                if (o.State == "capture")
                {
                    if (o.Capture is CaptureData c)
                    {
                        c.T += dt;
                        double u = Clamp(c.T / c.Duration);
                        double r = c.R * (1 - u * u * (2 - u));
                        double a = c.Angle + c.Dir * (.16 * u + Tau * .85 * u * u);
                        o.X = v.Cx + Math.Cos(a) * r;
                        o.Y = v.Cy + Math.Sin(a) * r;
                        o.Theta = c.Theta + c.Dir * u * .7;
                        o.Scale = 1 - .94 * Smooth((u - .45) / .55);

                        if (u >= 1 || (mode == "absorb" && progress >= .995))
                        {
                            items.RemoveAt(i);
                            absorbed++;
                            next = Math.Max(next, clock + Range(3, 7));
                        }
                    }

                    continue;
                }

                o.A += dt * speed * (.009 + .025 * o.Z) * o.Dir;
                o.Theta += dt * speed * (o.Z - .5) * .14;

                if (o.Graze is GrazeData graze)
                {
                    graze.T += dt;
                    if (graze.T >= graze.Duration)
                        o.Graze = null;
                }

                var pos = Orbit(o, W, H, s, disk);
                if (o.State == "entry" && o.Entry is EntryData e)
                {
                    e.T += dt * (e.Reform ? 1 : Clamp(speed / .35, .2, 2));
                    double u = Clamp(e.T / e.Duration);
                    double f = Smooth(u);

                    if (e.Reform)
                    {
                        double dx = pos.X - v.Cx;
                        double dy = pos.Y - v.Cy;
                        double angle = Math.Atan2(dy, dx) + o.Dir * 1.7 * (1 - f);
                        double rad = Hypot(dx, dy) * f;
                        o.X = v.Cx + Math.Cos(angle) * rad;
                        o.Y = v.Cy + Math.Sin(angle) * rad;
                    }
                    else
                    {
                        o.X = e.X + (pos.X - e.X) * f;
                        o.Y = e.Y + (pos.Y - e.Y) * f;
                    }

                    if (u >= 1)
                    {
                        o.State = "drift";
                        o.Entry = null;
                    }
                }
                else
                {
                    o.X = pos.X;
                    o.Y = pos.Y;
                }

                if (normal && Hypot(o.X - v.Cx, o.Y - v.Cy) <= v.Trigger)
                    BeginCapture(o, v.Cx, v.Cy);
            }
        }

        private void Initialize(int W, int H, RockSettings s, double disk)
        {
            width = W;
            height = H;
            items.Clear();
            next = clock;
            nextGraze = clock + Range(28, 55);
            int count = RockCount(s);
            seeded = count > 0;

            for (int i = 0; i < count; i++)
                items.Add(Spawn(W, H, s, disk, initial: true));
        }

        private Rock Spawn(int W, int H, RockSettings s, double disk, bool initial = false, bool quickEntry = false)
        {
            int i = serial++;
            var o = new Rock
            {
                Id = i,
                Z = Rnd(i + 420.0),
                Rx = Rnd(i + 95.0),
                Ry = Rnd(i + 154.0),
                A = Rnd(i + 22.0) * Tau,
                Dir = i % 3 == 0 ? -1 : 1,
                Theta = Rnd(i + 290.0) * Tau,
                Sprite = i % 16
            };

            o.Size = SizeOf(o, W, H, s);
            var target = Orbit(o, W, H, s, disk);
            o.X = target.X;
            o.Y = target.Y;

            if (initial)
                return o;

            double left = target.X;
            double right = W - target.X;
            double top = target.Y;
            double bottom = H - target.Y;
            double closest = Math.Min(Math.Min(left, right), Math.Min(top, bottom));
            int side = closest == left ? 0 : closest == right ? 1 : closest == top ? 2 :
                closest == bottom ? 3 : -1;
            double margin = o.Size + 12;
            double x = side == 0 ? -margin : side == 1 ? W + margin : Clamp(target.X, 0, W);
            double y = side == 2 ? -margin : side == 3 ? H + margin : Clamp(target.Y, 0, H);
            double distance = Hypot(target.X - x, target.Y - y);

            o.State = "entry";
            o.X = x;
            o.Y = y;
            o.Entry = new EntryData
            {
                X = x,
                Y = y,
                Duration = quickEntry ? Math.Max(3, Math.Min(12, distance / 65)) :
                    Math.Max(18, distance / 8)
            };
            lastSpawn = new SpawnInfo(x, y, o.Size, W, H);
            spawned++;
            return o;
        }

        private void BeginCapture(Rock o, double cx, double cy, double? duration = null)
        {
            if (o.State == "capture")
                return;

            double dx = o.X - cx;
            double dy = o.Y - cy;
            o.State = "capture";
            o.Capture = new CaptureData
            {
                R = Math.Max(.001, Hypot(dx, dy)),
                Angle = Math.Atan2(dy, dx),
                Theta = o.Theta,
                Dir = o.Dir,
                Duration = duration ?? Range(3.5, 5.5)
            };
            o.Entry = null;
            o.Graze = null;
            captured++;
        }

        private static (double Cx, double Cy, double Trigger) Geometry(int W, int H, RockSettings s)
        {
            double user = s.RadiusRatio * H;
            return (W / 2.0, H / 2.0, Math.Max(0, double.IsFinite(user) ? user : 0));
        }

        private static double SizeOf(Rock o, int W, int H, RockSettings s)
        {
            return (3 + Math.Pow(o.Z, 2.2) * 37) *
                (.42 + Clamp(s.DebrisSize / 100.0) * 1.2) *
                Clamp(Math.Min(W, H) / 850.0, .65, 1.5);
        }

        private static (double X, double Y) Orbit(Rock o, int W, int H, RockSettings s, double disk)
        {
            double x = Math.Cos(o.A) * (W * (.28 + .20 * o.Rx));
            double y = Math.Sin(o.A) * (H * (.31 + .15 * o.Ry));
            double r = Math.Max(.001, Hypot(x, y));
            var v = Geometry(W, H, s);
            double limit = Math.Min(W, H) * .46;
            double rr = Math.Max(r, Math.Min(limit, disk * .58));
            rr = Math.Max(rr, Math.Min(v.Trigger + o.Size * .55 + 12, Math.Max(r, limit)));

            if (o.Graze is GrazeData graze)
            {
                double u = Clamp(graze.T / graze.Duration);
                double sine = Math.Sin(Math.PI * u);
                double f = sine * sine;
                rr = rr * (1 - f) + graze.Perigee * f;
            }

            return (v.Cx + x / r * rr, v.Cy + y / r * rr);
        }

        private double Random()
        {
            rng = unchecked(rng * 1664525u + 1013904223u);
            return rng / UintRange;
        }

        private double Range(double a, double b) => a + (b - a) * Random();

        // The excerpt omits rnd and stats. These implementations assume a sine hash,
        // density scaled to 32 rocks, and static motion under battery restriction.
        private static double Rnd(double n)
        {
            double value = Math.Sin(n * 127.1 + 311.7) * 43758.5453123;
            return value - Math.Floor(value);
        }

        private static int RockCount(RockSettings s)
        {
            return s.SpaceDebris
                ? (int)Math.Floor(SnapshotLimit * Math.Sqrt(Clamp(s.Stars / 10000.0)) * Clamp(s.DebrisDensity / 100.0) * (s.BatteryRestricted ? .42 : 1))
                : 0;
        }

        private static bool IsStatic(RockSettings s) => s.Static || s.BatteryRestricted;

        private static double Clamp(double value, double min = 0, double max = 1)
        {
            return Math.Min(max, Math.Max(min, value));
        }

        private static double Smooth(double value)
        {
            double u = Clamp(value);
            return u * u * (3 - 2 * u);
        }

        private static double Hypot(double x, double y)
        {
            double max = Math.Max(Math.Abs(x), Math.Abs(y));
            if (double.IsInfinity(x) || double.IsInfinity(y))
                return double.PositiveInfinity;

            if (max == 0)
                return 0;

            double a = x / max;
            double b = y / max;
            return Math.Sqrt(a * a + b * b) * max;
        }
    }
}
