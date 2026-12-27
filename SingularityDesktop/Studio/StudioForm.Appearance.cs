namespace SingularityDesktop;

internal sealed partial class StudioForm
{
    void BuildAppearance(WallpaperProfile p)
    {
        Header("View appearance");
        Choose(
            "Black-hole view",
            p.Style,
            ["edge", "top"],
            v =>
            {
                ViewAppearance.Switch(p, v);
                BeginInvoke((Action)Build);
            },
            ["Edge", "Top"]
        );
        Explain(
            "Each view remembers its own appearance and size. Rendering, capture and audio settings stay shared for this display."
        );
        Slider(
            "Black hole size",
            p.Zoom,
            100,
            250,
            v => p.Zoom = v,
            "%",
            5,
            "Adjusts the size of this view only."
        );
        if (p.Style == "edge")
            Slider(
                "Edge rotation",
                p.Rotation,
                0,
                360,
                v => p.Rotation = v,
                "°",
                1,
                "Rotates the Edge view without changing Top view."
            );
        Header("Space environment");
        Number("Star count", p.Stars, 0, 10000, v => p.Stars = v, 100);
        Check("Animate stars", p.OrbitStars, v => p.OrbitStars = v);
        Check("Nebula", p.RealisticSpace, v => p.RealisticSpace = v);
        Check("Debris", p.SpaceDebris, v => p.SpaceDebris = v);
        Slider(
            "Debris density",
            p.DebrisDensity,
            0,
            100,
            v => p.DebrisDensity = v,
            "%",
            5,
            "Rock count scales with star count; zero stars removes the rocks."
        );
        Slider(
            "Debris size",
            p.DebrisSize,
            0,
            100,
            v => p.DebrisSize = v,
            "%",
            5,
            "Adjusts the apparent size of the procedurally shaded rocks."
        );
        Slider(
            "Debris drift",
            p.DebrisDrift,
            0,
            100,
            v => p.DebrisDrift = v,
            "%",
            5,
            "Slow independent rotation and orbital drift. Zero freezes it."
        );
        Slider(
            "Nebula / dust intensity",
            p.SpaceDust,
            0,
            100,
            v => p.SpaceDust = v,
            "%",
            5,
            "Faint deep-space dust scales with star count. Static and battery modes freeze the environment."
        );
        if (p.Style == "top")
        {
            Number("Top star speed (%)", p.TopStarSpeed, 0, 300, v => p.TopStarSpeed = v);
            Number("Top disc speed (%)", p.TopSpeed, 25, 200, v => p.TopSpeed = v);
        }
        else
        {
            Number("Edge star speed (%)", p.EdgeStarSpeed, 0, 300, v => p.EdgeStarSpeed = v);
            Number("Edge disc speed (%)", p.EdgeSpeed, 25, 200, v => p.EdgeSpeed = v);
        }
        fields.Controls.Add(Button("Copy appearance to other view", () =>
            {
                ViewAppearance.CopyToOther(p);
                Build();
                PreviewNow();
            }));
        Explain(
            "Copies this view's appearance and motion to the other view. Apply to keep the copy."
        );
        Header("Disc appearance — " + (p.Style == "top" ? "Top" : "Edge"));
        Choose(
            "Color style",
            p.Palette,
            WallpaperProfile.Palettes,
            v => p.Palette = v,
            ["Original", "Amber", "Ice blue", "Violet", "White", "Crimson", "Emerald aurora"]
        );
        Slider(
            "Color temperature",
            p.Temperature,
            2500,
            12000,
            v => p.Temperature = v,
            " K",
            250,
            "Shifts the disc between warmer and cooler tones."
        );
        Slider(
            "Disc brightness",
            p.Brightness,
            25,
            160,
            v => p.Brightness = v,
            "%",
            5,
            "Controls the overall light emitted by the accretion disc."
        );
        Slider(
            "Glow intensity",
            p.Glow,
            0,
            200,
            v => p.Glow = v,
            "%",
            5,
            "Controls the strength of the luminous halo around the disc."
        );
        Slider(
            "Contrast",
            p.Contrast,
            50,
            180,
            v => p.Contrast = v,
            "%",
            5,
            "Adjusts the separation between light and dark disc details."
        );
        Slider(
            "Color saturation",
            p.Saturation,
            0,
            200,
            v => p.Saturation = v,
            "%",
            5,
            "Adjusts color intensity, from grayscale to vivid."
        );
        Slider(
            "Hue shift",
            p.HueShift,
            -180,
            180,
            v => p.HueShift = v,
            "°",
            5,
            "Rotates the disc colors independently of the palette."
        );
        Slider(
            "Star brightness",
            p.StarBrightness,
            0,
            200,
            v => p.StarBrightness = v,
            "%",
            5,
            "Adjusts the visibility of the surrounding star field."
        );
        if (p.Style == "edge")
            Slider(
                "Edge disc elongation",
                p.DiscSpan,
                70,
                160,
                v => p.DiscSpan = v,
                "%",
                1,
                "Widens or narrows the Edge artwork without changing its view."
            );
        if (p.Renderer is "auto" or "procedural")
            Slider(
                "Light flow speed",
                p.LightSpeed,
                0,
                300,
                v => p.LightSpeed = v,
                "%",
                5,
                "Controls procedural accretion motion; 0% freezes the light pattern."
            );
        Choose(
            "GPU disc structure",
            p.DiscStyle,
            WallpaperProfile.DiscStyles,
            v => p.DiscStyle = v,
            ["Standard", "Thin disc", "Turbulent disc", "Photon ring"],
            p.HoleEnabled && (p.Renderer is "auto" or "procedural") && p.GpuAdapter != "cpu"
        );
        Explain(
            "Disc structure is used only by the real-time GPU engine. The original videos remain available in every color palette."
        );

        note.Text =
            "Changes preview immediately. Apply saves them; Close restores the last applied settings.";
    }
}
