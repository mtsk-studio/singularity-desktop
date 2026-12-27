using System.Text.Json;

namespace Singularity.NativeGpuVideo;

internal static class RockFieldSmoke
{
    internal static int Run(string path)
    {
        using var reference = JsonDocument.Parse(File.ReadAllText(path));
        var expected = reference.RootElement;
        var field = new NativeRockField(18731);
        var s = new RockSettings(10000, true, 65, 50, 35, 220 / 1080d, false, false);
        const int w = 1920,
            h = 1080;
        const double disk = 752.64;
        var states = new List<string>();
        field.Advance(w, h, s, disk, 0);
        states.Add(field.Snapshot());
        for (int i = 0; i < 1200; i++)
            field.Advance(w, h, s, disk, .05);
        states.Add(field.Snapshot());
        var previous = field.Snapshot();
        for (int i = 0; i < 240; i++)
            field.Advance(w, h, s, disk, .05, "absorb", (i + 1) / 240d);
        states.Add(field.Snapshot());
        field.Reform(w, h, s, disk, previous);
        field.RestorePath(w, h, s, disk, 4.2, false);
        states.Add(field.Snapshot());
        field.RestorePath(w, h, s, disk, 6.4, true);
        states.Add(field.Snapshot());
        if (!field.Restore(previous, w, h))
            throw new InvalidOperationException("Restore failed");
        states.Add(field.Snapshot());
        for (int i = 0; i < states.Count; i++)
        {
            using var native = JsonDocument.Parse(states[i]);
            Compare(expected[i], native.RootElement, "checkpoint " + i);
            Console.WriteLine(
                $"PASS: rock simulation checkpoint {i} ({native.RootElement.GetProperty("items").GetArrayLength()} rocks)"
            );
        }
        return 0;
    }

    static void Compare(JsonElement a, JsonElement b, string path)
    {
        if (a.ValueKind != b.ValueKind)
            throw new InvalidOperationException(
                path + ": different kinds " + a.ValueKind + " / " + b.ValueKind
            );
        switch (a.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var p in a.EnumerateObject())
                {
                    if (!b.TryGetProperty(p.Name, out var v))
                        throw new InvalidOperationException(path + "." + p.Name + " missing");
                    Compare(p.Value, v, path + "." + p.Name);
                }
                break;
            case JsonValueKind.Array:
                if (a.GetArrayLength() != b.GetArrayLength())
                    throw new InvalidOperationException(path + ": different count");
                for (int i = 0; i < a.GetArrayLength(); i++)
                    Compare(a[i], b[i], path + "[" + i + "]");
                break;
            case JsonValueKind.Number:
                if (
                    Math.Abs(a.GetDouble() - b.GetDouble())
                    > 1e-6 * Math.Max(1, Math.Abs(a.GetDouble()))
                )
                    throw new InvalidOperationException(path + ": " + a + " != " + b);
                break;
            default:
                if (a.GetRawText() != b.GetRawText())
                    throw new InvalidOperationException(path + ": " + a + " != " + b);
                break;
        }
    }
}
