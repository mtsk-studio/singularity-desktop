namespace SingularityDesktop;

internal sealed partial class StudioForm
{
    void Build()
    {
        if (rebuilding || IsDisposed)
            return;
        rebuilding = true;
        fields.SuspendLayout();
        try
        {
            foreach (Control child in fields.Controls.Cast<Control>().ToArray())
                child.Dispose();
            fields.Controls.Clear();
            engineLabel = null;
            qualityStatus = null;
            qualityBox = null;
            var p = current;
            bool primary = display.SelectedIndex == 0;
            if (tabs.SelectedIndex == 0)
                BuildAppearance(p);
            else if (tabs.SelectedIndex == 1)
                BuildEngine(p);
            else if (tabs.SelectedIndex == 2)
                BuildDisplay(p, primary);
            else
                BuildPresets(p, primary);
        }
        finally
        {
            Theme.Apply(fields);
            FitRows();
            fields.ResumeLayout(true);
            rebuilding = false;
        }
    }

    void BuildEngine(WallpaperProfile p)
    {
        Header("Rendering engine");
        engineLabel = new Label
        {
            MaximumSize = new Size(585, 0),
            AutoSize = true,
            ForeColor = Color.FromArgb(240, 217, 177),
        };
        fields.Controls.Add(engineLabel);
        qualityStatus = new Label
        {
            MaximumSize = new Size(585, 0),
            AutoSize = true,
            ForeColor = Color.Silver,
        };
        fields.Controls.Add(qualityStatus);
        RefreshEngine();
        Choose(
            "Renderer",
            p.Renderer,
            WallpaperProfile.Renderers,
            v =>
            {
                p.Renderer = v;
                if (p.GpuAdapter == "cpu" && v is "auto" or "procedural")
                    p.GpuAdapter = "auto";
                BeginInvoke((Action)Build);
            },
            [
                "Video (lightweight)",
                "Static image (minimum load)",
                "Real-time GPU",
                "Auto (hardware + adaptive)",
            ]
        );
        var adapterKeys = new[] { "auto", "cpu", "distributed" }
            .Concat(adapters.Select(a => a.Key))
            .ToArray();
        var adapterLabels = new[]
        {
            "Automatic (Windows)",
            "CPU / software (Video or Static)",
            "Distribute GPUs across displays",
        }
            .Concat(adapters.Select(a => a.Label))
            .ToArray();
        if (!adapterKeys.Contains(p.GpuAdapter))
        {
            p.GpuAdapter = "auto";
        }
        Choose(
            "Graphics adapter",
            p.GpuAdapter,
            adapterKeys,
            v =>
            {
                p.GpuAdapter = v;
                if (v == "cpu" && p.Renderer is "auto" or "procedural")
                    p.Renderer = "video";
                BeginInvoke((Action)Build);
            },
            adapterLabels
        );
        Explain(
            "Select a GPU per display, or distribute across detected GPUs. With one display, distribution uses the adapter with the most dedicated memory. One frame uses one GPU. CPU mode uses software Video or Static."
        );
        Choose(
            "GPU quality",
            p.Quality,
            WallpaperProfile.Qualities,
            v => p.Quality = v,
            WallpaperProfile.QualityLabels,
            p.HoleEnabled && (p.Renderer is "auto" or "procedural") && p.GpuAdapter != "cpu"
        );
        Explain(
            "Choose the highest quality to try. Singularity tests the live frame rate and selects the best smooth setting up to that limit. If 720p is too slow, it switches to video. The disc renders in a square texture without changing your display resolution."
        );
        int hz = DisplayRefresh.Hz(displays[display.SelectedIndex].Key);
        var rates = DisplayRefresh.Options(hz);
        var selectedFps = p.Fps == 0 ? 0 : Math.Min(p.Fps, hz);
        if (selectedFps > 0 && !rates.Contains(selectedFps))
            rates = rates.Append(selectedFps).Order().ToArray();
        Choose(
            "Frame limit",
            selectedFps.ToString(),
            new[] { "0" }.Concat(rates.Select(n => n.ToString())).ToArray(),
            v => p.Fps = int.Parse(v),
            new[] { "Recommended (automatic)" }.Concat(rates.Select(n => n + " FPS")).ToArray()
        );
        Explain(
            "Detected refresh rate: "
                + hz
                + " Hz. Recommended balances graphics load and responsiveness; the selected cap never exceeds the display refresh rate."
        );
        Explain(
            "Rendering pauses automatically when opaque windows fully cover the display; visible gaps keep rendering active."
        );
        Check("Battery saver (20% or lower, or Windows low battery)", p.BatterySaver, v =>
            p.BatterySaver = v
        );
        fields.Controls.Add(Button("Preview optimized profile", () =>
            {
                Optimize(
                    p,
                    adapters,
                    Screen
                        .AllScreens.FirstOrDefault(x =>
                            x.DeviceName == displays[display.SelectedIndex].Key
                        )
                        ?.Bounds.Size
                        ?? Screen.PrimaryScreen!.Bounds.Size
                );
                Build();
                PreviewNow();
            }));
        Explain(
            "Chooses a hardware-aware renderer, adapter, frame limit and quality ceiling; the GPU then measures sustainable resolution. Your appearance remains unchanged."
        );
        Explain(
            "Video mode preserves the original animations; static mode uses a matching poster. GPU tiers affect the procedural disc only. The frame limit governs generated effects, not the native source video frame rate. The GPU engine checks hardware support and reduces quality or falls back under load. Very high tiers can stress the GPU; Windows-level driver hangs cannot be guaranteed recoverable. A failed trial is reverted to safe settings."
        );
        note.Text =
            "Video or Static is recommended on integrated or low-memory graphics. The optimized profile selects a hardware-aware starting point. Actual quality depends on measured frame time.";
    }

    void BuildDisplay(WallpaperProfile p, bool primary)
    {
        Header(primary ? "Primary display" : "Secondary display");
        Check("Show black hole on this display", p.HoleEnabled, v =>
        {
            p.HoleEnabled = v;
            BeginInvoke((Action)Build);
        });
        Explain(
            "Turn off the black hole to retain only this display?s stars, nebula and debris. Capture and Devour are unavailable on an environment-only display."
        );
        if (!primary)
        {
            Check("Enable wallpaper on this display", p.Enabled, v => p.Enabled = v);
            Check("Enable icon capture on this display", p.CaptureEnabled, v =>
                p.CaptureEnabled = v
            );
            fields.Controls[fields.Controls.Count - 1].Enabled = p.HoleEnabled;
            Choose(
                "Capture action",
                p.Mode.ToString(),
                ["VisualOnly", "Eject", "Random"],
                v => p.Mode = Enum.Parse<CaptureMode>(v),
                ["Visual only", "Eject", "Random"]
            );
            Number("Capture radius (px)", p.Radius, 35, 500, v => p.Radius = v);
            Number("Capture center X (%)", (int)Math.Round(p.CaptureX * 100), 0, 100, v =>
                p.CaptureX = v / 100.0
            );
            Number("Capture center Y (%)", (int)Math.Round(p.CaptureY * 100), 0, 100, v =>
                p.CaptureY = v / 100.0
            );
            Check("White capture effects", p.WhiteEffect, v => p.WhiteEffect = v);
            Check("Black-hole vibration", p.Vibration, v => p.Vibration = v);
            Explain(
                "Icon interaction sounds are controlled globally from the sidebar Sound section."
            );
        }
        else
        {
            Header("Primary capture geometry");
            Number("Capture radius (px)", p.Radius, 35, 500, v => p.Radius = v);
            Number("Capture center X (%)", (int)Math.Round(p.CaptureX * 100), 0, 100, v =>
                p.CaptureX = v / 100.0
            );
            Number("Capture center Y (%)", (int)Math.Round(p.CaptureY * 100), 0, 100, v =>
                p.CaptureY = v / 100.0
            );
            Check("White capture effects", p.WhiteEffect, v => p.WhiteEffect = v);
            Check("Black-hole vibration", p.Vibration, v => p.Vibration = v);
            Explain(
                "Primary capture permission and capture action remain in the sidebar, including its explicit confirmation for recycling files."
            );
        }
        fields.Controls.Add(Button("Auto Align", () =>
            {
                p.CaptureX = p.CaptureY = .5;
                Build();
                PreviewNow();
            }));
        Explain(
            "Each enabled monitor owns its own renderer, capture circle and destinations. Secondary capture is opt-in and never recycles files. Displays that are not enabled retain their Windows wallpaper."
        );
        note.Text =
            "Connected displays: "
            + displays.Count
            + ". Display layout changes are reconciled automatically when idle.";
    }

    void BuildPresets(WallpaperProfile p, bool primary)
    {
        Header("Built-in visual presets");
        Explain(
            "Applies to the current "
                + (p.Style == "top" ? "Top" : "Edge")
                + " view only. Switch views in Appearance."
        );
        fields.Controls.Add(Button("Golden Horizon", () =>
            {
                BuiltIn(p, "gold");
                Build();
                PreviewNow();
            }));
        Explain("Warm amber, rich disc detail and a softly illuminated star field.");
        fields.Controls.Add(Button("Glacial Void", () =>
            {
                BuiltIn(p, "ice");
                Build();
                PreviewNow();
            }));
        Explain("Cool blue-white disc, restrained bloom and crisp contrast.");
        fields.Controls.Add(Button("Crimson Nebula", () =>
            {
                BuiltIn(p, "crimson");
                Build();
                PreviewNow();
            }));
        Explain("Deep crimson emission, a steady dark center and subtle Edge elongation.");
        fields.Controls.Add(Button("Emerald Aurora", () =>
            {
                BuiltIn(p, "aurora");
                Build();
                PreviewNow();
            }));
        Explain("Emerald disc, violet and green nebula, and orbiting stars.");
        fields.Controls.Add(Button("Violet Debris Belt", () =>
            {
                BuiltIn(p, "cosmic");
                Build();
                PreviewNow();
            }));
        Explain("Violet disc, rich nebula, drifting rocks and animated stars.");
        fields.Controls.Add(Button("Obsidian", () =>
            {
                BuiltIn(p, "obsidian");
                Build();
                PreviewNow();
            }));
        Explain("High-contrast monochrome black hole, sparse stars and restrained glow.");
        fields.Controls.Add(Button("Event Horizon (inspired)", () =>
            {
                ViewAppearance.Switch(p, "top");
                BuiltIn(p, "eht");
                Build();
                PreviewNow();
            }));
        Explain(
            "A warm, soft ring inspired by radio-telescope black-hole imagery. Artistic interpretation, not an actual telescope observation."
        );
        PersonalRows(p, primary);
        Header("Share and restore configurations");
        Explain(
            "Presets contain both views, audio, performance and geometry. Built-in presets and older single-view files modify only the active view; new exports contain both. They cannot enable startup, change shell icons, register a shortcut or authorize destructive capture."
        );
        fields.Controls.Add(Button("Export display profile (both views)", () =>
            {
                Directory.CreateDirectory(Presets.DirectoryPath);
                using var d = new SaveFileDialog
                {
                    Filter = "Singularity preset (*.json)|*.json",
                    InitialDirectory = Presets.DirectoryPath,
                    FileName = "Singularity-preset.json",
                    DefaultExt = "json",
                    AddExtension = true,
                };
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    Presets.Save(d.FileName, Path.GetFileNameWithoutExtension(d.FileName), p);
                    note.Text = "Preset saved: " + Path.GetFileName(d.FileName);
                }
            }));
        fields.Controls.Add(Button("Import preset / profile JSON", () =>
            {
                Directory.CreateDirectory(Presets.DirectoryPath);
                using var d = new OpenFileDialog
                {
                    Filter = "Singularity preset (*.json)|*.json",
                    InitialDirectory = Presets.DirectoryPath,
                    CheckFileExists = true,
                    Multiselect = false,
                };
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    var loaded = Presets.Load(d.FileName, p);
                    loaded.GpuAdapter = p.GpuAdapter;
                    loaded.Enabled = p.Enabled;
                    loaded.CaptureEnabled = p.CaptureEnabled;
                    loaded.Mode = p.Mode;
                    var key = displays[display.SelectedIndex].Key;
                    profiles[key] = loaded;
                    if (!primary)
                        secondary[key] = loaded;
                    current = loaded;
                    Build();
                    PreviewNow();
                }
            }));
        note.Text =
            "Export the JSON file to share a profile. Imported settings are validated and clamped before use.";
    }
}
