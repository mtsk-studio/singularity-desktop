using System.Text.Json;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using static Vortice.Direct3D11.D3D11;

namespace Singularity.NativeGpuVideo;

internal static class CinematicSmoke
{
    internal static int Run(string shaders)
    {
        const int w = 960,
            h = 540;
        string assets = Path.Combine(
            Directory.GetParent(shaders)!.Parent!.FullName,
            "SingularityDesktop",
            "WebWallpaper"
        );
        D3D11CreateDevice(
                IntPtr.Zero,
                DriverType.Hardware,
                DeviceCreationFlags.BgraSupport,
                new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 },
                out ID3D11Device dev,
                out FeatureLevel level,
                out ID3D11DeviceContext ctx
            )
            .CheckError();
        using (dev)
        using (ctx)
        {
            using var screenshot = new Bitmap(
                w,
                h,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb
            );
            using (var g = Graphics.FromImage(screenshot))
            {
                g.Clear(Color.FromArgb(20, 30, 50));
                for (int i = 0; i < 8; i++)
                    g.FillRectangle(
                        i % 2 == 0 ? Brushes.SteelBlue : Brushes.Orange,
                        40 + i * 100,
                        70 + i * 30,
                        100,
                        100
                    );
            }
            var state = SceneSettings.Benchmark(false, false) with { Stars = 10000 };
            var field = new NativeRockField();
            field.Advance(w, h, state.Rocks, state.Disk(w, h), 0);
            using var fieldJson = JsonDocument.Parse(field.Snapshot());
            var rockPacket = JsonSerializer.SerializeToElement(
                new
                {
                    field = fieldJson.RootElement,
                    settings = state with
                    {
                        Events = JsonSerializer.SerializeToElement(Array.Empty<object>()),
                    },
                }
            );
            var windows = JsonSerializer.SerializeToElement(Array.Empty<object>());
            using var targetTex = dev.CreateTexture2D(
                new Texture2DDescription(Format.B8G8R8A8_UNorm, w, h, 1, 1, BindFlags.RenderTarget)
            );
            using var target = dev.CreateRenderTargetView(targetTex);
            var cfg = new NativeCinematicTimeline.Settings(100, 1, 8000, 3000)
            {
                Style = "edge",
                SizePercent = 39.2,
            };
            foreach (bool shutdown in new[] { false, true })
            {
                cfg.Shutdown = shutdown;
                using var scene = new NativeCinematicScene(
                    dev,
                    ctx,
                    assets,
                    shaders,
                    screenshot,
                    state,
                    cfg,
                    JsonSerializer.SerializeToElement(new { kind = "static" }),
                    rockPacket,
                    windows,
                    false
                );
                scene.WarmRupture();
                byte[]? previous = null;
                foreach (
                    var (phase, t) in shutdown
                        ? new[]
                        {
                            ("absorb", 0d),
                            ("absorb", 4d),
                            ("absorb", 8d),
                            ("void", .65),
                            ("shutdown-final", 2.6),
                            ("shutdown-final", 3.2),
                            ("shutdown-final", 6.4),
                        }
                        : new[]
                        {
                            ("absorb", 0d),
                            ("absorb", 6d),
                            ("absorb", 12d),
                            ("void", 2.2),
                            ("restore", 2.6),
                            ("restore", 4d),
                            ("restore", 10d),
                            ("restore", 19.3),
                            ("restore", 20d),
                        }
                )
                {
                    var sample = scene.Draw(target, phase, t, t);
                    byte[] png = NativeGpuReadback.Png(dev, ctx, targetTex);
                    using var stream = new MemoryStream(png);
                    using var b = new Bitmap(stream);
                    int lit = 0;
                    for (int y = 0; y < h; y += 3)
                    for (int x = 0; x < w; x += 3)
                    {
                        var c = b.GetPixel(x, y);
                        if (c.R > 3 || c.G > 3 || c.B > 3)
                            lit++;
                    }
                    Console.WriteLine(
                        $"Cinematic {shutdown} {phase} {t:F2}: {lit} lit sample pixels"
                    );
                    if (phase == "shutdown-final" && t == 6.4)
                    {
                        if (lit != 0 || !sample.ShutdownFinished)
                            throw new InvalidOperationException("Shutdown not fully black");
                    }
                    else if (lit < 20)
                        throw new InvalidOperationException("Unexpected black cinematic output");
                    if (
                        previous != null
                        && phase != "void"
                        && !shutdown
                        && t < 19.3
                        && previous.AsSpan().SequenceEqual(png)
                    )
                        throw new InvalidOperationException("Cinematic state did not change");
                    previous = png;
                }
                if (!shutdown && scene.RockSnapshot() == null)
                    throw new InvalidOperationException("Debris state not returned");
            }
            // Exercise the real void-depth mesh with the original poster used as a
            // deterministic source (video decoding is tested independently).
            cfg.Shutdown = false;
            using var depthScene = new NativeCinematicScene(
                dev,
                ctx,
                assets,
                shaders,
                screenshot,
                state,
                cfg,
                JsonSerializer.SerializeToElement(new { kind = "video" }),
                default,
                windows,
                true
            );
            using (var surface = depthScene.VideoSurface())
            using (var texture = surface!.QueryInterface<ID3D11Texture2D>())
            {
                using var b = new Bitmap(Path.Combine(assets, "edge-preview.jpg"));
                using var copy = new Bitmap(b, 1440, 1440);
                var bits = copy.LockBits(
                    new Rectangle(0, 0, 1440, 1440),
                    System.Drawing.Imaging.ImageLockMode.ReadOnly,
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb
                );
                try
                {
                    ctx.UpdateSubresource(texture, 0, null, bits.Scan0, (uint)bits.Stride, 0);
                }
                finally
                {
                    copy.UnlockBits(bits);
                }
            }
            depthScene.VideoReady();
            depthScene.Draw(target, "void", .5, .5);
            var a = NativeGpuReadback.Png(dev, ctx, targetTex);
            depthScene.Draw(target, "void", 2.2, 2.2);
            var b2 = NativeGpuReadback.Png(dev, ctx, targetTex);
            if (a.AsSpan().SequenceEqual(b2))
                throw new InvalidOperationException("Depth mesh did not vary");
            Console.WriteLine(
                $"PASS: native Classic and Shutdown compositing and changing void-depth output on {level}; no power command issued."
            );
            ctx.ClearState();
            ctx.Flush();
        }
        return 0;
    }
}
