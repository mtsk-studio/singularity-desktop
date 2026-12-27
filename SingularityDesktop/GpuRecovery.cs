using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SingularityDesktop;

internal static class GpuRecovery
{
    internal sealed record Marker(string Device, string Renderer, string Quality);

    static string Folder => Path.Combine(Program.DataRoot, "GraphicsRecovery");

    static string PathFor(string device) =>
        Path.Combine(
            Folder,
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(device))) + ".json"
        );

    internal static string? LowerQuality(string quality)
    {
        var tiers = WallpaperProfile.Qualities;
        int i = Array.IndexOf(tiers, WallpaperProfile.NormalizeQuality(quality));
        return i > 0 ? tiers[i - 1] : null;
    }

    internal static (string Renderer, string Quality) RecoveryTarget(
        string renderer,
        string quality
    )
    {
        var lower = LowerQuality(quality);
        return renderer is "auto" or "procedural" && lower != null
            ? (renderer, lower)
            : ("video", "1080p");
    }

    internal static void Set(string device, string renderer, string quality)
    {
        if (renderer is not ("procedural" or "auto"))
        {
            Clear(device);
            return;
        }
        Directory.CreateDirectory(Folder);
        var p = PathFor(device);
        File.WriteAllText(
            p + ".tmp",
            JsonSerializer.Serialize(new Marker(device, renderer, quality))
        );
        File.Move(p + ".tmp", p, true);
    }

    internal static void Clear(string device)
    {
        var p = PathFor(device);
        if (File.Exists(p))
            File.Delete(p);
    }

    internal static void Restore(Config c)
    {
        if (!Directory.Exists(Folder))
            return;
        bool changed = false;
        var consumed = new List<string>();
        var messages = new List<string>();
        foreach (var p in Directory.GetFiles(Folder, "*.json"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(p));
                var m =
                    doc.RootElement.ValueKind == JsonValueKind.String
                        ? new Marker(doc.RootElement.GetString() ?? "", "", "")
                        : doc.RootElement.Deserialize<Marker>();
                if (m == null || string.IsNullOrEmpty(m.Device))
                    continue;
                bool primary = m.Device == Screen.PrimaryScreen?.DeviceName;
                var profile = primary ? null : c.DisplayProfiles.GetValueOrDefault(m.Device);
                string renderer = primary ? c.Renderer : profile?.Renderer ?? "",
                    quality = primary ? c.Quality : profile?.Quality ?? "";
                // A crash in an unapplied preview must not downgrade a different saved configuration.
                if (
                    renderer is "auto" or "procedural"
                    && (m.Quality == "" || m.Quality == quality && m.Renderer == renderer)
                )
                {
                    var next =
                        m.Quality == "" ? ("video", "1080p") : RecoveryTarget(renderer, quality);
                    if (primary)
                    {
                        c.Renderer = next.Item1;
                        c.Quality = next.Item2;
                    }
                    else if (profile != null)
                    {
                        profile.Renderer = next.Item1;
                        profile.Quality = next.Item2;
                    }
                    changed = true;
                    messages.Add(
                        "Graphics safety: unclean GPU session "
                            + m.Device
                            + " -> "
                            + next.Item1
                            + " / "
                            + next.Item2
                            + "."
                    );
                }
                consumed.Add(p);
            }
            catch { }
        }
        if (changed)
        {
            c.Save();
            try
            {
                File.AppendAllLines(Path.Combine(Program.DataRoot, "activity.log"), messages);
            }
            catch { }
        }
        foreach (var p in consumed)
            try
            {
                File.Delete(p);
            }
            catch { }
    }
}
