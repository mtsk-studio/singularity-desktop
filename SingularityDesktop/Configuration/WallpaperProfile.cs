using System.Text.Json;

namespace SingularityDesktop;

// Profile is deliberately a data-only allowlist. Sharing a preset cannot grant startup,
// hotkeys, shell modification, recycling or any other permission.
internal sealed class WallpaperProfile : IViewAppearance
{
    public ViewAppearance? OtherViewAppearance { get; set; }
    public int Zoom { get; set; } = 100;
    public int Rotation { get; set; }
    public int Stars { get; set; } = 260;
    public string Style { get; set; } = "edge";
    public int Radius { get; set; } = 78;
    public double CaptureX { get; set; } = Config.EdgeAlignX;
    public double CaptureY { get; set; } = Config.EdgeAlignY;
    public bool OrbitStars { get; set; }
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
    public bool WhiteEffect { get; set; }
    public bool Vibration { get; set; } = true;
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

    // Secondary capture is explicit and non-destructive by design.
    public bool CaptureEnabled { get; set; }
    public CaptureMode Mode { get; set; } = CaptureMode.Eject;
    public bool SoundEnabled { get; set; } = true;
    public int SoundVolume { get; set; } = 65;
    public bool IconSoundEnabled { get; set; } = true;
    public int IconSoundVolume { get; set; } = 65;
    public bool Enabled { get; set; }
    public static string[] Palettes =>
        ["original", "amber", "blue", "violet", "white", "red", "aurora"];
    public static string[] DiscStyles => ["standard", "thin", "turbulent", "photon"];
    public static string[] Renderers => ["video", "static", "procedural", "auto"];
    public static string[] Qualities => ["720p", "1080p", "1440p", "4k", "8k", "16k"];
    public static string[] QualityLabels =>
        [
            "720p (1280 x 720)",
            "1080p (1920 x 1080)",
            "2K / 1440p (2560 x 1440)",
            "4K (3840 x 2160)",
            "8K (7680 x 4320)",
            "16K (15360 x 8640)",
        ];

    public static string NormalizeQuality(string? q) =>
        q switch
        {
            "720p" or "1080p" or "1440p" or "4k" or "8k" or "16k" => q,
            "ultra" or "max" => "1440p",
            _ => "1080p",
        };

    internal static bool IsLegacyCrimson(
        string palette,
        int temperature,
        int brightness,
        int glow,
        int contrast,
        int saturation,
        int hueShift,
        string discStyle,
        int starBrightness,
        int discSpan
    ) =>
        palette == "red"
        && temperature == 4000
        && brightness == 125
        && glow == 125
        && contrast == 125
        && saturation == 145
        && hueShift == 0
        && discStyle == "turbulent"
        && starBrightness == 65
        && discSpan == 110;

    internal void UpgradeCrimson()
    {
        if (
            IsLegacyCrimson(
                Palette,
                Temperature,
                Brightness,
                Glow,
                Contrast,
                Saturation,
                HueShift,
                DiscStyle,
                StarBrightness,
                DiscSpan
            )
        )
        {
            Brightness = 112;
            Glow = 95;
            Contrast = 110;
            Saturation = 108;
            DiscStyle = "standard";
        }
    }

    public void Normalize()
    {
        Zoom = Math.Clamp(Zoom, 100, 250);
        Rotation = Math.Clamp(Rotation, 0, 360);
        Stars = Math.Clamp(Stars, 0, 10000);
        DebrisDensity = Math.Clamp(DebrisDensity, 0, 100);
        DebrisSize = Math.Clamp(DebrisSize, 0, 100);
        DebrisDrift = Math.Clamp(DebrisDrift, 0, 100);
        SpaceDust = Math.Clamp(SpaceDust, 0, 100);
        Style = Style == "top" ? "top" : "edge";
        Radius = Math.Clamp(Radius, 35, 500);
        CaptureX = double.IsFinite(CaptureX) ? Math.Clamp(CaptureX, 0, 1) : .5;
        CaptureY = double.IsFinite(CaptureY) ? Math.Clamp(CaptureY, 0, 1) : .5;
        TopSpeed = Math.Clamp(TopSpeed, 25, 200);
        EdgeSpeed = Math.Clamp(EdgeSpeed, 25, 200);
        TopStarSpeed = Math.Clamp(TopStarSpeed, 0, 300);
        EdgeStarSpeed = Math.Clamp(EdgeStarSpeed, 0, 300);
        Palette = Palettes.Contains(Palette) ? Palette : "original";
        Temperature = Math.Clamp(Temperature, 2500, 12000);
        Brightness = Math.Clamp(Brightness, 25, 160);
        Glow = Math.Clamp(Glow, 0, 200);
        DiscStyle = DiscStyles.Contains(DiscStyle) ? DiscStyle : "standard";
        Renderer = Renderers.Contains(Renderer) ? Renderer : "video";
        Quality = NormalizeQuality(Quality);
        GpuAdapter = GraphicsAdapters.Normalize(GpuAdapter);
        if (GpuAdapter == "cpu" && Renderer is "auto" or "procedural")
            Renderer = "video";
        DynamicGravity = true;
        PauseFullscreen = true;
        DiscSpan = Math.Clamp(DiscSpan, 70, 160);
        LightSpeed = Math.Clamp(LightSpeed, 0, 300);
        IconSoundVolume = Math.Clamp(IconSoundVolume, 0, 100);
        Contrast = Math.Clamp(Contrast, 50, 180);
        Saturation = Math.Clamp(Saturation, 0, 200);
        HueShift = Math.Clamp(HueShift, -180, 180);
        StarBrightness = Math.Clamp(StarBrightness, 0, 200);
        Fps = DisplayRefresh.Normalize(Fps);
        Mode = Mode is CaptureMode.VisualOnly or CaptureMode.Eject or CaptureMode.Random
            ? Mode
            : CaptureMode.VisualOnly;
        SoundVolume = Math.Clamp(SoundVolume, 0, 100);
        ViewAppearance.NormalizeOther(this);
    }

    public static WallpaperProfile From(Config c) =>
        new()
        {
            OtherViewAppearance = c.OtherViewAppearance is null
                ? null
                : c.OtherViewAppearance with
                { },
            Zoom = c.Zoom,
            Rotation = c.Rotation,
            Stars = c.Stars,
            Style = c.Style,
            Radius = c.Radius,
            CaptureX = c.CaptureX,
            CaptureY = c.CaptureY,
            OrbitStars = c.OrbitStars,
            RealisticSpace = c.RealisticSpace,
            SpaceDebris = c.SpaceDebris,
            DebrisDensity = c.DebrisDensity,
            DebrisSize = c.DebrisSize,
            DebrisDrift = c.DebrisDrift,
            SpaceDust = c.SpaceDust,
            TopSpeed = c.TopSpeed,
            EdgeSpeed = c.EdgeSpeed,
            TopStarSpeed = c.TopStarSpeed,
            EdgeStarSpeed = c.EdgeStarSpeed,
            WhiteEffect = c.WhiteEffect,
            Vibration = c.Vibration,
            Palette = c.Palette,
            Temperature = c.Temperature,
            Brightness = c.Brightness,
            Glow = c.Glow,
            DiscStyle = c.DiscStyle,
            Renderer = c.Renderer,
            Quality = c.Quality,
            GpuAdapter = c.GpuAdapter,
            DiscSpan = c.DiscSpan,
            LightSpeed = c.LightSpeed,
            Contrast = c.Contrast,
            Saturation = c.Saturation,
            HueShift = c.HueShift,
            StarBrightness = c.StarBrightness,
            DynamicGravity = true,
            HoleEnabled = c.HoleEnabled,
            Fps = c.Fps,
            PauseFullscreen = c.PauseFullscreen,
            BatterySaver = c.BatterySaver,
            CaptureEnabled = c.CaptureEnabled,
            Mode = c.Mode,
            SoundEnabled = c.SoundEnabled,
            SoundVolume = c.SoundVolume,
            IconSoundEnabled = c.IconSoundEnabled,
            IconSoundVolume = c.IconSoundVolume,
            Enabled = true,
        };

    public void Apply(Config c, bool capture = false)
    {
        Normalize();
        c.OtherViewAppearance = OtherViewAppearance is null ? null : OtherViewAppearance with { };
        c.Zoom = Zoom;
        c.Rotation = Rotation;
        c.Stars = Stars;
        c.Style = Style;
        c.Radius = Radius;
        c.CaptureX = CaptureX;
        c.CaptureY = CaptureY;
        c.OrbitStars = OrbitStars;
        c.RealisticSpace = RealisticSpace;
        c.SpaceDebris = SpaceDebris;
        c.DebrisDensity = DebrisDensity;
        c.DebrisSize = DebrisSize;
        c.DebrisDrift = DebrisDrift;
        c.SpaceDust = SpaceDust;
        c.TopSpeed = TopSpeed;
        c.EdgeSpeed = EdgeSpeed;
        c.TopStarSpeed = TopStarSpeed;
        c.EdgeStarSpeed = EdgeStarSpeed;
        c.WhiteEffect = WhiteEffect;
        c.Vibration = Vibration;
        c.Palette = Palette;
        c.Temperature = Temperature;
        c.Brightness = Brightness;
        c.Glow = Glow;
        c.DiscStyle = DiscStyle;
        c.Renderer = Renderer;
        c.Quality = Quality;
        c.GpuAdapter = GpuAdapter;
        c.DiscSpan = DiscSpan;
        c.LightSpeed = LightSpeed;
        c.Contrast = Contrast;
        c.Saturation = Saturation;
        c.HueShift = HueShift;
        c.StarBrightness = StarBrightness;
        c.DynamicGravity = true;
        c.HoleEnabled = HoleEnabled;
        c.Fps = Fps;
        c.PauseFullscreen = PauseFullscreen;
        c.BatterySaver = BatterySaver;
        c.SoundEnabled = SoundEnabled;
        c.SoundVolume = SoundVolume;
        c.IconSoundEnabled = IconSoundEnabled;
        c.IconSoundVolume = IconSoundVolume;
        if (capture)
        {
            c.CaptureEnabled = CaptureEnabled;
            c.Mode = Mode;
        }
    }

    internal static bool Equivalent(WallpaperProfile a, WallpaperProfile b) =>
        JsonSerializer.Serialize(a) == JsonSerializer.Serialize(b);

    public Config ToConfig()
    {
        var c = new Config();
        Apply(c, true);
        c.DevourEnabled = false;
        return c;
    }
}

internal static class Presets
{
    const int Schema = 2;
    const int MaxBytes = 64 * 1024;

    record Envelope(int Version, string Name, WallpaperProfile Profile);

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        MaxDepth = 12,
        PropertyNameCaseInsensitive = true,
    };
    public static string DirectoryPath => Path.Combine(Program.DataRoot, "Presets");

    public static void Save(string path, string name, WallpaperProfile profile)
    {
        var safe = JsonSerializer.Deserialize<WallpaperProfile>(
            JsonSerializer.Serialize(profile, Json),
            Json
        ) ?? new();
        safe.Normalize();
        safe.GpuAdapter = "auto";
        safe.Enabled = false;
        safe.CaptureEnabled = false;
        safe.Mode = CaptureMode.VisualOnly;
        var raw = JsonSerializer.Serialize(
            new Envelope(Schema, name[..Math.Min(name.Length, 100)], safe),
            Json
        );
        File.WriteAllText(path + ".tmp", raw);
        File.Move(path + ".tmp", path, true);
    }

    public static WallpaperProfile Load(string path) => Load(path, null);

    public static WallpaperProfile Load(string path, WallpaperProfile? selectedView)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxBytes)
            throw new InvalidDataException("Preset exceeds 64 KiB.");
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 12 });
        if (
            document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("Version", out var version)
            || version.GetInt32() is not (1 or Schema)
        )
            throw new InvalidDataException("Unsupported preset format.");
        var value = document.RootElement.Deserialize<Envelope>(Json)
            ?? throw new InvalidDataException("Invalid preset.");
        var p = value.Profile ?? throw new InvalidDataException("Preset profile missing.");
        p.Normalize();
        // Imported profiles cannot activate capture or recycle. Local settings keep their consent.
        p.GpuAdapter = "auto";
        p.CaptureEnabled = false;
        p.Enabled = false;
        if (version.GetInt32() == 1 && selectedView != null)
        {
            var target = JsonSerializer.Deserialize<WallpaperProfile>(
                JsonSerializer.Serialize(selectedView, Json),
                Json
            )!;
            ViewAppearance.Read(p).Write(target);
            int speed = p.Style == "top" ? p.TopSpeed : p.EdgeSpeed,
                starSpeed = p.Style == "top" ? p.TopStarSpeed : p.EdgeStarSpeed;
            if (target.Style == "top")
            {
                target.TopSpeed = speed;
                target.TopStarSpeed = starSpeed;
            }
            else
            {
                target.EdgeSpeed = speed;
                target.EdgeStarSpeed = starSpeed;
            }
            target.Normalize();
            return target;
        }
        return p;
    }
}
