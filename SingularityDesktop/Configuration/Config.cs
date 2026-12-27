using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

enum CaptureMode
{
    VisualOnly,
    Eject,
    Recycle,
    Random,
}

sealed class Config : IViewAppearance
{
    public const int BaseSize = 28;
    public const int CurrentVersion = 24;
    public int Version { get; set; } = CurrentVersion;
    public string PrimaryDevice { get; set; } = "";
    public ViewAppearance? OtherViewAppearance { get; set; } = new();
    public string Palette { get; set; } = "original";
    public int Temperature { get; set; } = 5500;
    public int Brightness { get; set; } = 100;
    public int Glow { get; set; } = 100;
    public string DiscStyle { get; set; } = "standard";
    public string Renderer { get; set; } = "video";
    public string Quality { get; set; } = "1080p";
    public string GpuAdapter { get; set; } = "auto";
    public int DiscSpan { get; set; } = 100;
    public int LightSpeed { get; set; } = 100;
    public int Contrast { get; set; } = 100;
    public int Saturation { get; set; } = 100;
    public int HueShift { get; set; } = 0;
    public int StarBrightness { get; set; } = 100;
    public bool DynamicGravity { get; set; } = true;
    public int Fps { get; set; } = 0;
    public bool HoleEnabled { get; set; } = true;
    public bool PauseFullscreen { get; set; } = true;
    public bool BatterySaver { get; set; } = true;
    public Dictionary<string, WallpaperProfile> DisplayProfiles { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
    public int RecycleArtworkSize { get; set; } = 101;
    public int RecycleArtworkOffset { get; set; } = 13;
    public int RecycleArtworkRotation { get; set; } = 348;
    public bool BlackHoleRecycleIcon { get; set; } = true;
    public bool StartAtSignIn { get; set; } = false;
    public int Zoom { get; set; } = 100;
    public int Radius { get; set; } = 78;
    public const double EdgeAlignX = .5,
        EdgeAlignY = .5;
    public const double TopAlignX = .5,
        TopAlignY = .5;
    public double CaptureX { get; set; } = EdgeAlignX;
    public double CaptureY { get; set; } = EdgeAlignY;
    public string Style { get; set; } = "edge";

    public bool DockLeft { get; set; } = false;
    public int Stars { get; set; } = 260;
    public int Rotation { get; set; } = 0;
    public bool WhiteEffect { get; set; } = false;
    public int Animation { get; set; } = 2;
    public bool DevourEnabled { get; set; } = false;
    public int DevourSpeed { get; set; } = 100;
    public int DevourBlast { get; set; } = 1;

    public static int NormalizeDevourSpeed(int value) =>
        Math.Clamp((int)Math.Round(Math.Clamp(value, 50, 200) / 25.0) * 25, 50, 200);

    public bool WindowCloseEnabled { get; set; } = false;
    public int WindowCloseSpeed { get; set; } = 125;
    public int MaximizedCloseSpeed { get; set; } = 150;
    public int WindowCloseCurveVersion { get; set; } = 1;
    public bool WindowCloseSoundEnabled { get; set; } = true;
    public int WindowCloseSoundVolume { get; set; } = 65;
    public bool Vibration { get; set; } = true;
    public bool SoundEnabled { get; set; } = true;
    public int SoundVolume { get; set; } = 65;
    public bool IconSoundEnabled { get; set; } = true;
    public int IconSoundVolume { get; set; } = 65;
    public bool OrbitStars { get; set; } = false;
    public bool RealisticSpace { get; set; } = false;
    public bool SpaceDebris { get; set; } = false;
    public int DebrisDensity { get; set; } = 65;
    public int DebrisSize { get; set; } = 50;
    public int DebrisDrift { get; set; } = 35;
    public int SpaceDust { get; set; } = 55;
    public int TopSpeed { get; set; } = 100;
    public int EdgeSpeed { get; set; } = 100;
    public int TopStarSpeed { get; set; } = 100;
    public int EdgeStarSpeed { get; set; } = 100;
    public uint DevourModifier { get; set; } = 2;
    public int DevourKey { get; set; } = 0x44;
    public int ShutdownDevourSeconds { get; set; } = 8;
    public DevourMode DevourBehavior { get; set; } = DevourMode.Classic;
    public Dictionary<DevourMode, DevourBinding> DevourModeBindings { get; set; } =
        DevourModes.DefaultBindings();
    public int PlaybackSpeed => Style == "top" ? TopSpeed : EdgeSpeed;

    public static bool ValidShortcut(uint m, int k) =>
        (m is 1 or 2 or 4 or 8)
        && !(m == 8 && k == 0x4C)
        && !(m == 1 && k is 0x09 or 0x73)
        && ShortcutKeys.Allowed(k);

    public static string ModifierName(uint m) =>
        m switch
        {
            1 => "Alt",
            2 => "Ctrl",
            4 => "Shift",
            8 => "Win",
            _ => "Ctrl",
        };

    public string ShortcutName =>
        ModifierName(DevourModifier) + "+" + ShortcutKeys.Label(DevourKey);
    public CaptureMode Mode { get; set; } = CaptureMode.Eject;
    public bool CaptureEnabled { get; set; } = false;
    public double Size => BaseSize * Zoom / 100.0;

    public int EffectiveRadius(int width) => Math.Clamp(Radius, 35, 500);

    public void Align()
    {
        CaptureX = CaptureY = .5;
    }

    public void RestoreDefaults()
    {
        var defaults = new Config { PrimaryDevice = PrimaryDevice };
        foreach (
            var p in typeof(Config).GetProperties(
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
            )
        )
            if (p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0)
                p.SetValue(this, p.GetValue(defaults));
    }

    public static string FileName => Path.Combine(Program.DataRoot, "settings.json");

    public static Config Normalize(Config c)
    {
        if (c.Version < 12)
            c.RecycleArtworkSize = 50;
        if (c.Version < 14)
        {
            c.IconSoundEnabled = c.SoundEnabled;
            c.IconSoundVolume = c.SoundVolume;
            foreach (var p in (c.DisplayProfiles ?? new()).Values)
                if (p != null)
                {
                    p.IconSoundEnabled = p.SoundEnabled;
                    p.IconSoundVolume = p.SoundVolume;
                }
        }
        if (c.Version < 15)
        {
            if (
                WallpaperProfile.IsLegacyCrimson(
                    c.Palette,
                    c.Temperature,
                    c.Brightness,
                    c.Glow,
                    c.Contrast,
                    c.Saturation,
                    c.HueShift,
                    c.DiscStyle,
                    c.StarBrightness,
                    c.DiscSpan
                )
            )
            {
                c.Brightness = 112;
                c.Glow = 95;
                c.Contrast = 110;
                c.Saturation = 108;
                c.DiscStyle = "standard";
            }
            foreach (var p in (c.DisplayProfiles ?? new()).Values)
                p?.UpgradeCrimson();
        }
        bool retiredLegacyMode = !Enum.IsDefined(c.DevourBehavior);
        bool legacyShortcuts = c.Version < 21;
        bool legacyViews = c.Version < 16;
        bool legacyCenter = c.Version < 19;
        if (legacyCenter)
        {
            c.Align();
            foreach (var p in (c.DisplayProfiles ?? new()).Values)
                if (p != null)
                    p.CaptureX = p.CaptureY = .5;
        }
        if (c.Version < 19)
        {
            if (c.WindowCloseSpeed == 50)
                c.WindowCloseSpeed = 125;
            if (c.MaximizedCloseSpeed == 100)
                c.MaximizedCloseSpeed = 150;
        }
        if (c.Version > CurrentVersion)
            throw new InvalidDataException("This configuration was created by a newer version.");
        c.Version = CurrentVersion;
        c.Palette = WallpaperProfile.Palettes.Contains(c.Palette) ? c.Palette : "original";
        c.Temperature = Math.Clamp(c.Temperature, 2500, 12000);
        c.Brightness = Math.Clamp(c.Brightness, 25, 160);
        c.Glow = Math.Clamp(c.Glow, 0, 200);
        c.DiscStyle = WallpaperProfile.DiscStyles.Contains(c.DiscStyle) ? c.DiscStyle : "standard";
        c.Renderer = WallpaperProfile.Renderers.Contains(c.Renderer) ? c.Renderer : "video";
        c.Quality = WallpaperProfile.NormalizeQuality(c.Quality);
        c.GpuAdapter = GraphicsAdapters.Normalize(c.GpuAdapter);
        if (c.GpuAdapter == "cpu" && c.Renderer is "auto" or "procedural")
            c.Renderer = "video";
        c.DynamicGravity = true;
        c.PauseFullscreen = true;
        c.DiscSpan = Math.Clamp(c.DiscSpan, 70, 160);
        c.LightSpeed = Math.Clamp(c.LightSpeed, 0, 300);
        c.Contrast = Math.Clamp(c.Contrast, 50, 180);
        c.Saturation = Math.Clamp(c.Saturation, 0, 200);
        c.HueShift = Math.Clamp(c.HueShift, -180, 180);
        c.StarBrightness = Math.Clamp(c.StarBrightness, 0, 200);
        c.Fps = DisplayRefresh.Normalize(c.Fps);
        c.DisplayProfiles = (c.DisplayProfiles ?? new())
            .Where(x => !string.IsNullOrEmpty(x.Key) && x.Key.Length < 128 && x.Value != null)
            .Take(16)
            .GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                x => x.Key,
                x =>
                {
                    var profile = x.First().Value;
                    profile.Normalize();
                    return profile;
                },
                StringComparer.OrdinalIgnoreCase
            );
        c.RecycleArtworkSize = Math.Clamp(c.RecycleArtworkSize, 0, 150);
        c.RecycleArtworkOffset = Math.Clamp(c.RecycleArtworkOffset, -100, 100);
        c.RecycleArtworkRotation = Math.Clamp(c.RecycleArtworkRotation, 0, 360);
        c.IconSoundVolume = Math.Clamp(c.IconSoundVolume, 0, 100);
        c.TopStarSpeed = Math.Clamp(c.TopStarSpeed, 0, 300);
        c.EdgeStarSpeed = Math.Clamp(c.EdgeStarSpeed, 0, 300);
        c.TopSpeed = Math.Clamp(c.TopSpeed, 25, 200);
        c.EdgeSpeed = Math.Clamp(c.EdgeSpeed, 25, 200);
        if (!ValidShortcut(c.DevourModifier, c.DevourKey))
        {
            c.DevourModifier = 2;
            c.DevourKey = 0x44;
        }
        c.Zoom = Math.Clamp(c.Zoom, 100, 250);
        c.Radius = Math.Clamp(c.Radius, 35, 500);
        c.Stars = Math.Clamp(c.Stars, 0, 10000);
        c.DebrisDensity = Math.Clamp(c.DebrisDensity, 0, 100);
        c.DebrisSize = Math.Clamp(c.DebrisSize, 0, 100);
        c.DebrisDrift = Math.Clamp(c.DebrisDrift, 0, 100);
        c.SpaceDust = Math.Clamp(c.SpaceDust, 0, 100);
        c.Rotation = Math.Clamp(c.Rotation, 0, 360);
        c.Animation = 2;
        if (c.WindowCloseCurveVersion < 1)
        {
            if (c.WindowCloseSpeed == 100)
                c.WindowCloseSpeed = 50;
            c.WindowCloseCurveVersion = 1;
        }
        c.DevourBlast = c.DevourBlast == 2 ? 2 : 1;
        c.DevourSpeed = NormalizeDevourSpeed(c.DevourSpeed);
        c.DevourBehavior = DevourMode.Classic;
        c.ShutdownDevourSeconds = ShutdownDevour.Duration(c.ShutdownDevourSeconds);
        c.DevourModeBindings = DevourModes.Normalize(c.DevourModeBindings);
        if (
            legacyShortcuts
            && !retiredLegacyMode
            && !c.DevourModeBindings.ContainsKey(c.DevourBehavior)
            && !c.DevourModeBindings.Values.Contains(
                new DevourBinding(c.DevourModifier, c.DevourKey)
            )
        )
            c.DevourModeBindings[c.DevourBehavior] = new(c.DevourModifier, c.DevourKey);
        c.WindowCloseSpeed = Math.Clamp(c.WindowCloseSpeed, 1, 200);
        c.MaximizedCloseSpeed = Math.Clamp(c.MaximizedCloseSpeed, 35, 200);
        c.WindowCloseSoundVolume = Math.Clamp(c.WindowCloseSoundVolume, 0, 100);
        c.SoundVolume = Math.Clamp(c.SoundVolume, 0, 100);
        c.CaptureX = double.IsFinite(c.CaptureX) ? Math.Clamp(c.CaptureX, 0, 1) : EdgeAlignX;
        c.CaptureY = double.IsFinite(c.CaptureY) ? Math.Clamp(c.CaptureY, 0, 1) : EdgeAlignY;
        c.Style = c.Style == "top" ? "top" : "edge";
        if (!Enum.IsDefined(c.Mode))
            c.Mode = CaptureMode.Eject;
        ViewAppearance.NormalizeOther(c, legacyViews);
        return c;
    }

    public static Config Load()
    {
        var c = LoadSettings(FileName);
        c.BindPrimary(Screen.PrimaryScreen?.DeviceName ?? "");
        GpuRecovery.Restore(c);
        return c;
    }

    internal static Config LoadSettings(string fileName)
    {
        Config c;
        if (!File.Exists(fileName))
            c = ReadLastGood(fileName) ?? new();
        else
        {
            var raw = File.ReadAllText(fileName);
            try
            {
                using var doc = JsonDocument.Parse(raw);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    throw new JsonException("Settings must be an object.");
                if (
                    doc.RootElement.TryGetProperty("Version", out var v)
                    && v.TryGetInt32(out int version)
                    && version > CurrentVersion
                )
                    throw new NotSupportedException(
                        "Settings belong to a newer version. Install that version; your settings have not been changed."
                    );
                // Remove retired enum names before deserializing older settings. Preserve every unrelated property.
                if (
                    doc.RootElement.TryGetProperty("DevourModeBindings", out var bindings)
                        && bindings.ValueKind == JsonValueKind.Object
                    || doc.RootElement.TryGetProperty("DevourBehavior", out _)
                )
                {
                    var node = System.Text.Json.Nodes.JsonNode.Parse(raw)!.AsObject();
                    if (node["DevourModeBindings"] is System.Text.Json.Nodes.JsonObject modes)
                    {
                        foreach (var key in modes.Select(p => p.Key).ToArray())
                            if (
                                key.Equals("Lock", StringComparison.OrdinalIgnoreCase)
                                || key == "1"
                                || key.Equals("Sleep", StringComparison.OrdinalIgnoreCase)
                                || key.Equals("DisplayOff", StringComparison.OrdinalIgnoreCase)
                                || key == "2"
                                || key == "3"
                            )
                                modes.Remove(key);
                    }
                    if (node["DevourBehavior"] is System.Text.Json.Nodes.JsonValue oldMode)
                    {
                        if (oldMode.ToString().Equals("Lock", StringComparison.OrdinalIgnoreCase))
                            node["DevourBehavior"] = 1;
                        else if (
                            oldMode.ToString().Equals("Sleep", StringComparison.OrdinalIgnoreCase)
                        )
                            node["DevourBehavior"] = 2;
                        else if (
                            oldMode
                                .ToString()
                                .Equals("DisplayOff", StringComparison.OrdinalIgnoreCase)
                        )
                            node["DevourBehavior"] = 3;
                    }
                    raw = node.ToJsonString();
                }
                c = JsonSerializer.Deserialize<Config>(raw)
                    ?? throw new JsonException("Empty settings.");
                if (c.Version < 21 && !doc.RootElement.TryGetProperty("DevourModeBindings", out _))
                    c.DevourModeBindings = new();
                if (!doc.RootElement.TryGetProperty("OtherViewAppearance", out _))
                    c.Version = Math.Min(c.Version, 15);
                if (c.Version < CurrentVersion)
                {
                    var backup = fileName + ".before-v" + CurrentVersion;
                    if (!File.Exists(backup))
                        File.Copy(fileName, backup);
                }
                c = Normalize(c);
            }
            catch (JsonException)
            {
                // Do not silently destroy corrupt data or grant integrations.
                var backup = fileName + ".corrupt-" + Guid.NewGuid().ToString("N");
                File.Copy(fileName, backup);
                c = new() { BlackHoleRecycleIcon = false };
                var recovered = false;
                var previous = ReadLastGood(fileName);
                if (previous != null)
                {
                    c = previous;
                    recovered = true;
                }
                File.AppendAllText(
                    Path.Combine(Path.GetDirectoryName(fileName)!, "activity.log"),
                    "Invalid settings preserved at "
                        + Path.GetFileName(backup)
                        + (
                            recovered
                                ? "; recovered last good settings."
                                : "; safe defaults loaded."
                        )
                        + Environment.NewLine
                );
            }
        }
        return c;
    }

    internal bool BindPrimary(string device)
    {
        if (
            string.IsNullOrWhiteSpace(device)
            || string.Equals(device, PrimaryDevice, StringComparison.OrdinalIgnoreCase)
        )
            return false;
        if (string.IsNullOrWhiteSpace(PrimaryDevice))
        {
            PrimaryDevice = device;
            return false;
        }
        var previous = WallpaperProfile.From(this);
        previous.Enabled = false;
        previous.CaptureEnabled = false;
        if (previous.Mode == CaptureMode.Recycle)
            previous.Mode = CaptureMode.VisualOnly;
        DisplayProfiles[PrimaryDevice] = previous;
        if (!DisplayProfiles.Remove(device, out var next))
            next = new WallpaperProfile();
        var audio = (SoundEnabled, SoundVolume, IconSoundEnabled, IconSoundVolume);
        next.Apply(this, true);
        (SoundEnabled, SoundVolume, IconSoundEnabled, IconSoundVolume) = audio;
        PrimaryDevice = device;
        return true;
    }

    static Config? ReadLastGood(string fileName)
    {
        var path = fileName + ".last-good";
        if (!File.Exists(path))
            return null;
        try
        {
            var previous = JsonSerializer.Deserialize<Config>(File.ReadAllText(path));
            if (previous == null)
                return null;
            if (previous.Version > CurrentVersion)
                throw new NotSupportedException(
                    "Settings backup belongs to a newer version. Install that version; your settings have not been changed."
                );
            return Normalize(previous);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal Config? PreviewBaseline;

    internal Config Snapshot() =>
        JsonSerializer.Deserialize<Config>(JsonSerializer.SerializeToUtf8Bytes(this))!;

    static readonly JsonSerializerOptions SettingsOptions = new() { WriteIndented = true };

    internal static void SaveSnapshot(Config value)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, SettingsOptions);
        // Replace the primary and then the recovery copy atomically. If the second write
        // fails, autosave retries; a valid primary or prior backup remains available.
        WriteSettingsCopy(FileName, bytes);
        WriteSettingsCopy(FileName + ".last-good", bytes);
    }

    static void WriteSettingsCopy(string path, byte[] bytes)
    {
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
            return;
        var tmp = path + ".tmp";
        using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(true);
        }
        if (File.Exists(path))
            File.Replace(tmp, path, null, true);
        else
            File.Move(tmp, path);
    }

    public void Save() => SaveSnapshot(PreviewBaseline ?? this);

    internal void CommitPreview()
    {
        var candidate = Snapshot();
        SaveSnapshot(candidate);
        PreviewBaseline = candidate;
    }
}
