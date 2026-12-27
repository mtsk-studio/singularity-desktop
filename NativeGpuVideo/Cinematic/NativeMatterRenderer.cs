using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using static Vortice.Direct3D11.D3D11;

namespace Singularity.NativeGpuVideo;

[StructLayout(LayoutKind.Sequential)]
internal struct MatterParams
{
    public float W,
        H,
        Progress,
        Lag,
        Tail,
        Angle,
        Edge,
        RestoreMode,
        Horizon,
        RestoreShake,
        ShutdownExit,
        Unused;
}

internal static class MatterMesh
{
    static double Rnd(int i)
    {
        double r = Math.Sin(i * 127.1 + 311.7) * 43758.5453;
        return r - Math.Floor(r);
    }

    internal static float[] Build(int w, int h)
    {
        const int nx = 48;
        int ny = Math.Max(16, (int)Math.Floor(nx * h / (double)w + .5));
        var points = new (double X, double Y)[(nx + 1) * (ny + 1)];
        for (int j = 0; j <= ny; j++)
        for (int i = 0; i <= nx; i++)
        {
            int k = j * (nx + 1) + i;
            points[k] = (
                (i + (i > 0 && i < nx ? (Rnd(k * 3) - .5) * .5 : 0)) * w / nx,
                (j + (j > 0 && j < ny ? (Rnd(k * 3 + 1) - .5) * .5 : 0)) * h / ny
            );
        }
        var data = new float[nx * ny * 6 * 7];
        int at = 0,
            id = 0;
        void Triangle((double X, double Y) a, (double X, double Y) b, (double X, double Y) c)
        {
            double x = (a.X + b.X + c.X) / 3,
                y = (a.Y + b.Y + c.Y) / 3;
            float u = (float)Rnd(id * 3 + 600),
                v = (float)Rnd(id * 3 + 601),
                z = (float)Rnd(id * 3 + 602);
            id++;
            void Vertex((double X, double Y) p)
            {
                data[at++] = (float)p.X;
                data[at++] = (float)p.Y;
                data[at++] = (float)x;
                data[at++] = (float)y;
                data[at++] = u;
                data[at++] = v;
                data[at++] = z;
            }
            Vertex(a);
            Vertex(b);
            Vertex(c);
        }
        for (int j = 0; j < ny; j++)
        for (int i = 0; i < nx; i++)
        {
            int k = j * (nx + 1) + i;
            var a = points[k];
            var b = points[k + 1];
            var c = points[k + nx + 2];
            var d = points[k + nx + 1];
            if ((i + j) % 2 != 0)
            {
                Triangle(a, b, d);
                Triangle(b, c, d);
            }
            else
            {
                Triangle(a, b, c);
                Triangle(a, c, d);
            }
        }
        return data;
    }
}

internal sealed class NativeMatterRenderer : IDisposable
{
    readonly ID3D11DeviceContext ctx;
    readonly ID3D11VertexShader vs;
    readonly ID3D11PixelShader ps;
    readonly ID3D11Buffer vertices,
        constants;
    readonly ID3D11InputLayout layout;
    readonly ID3D11RasterizerState raster;
    readonly ID3D11SamplerState sampler;
    readonly ID3D11BlendState normal,
        additive;
    readonly int count;
    readonly int w,
        h;

    internal NativeMatterRenderer(
        ID3D11Device device,
        ID3D11DeviceContext ctx,
        string shaders,
        int w,
        int h
    )
    {
        this.ctx = ctx;
        this.w = w;
        this.h = h;
        var bytes = File.ReadAllBytes(Path.Combine(shaders, "DevourMatter.vs.cso"));
        vs = device.CreateVertexShader(bytes);
        ps = device.CreatePixelShader(
            File.ReadAllBytes(Path.Combine(shaders, "DevourMatter.ps.cso"))
        );
        layout = device.CreateInputLayout(
            new[]
            {
                new InputElementDescription("POSITION", 0, Format.R32G32_Float, 0, 0),
                new InputElementDescription("TEXCOORD", 0, Format.R32G32_Float, 8, 0),
                new InputElementDescription("TEXCOORD", 1, Format.R32G32B32_Float, 16, 0),
            },
            bytes
        );
        var mesh = MatterMesh.Build(w, h);
        count = mesh.Length / 7;
        vertices = device.CreateBuffer(mesh, BindFlags.VertexBuffer);
        constants = device.CreateBuffer(48, BindFlags.ConstantBuffer);
        raster = device.CreateRasterizerState(RasterizerDescription.CullNone);
        sampler = device.CreateSamplerState(
            new SamplerDescription(
                Filter.MinMagMipLinear,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp
            )
        );
        normal = device.CreateBlendState(BlendDescription.AlphaBlend);
        additive = device.CreateBlendState(new BlendDescription(Blend.One, Blend.One));
    }

    internal void Draw(
        ID3D11RenderTargetView target,
        ID3D11ShaderResourceView source,
        float progress,
        bool restore,
        bool shutdown = false,
        float angle = 0,
        bool edge = true,
        float horizon = 90,
        float shake = 0
    )
    {
        if (!restore && progress <= 0 || restore && !shutdown && progress >= 19.3f)
        {
            // The original cinematic draws the complete screenshot at the
            // endpoints. Bypass triangle rasterization to eliminate seams.
            ctx.OMSetRenderTargets((ID3D11RenderTargetView)null!);
            using var from = source.Resource;
            using var to = target.Resource;
            ctx.CopyResource(to, from);
            return;
        }
        if (
            !restore && progress >= 1
            || restore && progress < 2.35f
            || shutdown && progress >= 6.4f
        )
            return;
        ctx.OMSetRenderTargets(target);
        ctx.RSSetViewport(new Viewport(0, 0, w, h));
        ctx.RSSetState(raster);
        ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        ctx.IASetInputLayout(layout);
        ctx.IASetVertexBuffer(0, vertices, 28);
        ctx.VSSetShader(vs);
        ctx.PSSetShader(ps);
        ctx.VSSetConstantBuffer(0, constants);
        ctx.PSSetConstantBuffer(0, constants);
        ctx.PSSetShaderResource(0, source);
        ctx.PSSetSampler(0, sampler);
        var p = new MatterParams
        {
            W = w,
            H = h,
            Progress = progress,
            Angle = angle,
            Edge = edge ? 1 : 0,
            RestoreMode = restore ? 1 : 0,
            Horizon = horizon,
            RestoreShake = shake,
            ShutdownExit = shutdown ? 1 : 0,
        };
        void Pass(float lag, bool tail)
        {
            p.Lag = lag;
            p.Tail = tail ? 1 : 0;
            ctx.UpdateSubresource(in p, constants);
            ctx.Draw((uint)count, 0);
        }
        if (restore && progress > 2.35f && progress < 19.3f)
        {
            ctx.OMSetBlendState(additive);
            Pass(.21f, true);
            Pass(.12f, true);
            Pass(.055f, true);
        }
        if (!restore && progress > .06 && progress < .97)
        {
            ctx.OMSetBlendState(additive);
            Pass(.032f, true);
            Pass(.016f, true);
        }
        ctx.OMSetBlendState(normal);
        Pass(0, false);
        ctx.PSSetShaderResource(0, null!);
    }

    public void Dispose()
    {
        additive.Dispose();
        normal.Dispose();
        sampler.Dispose();
        raster.Dispose();
        constants.Dispose();
        vertices.Dispose();
        layout.Dispose();
        ps.Dispose();
        vs.Dispose();
    }
}

internal static class MatterSmoke
{
    internal static int Run(string shaders)
    {
        const int w = 1920,
            h = 1080;
        if (Marshal.SizeOf<MatterParams>() != 48)
            throw new InvalidOperationException("Constant packing");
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
        using (var renderer = new NativeMatterRenderer(d, ctx, shaders, w, h))
        {
            var pixels = new uint[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                pixels[y * w + x] =
                    0xff000000u
                    | (uint)((x % 200 + 30) | ((y % 180 + 30) << 8) | (((x + y) % 190 + 30) << 16));
            using var source = d.CreateTexture2D(
                new Texture2DDescription(
                    Format.R8G8B8A8_UNorm,
                    w,
                    h,
                    1,
                    1,
                    BindFlags.ShaderResource
                )
            );
            ctx.UpdateSubresource(pixels, source, 0, w * 4);
            using var srv = d.CreateShaderResourceView(source);
            using var dest = d.CreateTexture2D(
                new Texture2DDescription(Format.R8G8B8A8_UNorm, w, h, 1, 1, BindFlags.RenderTarget)
            );
            using var target = d.CreateRenderTargetView(dest);
            using var read = d.CreateTexture2D(
                new Texture2DDescription(
                    Format.R8G8B8A8_UNorm,
                    w,
                    h,
                    1,
                    1,
                    BindFlags.None,
                    ResourceUsage.Staging,
                    CpuAccessFlags.Read
                )
            );
            var row = new int[w];
            foreach (
                var (t, restore, shutdown, label) in new[]
                {
                    (0f, false, false, "intact"),
                    (.5f, false, false, "absorption"),
                    (1f, false, false, "absorbed"),
                    (4.2f, true, false, "burst"),
                    (19.3f, true, false, "restored"),
                    (3.0f, true, true, "shutdown-burst"),
                    (6.4f, true, true, "shutdown-black"),
                }
            )
            {
                ctx.ClearRenderTargetView(target, new Color4(0, 0, 0, 0));
                renderer.Draw(target, srv, t, restore, shutdown);
                ctx.CopyResource(read, dest);
                ctx.Map(read, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out var mapped)
                    .CheckError();
                int lit = 0,
                    wrong = 0;
                try
                {
                    for (int y = 0; y < h; y++)
                    {
                        Marshal.Copy(
                            IntPtr.Add(mapped.DataPointer, (int)(y * mapped.RowPitch)),
                            row,
                            0,
                            w
                        );
                        for (int x = 0; x < w; x++)
                        {
                            uint p = (uint)row[x];
                            if ((p & 0xffffff) != 0)
                                lit++;
                            if (p != pixels[y * w + x])
                                wrong++;
                        }
                    }
                }
                finally
                {
                    ctx.Unmap(read, 0);
                }
                Console.WriteLine(
                    $"Native matter {label}: {lit} visible pixels, {wrong} differ from original."
                );
                if (label is "intact" or "restored")
                {
                    if (wrong != 0)
                        throw new InvalidOperationException("Intact reconstruction mismatch");
                }
                else if (label is "absorbed" or "shutdown-black")
                {
                    if (lit != 0)
                        throw new InvalidOperationException("Expected black frame");
                }
                else if (lit <= 100 || lit >= w * h)
                    throw new InvalidOperationException("Expected partial cinematic matter");
            }
            ctx.ClearState();
            ctx.Flush();
        }
        Console.WriteLine(
            $"PASS: native matter absorption, Classic reconstruction and Shutdown offscreen scatter on hardware {level}."
        );
        return 0;
    }
}
