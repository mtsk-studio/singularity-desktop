using System;

namespace Singularity.NativeGpuVideo
{
    internal static class NativeSpaceAssets
    {
        private static readonly Lazy<uint[][]> RockAtlas = new Lazy<uint[][]>(CreateRocks);
        private static readonly Lazy<uint[]> NebulaPixels = new Lazy<uint[]>(CreateNebula);

        internal static uint[][] Rocks() => RockAtlas.Value;

        internal static uint[] Nebula() => NebulaPixels.Value;

        private static uint[][] CreateRocks()
        {
            const int size = 128;
            const double e = 0.009;
            var atlas = new uint[16][];

            for (int j = 0; j < atlas.Length; j++)
            {
                var pixels = new uint[size * size];
                var craters = new (double X, double Y, double Radius)[9];

                for (int i = 0; i < craters.Length; i++)
                {
                    int seed = j * 300 + i * 5;
                    craters[i] = (
                        RandomFraction(seed + 41) * 1.4 - 0.7,
                        RandomFraction(seed + 42) * 1.4 - 0.7,
                        0.04 + 0.23 * RandomFraction(seed + 43));
                }

                double xScale = 48 + 7 * RandomFraction(j + 233);
                double yScale = 41 + 10 * RandomFraction(j + 255);

                for (int py = 0; py < size; py++)
                {
                    for (int px = 0; px < size; px++)
                    {
                        double x = (px - 64) / xScale;
                        double y = (py - 64) / yScale;
                        double a = Math.Atan2(y, x);
                        double rr = Hypot(x, y);
                        double radius = 1 + 0.115 * Math.Sin(a * 3 + j)
                            + 0.067 * Math.Sin(a * 7 + j * 2)
                            + 0.036 * Math.Cos(a * 11 - j);

                        if (rr > radius + 0.025)
                            continue;

                        double z = Math.Sqrt(Math.Max(0.001, 1 - Math.Pow(rr / radius, 2)));
                        double dx = (RockHeight(x + e, y, j, craters)
                            - RockHeight(x - e, y, j, craters)) / (2 * e);
                        double dy = (RockHeight(x, y + e, j, craters)
                            - RockHeight(x, y - e, j, craters)) / (2 * e);

                        double nx = x / radius - dx * 0.9;
                        double ny = y / radius - dy * 0.9;
                        double nz = z;
                        double length = Hypot(nx, ny, nz);
                        nx /= length;
                        ny /= length;
                        nz /= length;

                        double sun = Math.Max(0, -nx * 0.58 - ny * 0.55 + nz * 0.60);
                        double bounce = Math.Max(0, nx * 0.25 + ny * 0.25 + nz * 0.12);
                        double grain = RockNoise(x * 27 + 40, y * 27 + 40, j);
                        double mineral = RockNoise(x * 8 + 10, y * 8 + 10, j);
                        double light = (0.12 + 0.81 * sun + 0.09 * bounce)
                            * (0.66 + 0.32 * mineral + 0.16 * grain);
                        double value = 20 + 142 * light;
                        double alpha = JsRound(255 * (1 - Smooth((rr - radius + 0.018) / 0.043)));

                        pixels[py * size + px] = PackRgba(value * 1.06, value * 0.99, value * 0.93, alpha);
                    }
                }

                atlas[j] = pixels;
            }

            return atlas;
        }

        private static double RockHeight(
            double x, double y, int rock, (double X, double Y, double Radius)[] craters)
        {
            double height = 0;
            height += (RockNoise(x * 3 + 10, y * 3 + 10, rock) - 0.5) * 0.10;
            height += (RockNoise(x * 7 + 10, y * 7 + 10, rock) - 0.5) * 0.055;
            height += (RockNoise(x * 15 + 10, y * 15 + 10, rock) - 0.5) * 0.025;
            height += (RockNoise(x * 35 + 10, y * 35 + 10, rock) - 0.5) * 0.010;

            foreach (var crater in craters)
            {
                double d = Hypot(x - crater.X, y - crater.Y) / crater.Radius;
                if (d < 1.4)
                    height += -0.045 * (1 - Smooth(d)) + 0.019 * Math.Exp(-Math.Pow((d - 0.94) * 8, 2));
            }

            return height;
        }

        private static double RockNoise(double x, double y, int rock)
        {
            double i = Math.Floor(x);
            double k = Math.Floor(y);
            double u = Smooth(x - i);
            double v = Smooth(y - k);

            return Interpolate(
                RockHash(i, k, rock), RockHash(i + 1, k, rock),
                RockHash(i, k + 1, rock), RockHash(i + 1, k + 1, rock),
                u, v);
        }

        private static double RockHash(double x, double y, int rock)
            => RandomFraction(x * 71 + y * 179 + rock * 911);

        private static uint[] CreateNebula()
        {
            const int width = 384;
            const int height = 216;
            var pixels = new uint[width * height];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    double u = (double)x / width;
                    double v = (double)y / height;
                    double a = u * 9;
                    double b = v * 6;
                    double f = 0;
                    double amplitude = 0.57;
                    double scale = 1;

                    for (int o = 0; o < 5; o++)
                    {
                        f += amplitude * NebulaNoise(a * scale, b * scale, o + 7);
                        amplitude *= 0.49;
                        scale *= 2.03;
                    }

                    double band = Math.Exp(-Math.Pow((v - 0.57 + 0.27 * Math.Sin(u * 4.9 + 1.2)) * 3.7, 2));
                    double core = 1 - Math.Exp(-Math.Pow((u - 0.5) * 4, 2) - Math.Pow((v - 0.5) * 4, 2));
                    double m = Clamp((f - 0.30) * 2.3) * band * core;

                    pixels[y * width + x] = PackRgba(52 + 54 * f, 52 + 42 * f, 87 + 63 * f, JsRound(164 * m));
                }
            }

            return pixels;
        }

        private static double NebulaNoise(double x, double y, int octave)
        {
            double a = Math.Floor(x);
            double b = Math.Floor(y);
            double u = Smooth(x - a);
            double v = Smooth(y - b);

            return Interpolate(
                NebulaHash(a, b, octave), NebulaHash(a + 1, b, octave),
                NebulaHash(a, b + 1, octave), NebulaHash(a + 1, b + 1, octave),
                u, v);
        }

        private static double NebulaHash(double i, double j, int octave)
            => RandomFraction(i * 217 + j * 379 + octave * 101);

        private static double Interpolate(
            double topLeft, double topRight, double bottomLeft, double bottomRight, double u, double v)
        {
            return (topLeft * (1 - u) + topRight * u) * (1 - v)
                + (bottomLeft * (1 - u) + bottomRight * u) * v;
        }

        private static double Clamp(double x) => Math.Max(0, Math.Min(1, x));

        private static double Smooth(double x)
        {
            x = Clamp(x);
            return x * x * (3 - 2 * x);
        }

        private static double RandomFraction(double i)
        {
            double x = Math.Sin(i * 127.1 + 311.7) * 43758.5453123;
            return x - Math.Floor(x);
        }

        private static double Hypot(double x, double y, double z = 0)
        {
            double max = Math.Max(Math.Max(Math.Abs(x), Math.Abs(y)), Math.Abs(z));
            if (max == 0)
                return 0;

            x /= max;
            y /= max;
            z /= max;

            double first = x * x;
            double second = y * y;
            double sum = first + second;
            double compensation = (sum - first) - second;
            return Math.Sqrt(sum + (z * z - compensation)) * max;
        }

        private static double JsRound(double value)
        {
            double floor = Math.Floor(value);
            return value - floor < 0.5 ? floor : floor + 1;
        }

        // Straight-alpha RGBA, with red in the least significant byte.
        private static uint PackRgba(double r, double g, double b, double a)
        {
            return ToUint8Clamped(r)
                | (ToUint8Clamped(g) << 8)
                | (ToUint8Clamped(b) << 16)
                | (ToUint8Clamped(a) << 24);
        }

        private static uint ToUint8Clamped(double value)
        {
            if (double.IsNaN(value) || value <= 0)
                return 0;
            if (value >= 255)
                return 255;

            return (uint)Math.Round(value, MidpointRounding.ToEven);
        }
    }
}
