using System.Text.Json;

namespace SingularityDesktop;

internal static class PersonalPresets
{
    internal const int Count = 3;

    internal static string PathFor(int slot)
    {
        if (slot < 1 || slot > Count)
            throw new ArgumentOutOfRangeException(nameof(slot));
        return Path.Combine(Presets.DirectoryPath, "personal-" + slot + ".json");
    }

    internal static string? Name(int slot)
    {
        var p = PathFor(slot);
        if (!File.Exists(p))
            return null;
        try
        {
            using var d = JsonDocument.Parse(File.ReadAllText(p));
            return d.RootElement.GetProperty("Name").GetString() ?? "Preset " + slot;
        }
        catch
        {
            return "Preset " + slot + " (invalid)";
        }
    }

    internal static void Save(int slot, string name, WallpaperProfile p)
    {
        name = name.Trim();
        if (name.Length is < 1 or > 60)
            throw new ArgumentException("Enter a name of 1 to 60 characters.");
        Directory.CreateDirectory(Presets.DirectoryPath);
        Presets.Save(PathFor(slot), name, p);
    }

    internal static WallpaperProfile Load(int slot) => Presets.Load(PathFor(slot));

    internal static void Rename(int slot, string name) => Save(slot, name, Load(slot));

    internal static void Delete(int slot) => File.Delete(PathFor(slot));
}
