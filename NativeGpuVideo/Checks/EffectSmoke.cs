using System.Runtime.InteropServices;
using System.Text.Json;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using static Vortice.Direct3D11.D3D11;

namespace Singularity.NativeGpuVideo;

internal static class EffectSmoke
{
    internal static int Run(string root)
    {
        const int w = 1920,
            h = 1080;
        var assets = Path.Combine(
            Directory.GetParent(root)!.Parent!.FullName,
            "SingularityDesktop",
            "WebWallpaper"
        );
        if (!Directory.Exists(assets))
            throw new DirectoryNotFoundException(assets);
        D3D11CreateDevice(
                IntPtr.Zero,
                DriverType.Hardware,
                DeviceCreationFlags.BgraSupport,
                new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 },
                out ID3D11Device d,
                out FeatureLevel level,
                out ID3D11DeviceContext ctx
            )
            .CheckError();
        using (d)
        using (ctx)
        {
            var state = SceneSettings.Benchmark(false, false) with
            {
                Stars = 0,
                RealisticSpace = false,
                SpaceDebris = false,
                Renderer = "static",
                SoundEnabled = false,
            };
            var arrivals = new List<long>();
            using var scene = new SceneCompositor(d, ctx, assets, root, w, h, state, arrivals.Add);
            scene.ShowPoster();
            using var dest = d.CreateTexture2D(
                new Texture2DDescription(Format.B8G8R8A8_UNorm, w, h, 1, 1, BindFlags.RenderTarget)
            );
            using var target = d.CreateRenderTargetView(dest);
            using var read = d.CreateTexture2D(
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
            int[] Pixels()
            {
                ctx.CopyResource(read, dest);
                ctx.Map(read, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out var m)
                    .CheckError();
                var a = new int[w * h];
                try
                {
                    for (int y = 0; y < h; y++)
                        Marshal.Copy(IntPtr.Add(m.DataPointer, (int)(y * m.RowPitch)), a, y * w, w);
                }
                finally
                {
                    ctx.Unmap(read, 0);
                }
                return a;
            }
            long stamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            scene.Draw(target, 0, null, stamp);
            var before = Pixels();
            scene.Apply(
                state with
                {
                    DynamicGravity = true,
                    GravityStrength = .8,
                    GravityX = .2,
                    GravityY = .6,
                }
            );
            scene.Draw(target, .4, null, stamp);
            var trails = Pixels();
            int changed = before.Zip(trails, (a, b) => a != b ? 1 : 0).Sum();
            if (changed < 20)
                throw new InvalidOperationException("No native gravity trails");
            Console.WriteLine($"PASS: gravity trail output changed {changed} pixels.");
            using var icon = new Bitmap(64, 64);
            using (var g = Graphics.FromImage(icon))
            {
                g.Clear(Color.CornflowerBlue);
                g.FillRectangle(Brushes.Orange, 12, 12, 40, 40);
            }
            using var mem = new MemoryStream();
            icon.Save(mem, System.Drawing.Imaging.ImageFormat.Png);
            string data = "data:image/png;base64," + Convert.ToBase64String(mem.ToArray());
            var ev = new NativeIconLayer.Event(
                7,
                stamp,
                0,
                "#44aaff",
                data,
                64,
                .15,
                .2,
                .9,
                .8,
                true,
                7.35,
                7.8,
                false
            );
            var q = state with
            {
                Active = true,
                Session = "hardware-test",
                Events = JsonSerializer.SerializeToElement(new[] { ev }),
            };
            scene.Apply(q);
            foreach (double t in new[] { .1, 1.1, 4.2, 7.35 })
            {
                scene.Draw(target, t, null, stamp + (long)(t * 1000 + .5));
                var pixels = Pixels();
                int different = before.Zip(pixels, (a, b) => a != b ? 1 : 0).Sum();
                if (different < 20)
                    throw new InvalidOperationException("Missing native icon animation at " + t);
                Console.WriteLine(
                    $"PASS: native icon ejection at {t:F2}s changed {different} pixels."
                );
            }
            if (arrivals.Count != 1 || arrivals[0] != 7)
                throw new InvalidOperationException("Arrival not emitted exactly once.");
            scene.Apply(state);
            scene.Draw(target, 8, null, stamp + 8000);
            var after = Pixels();
            if (!after.AsSpan().SequenceEqual(before))
                throw new InvalidOperationException("Effect residues remain");
            Console.WriteLine("PASS: one arrival callback and no residual effect pixels.");
            scene.Apply(state with { Glow = 180 });
            scene.Draw(target, 8.1, null, stamp + 8100);
            var bloom = Pixels();
            if (bloom.Zip(before, (a, b) => a != b ? 1 : 0).Sum() < 1000)
                throw new InvalidOperationException("Bloom not rendered");
            scene.Apply(state);
            scene.Draw(target, 8.2, null, stamp + 8200);
            if (!Pixels().AsSpan().SequenceEqual(before))
                throw new InvalidOperationException("Bloom not released");
            Console.WriteLine("PASS: high-glow native Gaussian bloom and release.");
            // Execute the production procedural layer, not only its standalone shader.
            using var gravity = new NativeGravityLayer(d, ctx, root);
            var proc = state with { Renderer = "procedural", GpuQuality = "720p" };
            scene.Apply(proc);
            scene.Draw(target, 9, gravity.Render(proc, 9));
            var edge = Pixels();
            scene.Apply(proc with { Style = "top", Palette = "blue" });
            scene.Draw(
                target,
                10,
                gravity.Render(proc with { Style = "top", Palette = "blue" }, 10)
            );
            var top = Pixels();
            if (
                edge.AsSpan().SequenceEqual(top)
                || edge.Count(v => (v & 0xffffff) != 0) < 1000
                || top.Count(v => (v & 0xffffff) != 0) < 1000
            )
                throw new InvalidOperationException("Procedural composition missing");
            Console.WriteLine($"PASS: native procedural composition edge/top on {level}.");
            ctx.ClearState();
            ctx.Flush();
        }
        return 0;
    }
}
