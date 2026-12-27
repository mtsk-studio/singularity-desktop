namespace SingularityDesktop;

// The active view remains in the existing flat fields. The other view is a
// value snapshot, never a reference into the active editor or preview baseline.
internal interface IViewAppearance
{
    string Style { get; set; }
    ViewAppearance? OtherViewAppearance { get; set; }
    int Zoom { get; set; }
    int Rotation { get; set; }
    int Stars { get; set; }
    bool OrbitStars { get; set; }
    bool RealisticSpace { get; set; }
    bool SpaceDebris { get; set; }
    int DebrisDensity { get; set; }
    int DebrisSize { get; set; }
    int DebrisDrift { get; set; }
    int SpaceDust { get; set; }
    string Palette { get; set; }
    int Temperature { get; set; }
    int Brightness { get; set; }
    int Glow { get; set; }
    string DiscStyle { get; set; }
    int DiscSpan { get; set; }
    int LightSpeed { get; set; }
    int Contrast { get; set; }
    int Saturation { get; set; }
    int HueShift { get; set; }
    int StarBrightness { get; set; }
}

internal sealed record ViewAppearance
{
    public int Zoom { get; set; } = 100;
    public int Rotation { get; set; } = 0;
    public int Stars { get; set; } = 260;
    public bool OrbitStars { get; set; } = false;
    public bool RealisticSpace { get; set; } = false;
    public bool SpaceDebris { get; set; } = false;
    public int DebrisDensity { get; set; } = 65;
    public int DebrisSize { get; set; } = 50;
    public int DebrisDrift { get; set; } = 35;
    public int SpaceDust { get; set; } = 55;
    public string Palette { get; set; } = "original";
    public int Temperature { get; set; } = 5500;
    public int Brightness { get; set; } = 100;
    public int Glow { get; set; } = 100;
    public string DiscStyle { get; set; } = "standard";
    public int DiscSpan { get; set; } = 100;
    public int LightSpeed { get; set; } = 100;
    public int Contrast { get; set; } = 100;
    public int Saturation { get; set; } = 100;
    public int HueShift { get; set; } = 0;
    public int StarBrightness { get; set; } = 100;

    internal static ViewAppearance Read(IViewAppearance p) =>
        new()
        {
            Zoom = p.Zoom,
            Rotation = p.Rotation,
            Stars = p.Stars,
            OrbitStars = p.OrbitStars,
            RealisticSpace = p.RealisticSpace,
            SpaceDebris = p.SpaceDebris,
            DebrisDensity = p.DebrisDensity,
            DebrisSize = p.DebrisSize,
            DebrisDrift = p.DebrisDrift,
            SpaceDust = p.SpaceDust,
            Palette = p.Palette,
            Temperature = p.Temperature,
            Brightness = p.Brightness,
            Glow = p.Glow,
            DiscStyle = p.DiscStyle,
            DiscSpan = p.DiscSpan,
            LightSpeed = p.LightSpeed,
            Contrast = p.Contrast,
            Saturation = p.Saturation,
            HueShift = p.HueShift,
            StarBrightness = p.StarBrightness,
        };

    internal void Write(IViewAppearance p)
    {
        p.Zoom = Zoom;
        p.Rotation = Rotation;
        p.Stars = Stars;
        p.OrbitStars = OrbitStars;
        p.RealisticSpace = RealisticSpace;
        p.SpaceDebris = SpaceDebris;
        p.DebrisDensity = DebrisDensity;
        p.DebrisSize = DebrisSize;
        p.DebrisDrift = DebrisDrift;
        p.SpaceDust = SpaceDust;
        p.Palette = Palette;
        p.Temperature = Temperature;
        p.Brightness = Brightness;
        p.Glow = Glow;
        p.DiscStyle = DiscStyle;
        p.DiscSpan = DiscSpan;
        p.LightSpeed = LightSpeed;
        p.Contrast = Contrast;
        p.Saturation = Saturation;
        p.HueShift = HueShift;
        p.StarBrightness = StarBrightness;
    }

    internal ViewAppearance Clean() =>
        this with
        {
            Zoom = Math.Clamp(Zoom, 100, 250),
            Rotation = Math.Clamp(Rotation, 0, 360),
            Stars = Math.Clamp(Stars, 0, 10000),
            DebrisDensity = Math.Clamp(DebrisDensity, 0, 100),
            DebrisSize = Math.Clamp(DebrisSize, 0, 100),
            DebrisDrift = Math.Clamp(DebrisDrift, 0, 100),
            SpaceDust = Math.Clamp(SpaceDust, 0, 100),
            Palette = WallpaperProfile.Palettes.Contains(Palette) ? Palette : "original",
            Temperature = Math.Clamp(Temperature, 2500, 12000),
            Brightness = Math.Clamp(Brightness, 25, 160),
            Glow = Math.Clamp(Glow, 0, 200),
            DiscStyle = WallpaperProfile.DiscStyles.Contains(DiscStyle) ? DiscStyle : "standard",
            DiscSpan = Math.Clamp(DiscSpan, 70, 160),
            LightSpeed = Math.Clamp(LightSpeed, 0, 300),
            Contrast = Math.Clamp(Contrast, 50, 180),
            Saturation = Math.Clamp(Saturation, 0, 200),
            HueShift = Math.Clamp(HueShift, -180, 180),
            StarBrightness = Math.Clamp(StarBrightness, 0, 200),
        };

    internal static void Switch(IViewAppearance p, string view)
    {
        view = view == "top" ? "top" : "edge";
        if (p.Style == view)
            return;
        var outgoing = Read(p).Clean();
        var incoming = (p.OtherViewAppearance ?? new ViewAppearance()).Clean();
        incoming.Write(p);
        p.OtherViewAppearance = outgoing;
        p.Style = view;
    }

    internal static void CopyToOther(WallpaperProfile p)
    {
        p.OtherViewAppearance = Read(p).Clean();
        if (p.Style == "top")
        {
            p.EdgeSpeed = p.TopSpeed;
            p.EdgeStarSpeed = p.TopStarSpeed;
        }
        else
        {
            p.TopSpeed = p.EdgeSpeed;
            p.TopStarSpeed = p.EdgeStarSpeed;
        }
    }

    internal static void NormalizeOther(IViewAppearance p, bool legacy = false)
    {
        p.OtherViewAppearance = (legacy ? Read(p) : p.OtherViewAppearance ?? Read(p)).Clean();
    }
}
