using System.Text.Json;

namespace Singularity.NativeGpuVideo;

// The renderer consumes the same complete state packets as the WebView host.
// No registry changes, external services, or global input hooks are involved.
internal sealed record SceneSettings
{
    public string Style { get; init; } = "edge";
    public string Renderer { get; init; } = "video";
    public string GpuQuality { get; init; } = "1080p";
    public string Palette { get; init; } = "original";
    public string DiscStyle { get; init; } = "standard";
    public string GpuAdapter { get; init; } = "auto";
    public double Size { get; init; } = 28;
    public int Rotation { get; init; }
    public int DiscSpan { get; init; } = 100;
    public int Stars { get; init; } = 260;
    public bool OrbitStars { get; init; }
    public bool RealisticSpace { get; init; }
    public bool SpaceDebris { get; init; }
    public int SpaceDust { get; init; } = 55;
    public int DebrisDensity { get; init; } = 65;
    public int DebrisSize { get; init; } = 50;
    public int DebrisDrift { get; init; } = 35;
    public int TopSpeed { get; init; } = 100;
    public int EdgeSpeed { get; init; } = 100;
    public int TopStarSpeed { get; init; } = 100;
    public int EdgeStarSpeed { get; init; } = 100;
    public int Temperature { get; init; } = 5500;
    public int Brightness { get; init; } = 100;
    public int Glow { get; init; } = 100;
    public int Contrast { get; init; } = 100;
    public int Saturation { get; init; } = 100;
    public int HueShift { get; init; }
    public int StarBrightness { get; init; } = 100;
    public int LightSpeed { get; init; } = 100;
    public int RenderFps { get; init; } = 60;
    public bool HoleEnabled { get; init; } = true;
    public bool RenderPaused { get; init; }
    public bool BatteryRestricted { get; init; }
    public bool DynamicGravity { get; init; }
    public double GravityStrength { get; init; }
    public double GravityX { get; init; } = .5;
    public double GravityY { get; init; } = .5;
    public bool Active { get; init; }
    public bool Hold { get; init; }
    public double RadiusRatio { get; init; } = 78 / 1080d;
    public bool Vibration { get; init; } = true;
    public bool SoundEnabled { get; init; } = true;
    public int SoundVolume { get; init; } = 65;
    public string Session { get; init; } = "";
    public JsonElement Events { get; init; }
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    internal static SceneSettings Parse(string json) =>
        JsonSerializer.Deserialize<SceneSettings>(json, JsonOptions)
        ?? throw new JsonException("Missing scene settings");

    internal bool Top => Style == "top";
    internal double Angle => Top ? 0 : Rotation * Math.PI / 180d;
    internal double Span => Top ? 1 : Math.Clamp(DiscSpan, 70, 160) / 100d;

    internal double Disk(int w, int h)
    {
        double a = Angle,
            s = Span,
            r = Top ? 1 : .62,
            x = Math.Abs(Math.Cos(a)) * s + Math.Abs(Math.Sin(a)) * r,
            y = Math.Abs(Math.Sin(a)) * s + Math.Abs(Math.Cos(a)) * r;
        return Math.Max(
            1,
            Math.Min(
                w * Math.Clamp(Size, 1, 100) / 100,
                Math.Min(w * .96 / Math.Max(.01, x), h * .96 / Math.Max(.01, y))
            )
        );
    }

    internal bool Static => Renderer == "static" || BatteryRestricted && !Active && !Hold;
    internal bool Motion => HoleEnabled && OrbitStars && !BatteryRestricted && Renderer != "static";
    internal bool Paused => RenderPaused && !Active && !Hold;
    internal double StarSpeed =>
        Math.Clamp(Top ? TopStarSpeed : EdgeStarSpeed, 0, 300)
        / 100d
        * (1 + (DynamicGravity ? Math.Clamp(GravityStrength, 0, 1) * .55 : 0));
    internal int PaletteId =>
        Palette switch
        {
            "amber" => 1,
            "blue" => 2,
            "violet" => 3,
            "white" => 4,
            "red" => 5,
            "aurora" => 6,
            _ => 0,
        };
    internal int DiscStyleId =>
        DiscStyle switch
        {
            "thin" => 1,
            "turbulent" => 2,
            "photon" => 3,
            _ => 0,
        };

    internal (string File, double Rate) Video(string root)
    {
        double rate = Math.Clamp(Top ? TopSpeed : EdgeSpeed, 25, 200) / 100d;
        string tag =
            rate < .5 ? "quarter"
            : rate < .9 ? "half"
            : "smooth";
        int factor =
            tag == "quarter" ? 4
            : tag == "half" ? 2
            : 1;
        return (Path.Combine(root, (Top ? "top" : "edge") + "-" + tag + ".mp4"), rate * factor);
    }

    internal RockSettings Rocks =>
        new(
            Math.Clamp(Stars, 0, 10000),
            SpaceDebris,
            DebrisDensity,
            DebrisSize,
            DebrisDrift,
            RadiusRatio,
            BatteryRestricted,
            Static
        );

    internal static SceneSettings Benchmark(bool top, bool motion = true) =>
        new()
        {
            Style = top ? "top" : "edge",
            Size = 39.2,
            Stars = 10000,
            OrbitStars = motion,
            RealisticSpace = true,
            SpaceDebris = true,
            RadiusRatio = 220 / 1080d,
        };
}
