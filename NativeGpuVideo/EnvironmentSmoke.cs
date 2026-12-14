using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using static Vortice.Direct3D11.D3D11;

namespace Singularity.NativeGpuVideo;

// Isolated production passes. No Explorer attachment, activation or user settings.
internal static class EnvironmentSmoke
{
    internal static int Run(
        string shaderRoot,
        string assetRoot,
        string? output,
        Stream? frames = null
    )
    {
        const int w = 1280,
            h = 720;
        D3D11CreateDevice(
                IntPtr.Zero,
                DriverType.Hardware,
                DeviceCreationFlags.BgraSupport,
                new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 },
                out ID3D11Device device,
                out _,
                out ID3D11DeviceContext ctx
            )
            .CheckError();
        using (device)
        using (ctx)
        using (
            var surface = device.CreateTexture2D(
                new Texture2DDescription(Format.B8G8R8A8_UNorm, w, h, 1, 1, BindFlags.RenderTarget)
            )
        )
        using (var target = device.CreateRenderTargetView(surface))
        using (var gravity = new NativeGravityLayer(device, ctx, shaderRoot))
        using (var scene = new SceneCompositor(device, ctx, assetRoot, shaderRoot, w, h, false))
        {
            if (output != null)
                Directory.CreateDirectory(output);
            double time = 0;
            if (frames != null)
            {
                // Deterministic review footage goes to a raw BGRA pipe, never to
                // disk as individual frames. The production renderer has no readback.
                using var staging = device.CreateTexture2D(
                    new Texture2DDescription(
                        Format.B8G8R8A8_UNorm,
                        w,
                        h,
                        1,
                        1,
                        BindFlags.None,
                        ResourceUsage.Staging,
                        CpuAccessFlags.Read
                    )
                );
                var buffer = new byte[w * h * 4];
                var basic = SceneSettings.Benchmark(false) with
                {
                    Renderer = "procedural",
                    Size = 52,
                    Stars = 4400,
                    SpaceDust = 65,
                };
                var shots = new[]
                {
                    basic,
                    basic with
                    {
                        Style = "top",
                    },
                    basic with
                    {
                        Palette = "blue",
                        Temperature = 9000,
                        Stars = 1900,
                        SpaceDebris = false,
                        OrbitStars = false,
                        SpaceDust = 38,
                        Brightness = 110,
                        Glow = 75,
                        Contrast = 135,
                        Saturation = 82,
                        StarBrightness = 115,
                        DiscStyle = "thin",
                    },
                    basic with
                    {
                        Palette = "red",
                        Temperature = 4000,
                        Stars = 2200,
                        SpaceDebris = false,
                        OrbitStars = false,
                        SpaceDust = 68,
                        Brightness = 112,
                        Glow = 95,
                        Contrast = 110,
                        Saturation = 108,
                        StarBrightness = 65,
                        DiscSpan = 110,
                    },
                    basic with
                    {
                        Style = "top",
                        Palette = "violet",
                        Temperature = 7200,
                        Stars = 2400,
                        DebrisDensity = 70,
                        DebrisSize = 55,
                        DebrisDrift = 28,
                    },
                    basic with
                    {
                        Palette = "aurora",
                        Rotation = 351,
                    },
                };
                foreach (var shot in shots)
                {
                    scene.Apply(shot);
                    for (int frame = 0; frame < 90; frame++)
                    {
                        time += 1d / 30;
                        scene.Draw(target, time, gravity.Render(shot, time));
                        ctx.CopyResource(staging, surface);
                        ctx.Map(
                                staging,
                                0,
                                MapMode.Read,
                                Vortice.Direct3D11.MapFlags.None,
                                out var mapped
                            )
                            .CheckError();
                        try
                        {
                            for (int y = 0; y < h; y++)
                                System.Runtime.InteropServices.Marshal.Copy(
                                    IntPtr.Add(mapped.DataPointer, (int)(y * mapped.RowPitch)),
                                    buffer,
                                    y * w * 4,
                                    w * 4
                                );
                        }
                        finally
                        {
                            ctx.Unmap(staging, 0);
                        }
                        frames.Write(buffer);
                    }
                }
                ctx.ClearState();
                return 0;
            }
            byte[] Draw(SceneSettings s, string? name = null, bool hidden = false)
            {
                time += .12;
                scene.Apply(s);
                scene.SetHidden(hidden);
                scene.Draw(
                    target,
                    time,
                    s.Renderer == "procedural" && s.HoleEnabled && !hidden
                        ? gravity.Render(s, time)
                        : null
                );
                var png = NativeGpuReadback.Png(device, ctx, surface);
                if (output != null && name != null)
                    File.WriteAllBytes(Path.Combine(output, name + ".png"), png);
                using var stream = new MemoryStream(png);
                using var frame = new Bitmap(stream);
                // These strips are outside the disc and orbital mask even after rotation.
                var edges = new byte[2 * 140 * h];
                int index = 0;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < 280; x++)
                {
                    var pixel = frame.GetPixel(x < 140 ? x : w - 280 + x, y);
                    edges[index++] = Math.Max(pixel.R, Math.Max(pixel.G, pixel.B));
                }
                return edges;
            }
            foreach (bool top in new[] { false, true })
            {
                var view = top ? "Top" : "Edge";
                var s = SceneSettings.Benchmark(top) with
                {
                    Renderer = "procedural",
                    Size = 52,
                    Rotation = 351,
                    SpaceDust = 72,
                };
                var stars = s with { RealisticSpace = false, SpaceDebris = false };
                var before = Draw(stars);
                if (before.Count(x => x > 28) < 800)
                    throw new Exception("Distant stars missing on " + view);
                Draw(s, view);
                var rock = Draw(stars with { SpaceDebris = true, DebrisDensity = 100 });
                if (rock.SequenceEqual(before))
                    throw new Exception("Missing debris");
                var dust = Draw(stars with { RealisticSpace = true });
                if (dust.SequenceEqual(before))
                    throw new Exception("Missing dust");
                Draw(s with { RenderPaused = true });
                Draw(s, null, true);
                scene.RestoreEnvironment();
                Draw(s with { HoleEnabled = false });
                Draw(s with { Stars = 0 });
                var after = Draw(stars);
                if (!before.SequenceEqual(after))
                    throw new Exception("Outer stars changed on restore: " + view);
                foreach (var palette in new[] { "blue", "red", "violet", "aurora" })
                    Draw(
                        s with
                        {
                            Palette = palette,
                            Temperature = palette == "blue" ? 9000 : 5500,
                        },
                        view + "-" + palette
                    );
                // Inspect the actual composited poster, including the separable
                // glow passes. Keep the disc and the surrounding sky independent.
                var media = stars with
                {
                    Renderer = "video",
                    Stars = 0,
                    OrbitStars = false,
                    Rotation = 0,
                    Glow = 100,
                };
                scene.Apply(media);
                scene.ShowPoster();
                Draw(media, view + "-base");
                var normal = NativeGpuReadback.Png(device, ctx, surface);
                Draw(media with { Glow = 200 }, view + "-glow");
                var glowing = NativeGpuReadback.Png(device, ctx, surface);
                if (glowing.SequenceEqual(normal))
                    throw new Exception("Missing media glow for " + view);
                scene.Draw(target, time);
                if (!NativeGpuReadback.Png(device, ctx, surface).SequenceEqual(glowing))
                    throw new Exception("Repeated presentation changed cached glow for " + view);
                scene.VideoFrameChanged();
                scene.Draw(target, time);
                if (!NativeGpuReadback.Png(device, ctx, surface).SequenceEqual(glowing))
                    throw new Exception("Recomputed glow differs for " + view);
                Draw(media);
                if (!NativeGpuReadback.Png(device, ctx, surface).SequenceEqual(normal))
                    throw new Exception("Media did not return to baseline for " + view);
                Console.WriteLine(
                    $"PASS {view}: stable distant stars after pause, hide, zero stars and restore. Debris and nebula independently visible."
                );
            }
            ctx.ClearState();
        }
        return 0;
    }
}
