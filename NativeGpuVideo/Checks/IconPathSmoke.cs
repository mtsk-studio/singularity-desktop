using System.Text.Json;

namespace Singularity.NativeGpuVideo;

internal static class IconPathSmoke
{
    internal static int Run(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        int count = 0;
        double max = 0;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            bool edge = e.GetProperty("edge").GetBoolean(),
                eject = e.GetProperty("eject").GetBoolean();
            double t = e.GetProperty("t").GetDouble();
            int j = e.GetProperty("j").GetInt32();
            var a = edge
                ? NativeIconPaths.Edge(960, 540, 200, 300, 1770, 960, t, 752.64, j, .32, 1.3, eject)
                : NativeIconPaths.Top(960, 540, 200, 300, 1770, 960, t, 752.64, j, eject);
            var b = e.GetProperty("values");
            var v = new[] { a.X, a.Y, a.Angle, a.Radius };
            for (int i = 0; i < 4; i++)
            {
                double err = Math.Abs(v[i] - b[i].GetDouble());
                max = Math.Max(max, err);
                if (!double.IsFinite(err) || err > 1e-5)
                    throw new InvalidOperationException(
                        $"Icon path mismatch edge={edge} eject={eject} t={t} j={j} field={i}: {v[i]} vs {b[i]}"
                    );
            }
            count++;
        }
        Console.WriteLine($"PASS: {count} icon trajectories match original JS; max error {max:G6}");
        return 0;
    }
}
