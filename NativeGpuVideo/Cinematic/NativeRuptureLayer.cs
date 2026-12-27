using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Color = System.Drawing.Color;

namespace Singularity.NativeGpuVideo;

// Original 48-frame volumetric atlas and secondary particles. The large
// decoded atlas exists only during restoration; no permanent startup cost.
internal sealed class NativeRuptureLayer : IDisposable
{
    readonly ID3D11Device dev;
    readonly ID3D11DeviceContext ctx;
    readonly NativeEffectBatch batch;
    readonly int w,
        h;
    readonly string assets;
    readonly Color color;
    readonly bool edge;
    readonly double rotation;
    readonly ID3D11VertexShader vs;
    readonly ID3D11PixelShader ps;
    readonly ID3D11Buffer cb;
    readonly ID3D11BlendState normal;
    readonly ID3D11SamplerState sampler;
    NativeEffectBatch.ImageAsset? atlas,
        buildGlow,
        flashGlow,
        ember,
        centerGlow;
    NativeEffectBatch.ImageAsset[]? rocks;

    static double C(double x) => Math.Clamp(x, 0, 1);

    static double S(double x)
    {
        x = C(x);
        return x * x * (3 - 2 * x);
    }

    static double R(int i)
    {
        double x = Math.Sin(i * 127.1 + 311.7) * 43758.5453123;
        return x - Math.Floor(x);
    }

    static Color RGB(int r, int g, int b) => Color.FromArgb(r, g, b);

    static Color Palette(string p) =>
        p switch
        {
            "amber" => RGB(255, 177, 85),
            "aurora" => RGB(109, 255, 184),
            "blue" => RGB(130, 198, 255),
            "violet" => RGB(191, 142, 255),
            "white" => RGB(230, 235, 255),
            "red" => RGB(255, 115, 91),
            _ => RGB(255, 196, 111),
        };

    internal NativeRuptureLayer(
        ID3D11Device dev,
        ID3D11DeviceContext ctx,
        NativeEffectBatch batch,
        string assets,
        string shaders,
        int w,
        int h,
        SceneSettings s
    )
    {
        this.dev = dev;
        this.ctx = ctx;
        this.batch = batch;
        this.assets = assets;
        this.w = w;
        this.h = h;
        color = Palette(s.Palette);
        edge = !s.Top;
        rotation = s.Angle;
        vs = dev.CreateVertexShader(File.ReadAllBytes(Path.Combine(shaders, "Rupture.vs.cso")));
        ps = dev.CreatePixelShader(File.ReadAllBytes(Path.Combine(shaders, "Rupture.ps.cso")));
        cb = dev.CreateBuffer(32, BindFlags.ConstantBuffer);
        normal = dev.CreateBlendState(BlendDescription.AlphaBlend);
        sampler = dev.CreateSamplerState(
            new SamplerDescription(
                Filter.MinMagMipLinear,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp
            )
        );
    }

    NativeEffectBatch.ImageAsset Gradient(params (double P, Color C, double A)[] stops)
    {
        const int n = 256;
        using var bitmap = new Bitmap(n, n, PixelFormat.Format32bppArgb);
        var pixels = new int[n * n];
        int k = 0;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            double p = C(
                Math.Sqrt(Math.Pow((x + .5) / n * 2 - 1, 2) + Math.Pow((y + .5) / n * 2 - 1, 2))
            );
            int i = 0;
            while (i < stops.Length - 2 && p > stops[i + 1].P)
                i++;
            var a = stops[i];
            var b = stops[i + 1];
            double f = C((p - a.P) / Math.Max(.000001, b.P - a.P)),
                alpha = a.A * (1 - f) + b.A * f;
            int Channel(int x1, int x2) =>
                alpha <= 0
                    ? 0
                    : (int)
                        Math.Clamp(Math.Round((x1 * a.A * (1 - f) + x2 * b.A * f) / alpha), 0, 255);
            pixels[k++] = Color
                .FromArgb(
                    (int)Math.Round(alpha * 255),
                    Channel(a.C.R, b.C.R),
                    Channel(a.C.G, b.C.G),
                    Channel(a.C.B, b.C.B)
                )
                .ToArgb();
        }
        var bits = bitmap.LockBits(
            new Rectangle(0, 0, n, n),
            ImageLockMode.WriteOnly,
            PixelFormat.Format32bppArgb
        );
        try
        {
            for (int y = 0; y < n; y++)
                Marshal.Copy(pixels, y * n, IntPtr.Add(bits.Scan0, y * bits.Stride), n);
        }
        finally
        {
            bitmap.UnlockBits(bits);
        }
        return batch.Load(bitmap);
    }

    internal void EnsureAtlas()
    {
        if (atlas != null)
            return;
        using var img = new Bitmap(Path.Combine(assets, "rupture-volume-atlas.png"));
        if (img.Width != 3072 || img.Height != 2304)
            throw new InvalidDataException("Rupture atlas dimensions");
        atlas = batch.Load(img);
    }

    internal void Draw(
        ID3D11RenderTargetView target,
        double t,
        double disk,
        bool separateRocks,
        bool suppressRocks
    )
    {
        double a = t - 2.35,
            shortSide = Math.Min(w, h),
            x = w / 2d,
            y = h / 2d,
            diagonal = Math.Sqrt((double)w * w + (double)h * h);
        if (t < 0 || t >= 9.15)
            return;
        if (t >= 5.15)
        {
            atlas?.Dispose();
            atlas = null;
            buildGlow?.Dispose();
            buildGlow = null;
            flashGlow?.Dispose();
            flashGlow = null;
            ember?.Dispose();
            ember = null;
            if (rocks != null)
            {
                foreach (var r in rocks)
                    r.Dispose();
                rocks = null;
            }
            double u = C((t - 5.15) / 4),
                o = Math.Sin(Math.PI * u) * .58,
                radius = Math.Max(2, disk * .075 * u);
            centerGlow ??= Gradient(
                (0, RGB(255, 239, 212), 1),
                (.3, RGB(255, 177, 88), .46),
                (1, RGB(255, 160, 50), 0)
            );
            batch.Sprite(centerGlow, x, y, radius * 4, radius * 4, 0, Color.White, o);
            batch.Flush();
            return;
        }
        if (a < 0)
        {
            double f = S((t - .6) / 1.75),
                r = Math.Min(shortSide * .34, disk * .51);
            buildGlow ??= Gradient(
                (0, color, 0),
                (.23, color, 0),
                (.42, color, .15),
                (.68, RGB(185, 213, 255), .06),
                (1, color, 0)
            );
            batch.Sprite(buildGlow, x, y, r * 2, r * 2, 0, Color.White, f, true);
            batch.Flush();
            return;
        }
        EnsureAtlas();
        double u0 = C(a / 2.8),
            fade = 1 - S((a - 1.22) / 1.58),
            size = Math.Min(
                diagonal * 1.16,
                Math.Max(disk * .66, shortSide * .26) + diagonal * .75 * (1 - Math.Exp(-a * 1.65))
            ),
            flash = Math.Exp(-a * 7.5);
        flashGlow ??= Gradient(
            (0, RGB(255, 252, 238), .95),
            (.13, RGB(255, 225, 188), .88),
            (.43, color, .32),
            (1, color, 0)
        );
        double fr = Math.Min(shortSide * .55, Math.Max(2, size * .39));
        batch.Sprite(flashGlow, x, y, fr * 2, fr * 2, 0, Color.White, flash, true);
        batch.Flush();
        var q = new float[]
        {
            w,
            h,
            (float)size,
            edge ? .88f : .98f,
            (float)(rotation * .28 + u0 * .13),
            (float)fade,
            (float)(u0 * 47),
            0,
        };
        ctx.UpdateSubresource(q, cb);
        ctx.IASetInputLayout(null!);
        ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        ctx.VSSetShader(vs);
        ctx.PSSetShader(ps);
        ctx.PSSetConstantBuffer(0, cb);
        ctx.PSSetShaderResource(0, atlas!.View);
        ctx.PSSetSampler(0, sampler);
        ctx.OMSetBlendState(normal);
        ctx.OMSetRenderTargets(target);
        ctx.RSSetViewport(new Viewport(0, 0, w, h));
        ctx.Draw(3, 0);
        ctx.PSSetShaderResource(0, null!);
        ember ??= Gradient(
            (0, RGB(255, 249, 227), 1),
            (.18, RGB(255, 213, 145), .85),
            (.4, RGB(255, 149, 58), .36),
            (1, RGB(255, 90, 20), 0)
        );
        for (int i = 0; i < 72; i++)
        {
            double z = R(i + 120),
                th = i * 2.399963 + .33 * R(i + 125),
                p = C((a - .14 * R(i + 128)) / (1.1 + 1.6 * z));
            if (p <= 0 || p >= 1)
                continue;
            double limit = Math.Min(
                    w * .49 / Math.Max(.05, Math.Abs(Math.Cos(th))),
                    h * .49 / Math.Max(.05, Math.Abs(Math.Sin(th)))
                ),
                r = limit * (.32 + .65 * z) * (1 - Math.Pow(1 - p, 2.4)),
                f = fade * Math.Pow(1 - p, 1.25) * S(p / .045),
                d = (1.3 + z * 4.5) * (1 - p * .7);
            batch.Sprite(
                ember,
                x + Math.Cos(th) * r,
                y + Math.Sin(th) * r,
                d * 4.8,
                d * 4.8,
                0,
                Color.White,
                f,
                true
            );
        }
        if (!separateRocks && !suppressRocks)
        {
            if (rocks == null)
            {
                rocks = NativeSpaceAssets
                    .Rocks()
                    .Select(r =>
                    {
                        using var b = new Bitmap(128, 128, PixelFormat.Format32bppArgb);
                        var d = b.LockBits(
                            new Rectangle(0, 0, 128, 128),
                            ImageLockMode.WriteOnly,
                            PixelFormat.Format32bppArgb
                        );
                        var pixels = Array.ConvertAll(r, v =>
                            unchecked(
                                (int)((v & 0xff00ff00) | ((v & 255) << 16) | ((v >> 16) & 255))
                            )
                        );
                        try
                        {
                            for (int y = 0; y < 128; y++)
                                Marshal.Copy(
                                    pixels,
                                    y * 128,
                                    IntPtr.Add(d.Scan0, y * d.Stride),
                                    128
                                );
                        }
                        finally
                        {
                            b.UnlockBits(d);
                        }
                        return batch.Load(b);
                    })
                    .ToArray();
            }
            for (int i = 0; i < 12; i++)
            {
                double z = R(i + 814),
                    th = i * 2.399963 + rotation,
                    p = C((a - .08 * z) / (2.1 + .6 * z));
                if (p <= 0 || p >= 1)
                    continue;
                double limit = Math.Min(
                        w * .47 / Math.Max(.05, Math.Abs(Math.Cos(th))),
                        h * .47 / Math.Max(.05, Math.Abs(Math.Sin(th)))
                    ),
                    r = limit * (.36 + .55 * z) * (1 - Math.Pow(1 - p, 2.3)),
                    sz = (4 + z * 16) * (1 - .3 * p) * Math.Clamp(shortSide / 800d, .7, 1.6);
                batch.Sprite(
                    rocks[i % rocks.Length],
                    x + Math.Cos(th) * r,
                    y + Math.Sin(th) * r,
                    sz,
                    sz,
                    th + a * (1 + z * 1.4),
                    Color.White,
                    fade * S(p / .07) * Math.Pow(1 - p, .8)
                );
            }
        }
        batch.Flush();
    }

    public void Dispose()
    {
        atlas?.Dispose();
        buildGlow?.Dispose();
        flashGlow?.Dispose();
        ember?.Dispose();
        centerGlow?.Dispose();
        if (rocks != null)
            foreach (var r in rocks)
                r.Dispose();
        sampler.Dispose();
        normal.Dispose();
        cb.Dispose();
        ps.Dispose();
        vs.Dispose();
    }
}
