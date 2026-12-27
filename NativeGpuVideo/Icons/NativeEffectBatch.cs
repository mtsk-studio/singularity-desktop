using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Singularity.NativeGpuVideo;

internal sealed class NativeEffectBatch : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Vertex
    {
        public float X,
            Y,
            U,
            V,
            R,
            G,
            B,
            A;
    }

    readonly int capacity;
    readonly int w,
        h;
    readonly ID3D11Device dev;
    readonly ID3D11DeviceContext ctx;
    readonly ID3D11VertexShader vs;
    readonly ID3D11PixelShader ps;
    readonly ID3D11InputLayout layout;
    readonly ID3D11Buffer buffer;
    readonly ID3D11BlendState additive,
        normal;
    readonly ID3D11RasterizerState raster;
    readonly ID3D11SamplerState sampler;
    readonly ID3D11Texture2D white,
        disc;
    readonly ID3D11ShaderResourceView whiteView,
        discView;
    readonly List<Vertex> vertices;
    ID3D11ShaderResourceView? texture;
    bool add;

    internal NativeEffectBatch(
        ID3D11Device dev,
        ID3D11DeviceContext ctx,
        string root,
        int w,
        int h,
        int capacity = 32768
    )
    {
        if (capacity < 18 || capacity > 32768)
            throw new ArgumentOutOfRangeException(nameof(capacity));
        this.capacity = capacity;
        vertices = new List<Vertex>(capacity);
        this.dev = dev;
        this.ctx = ctx;
        this.w = w;
        this.h = h;
        var bytes = File.ReadAllBytes(Path.Combine(root, "Effects.vs.cso"));
        vs = dev.CreateVertexShader(bytes);
        ps = dev.CreatePixelShader(File.ReadAllBytes(Path.Combine(root, "Effects.ps.cso")));
        layout = dev.CreateInputLayout(
            new[]
            {
                new InputElementDescription("POSITION", 0, Format.R32G32_Float, 0, 0),
                new InputElementDescription("TEXCOORD", 0, Format.R32G32_Float, 8, 0),
                new InputElementDescription("COLOR", 0, Format.R32G32B32A32_Float, 16, 0),
            },
            bytes
        );
        buffer = dev.CreateBuffer(
            (uint)capacity * 32,
            BindFlags.VertexBuffer,
            ResourceUsage.Dynamic,
            CpuAccessFlags.Write
        );
        additive = dev.CreateBlendState(new BlendDescription(Blend.One, Blend.One));
        normal = dev.CreateBlendState(BlendDescription.AlphaBlend);
        raster = dev.CreateRasterizerState(RasterizerDescription.CullNone);
        sampler = dev.CreateSamplerState(
            new SamplerDescription(
                Filter.MinMagMipLinear,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp
            )
        );
        white = dev.CreateTexture2D(
            new Texture2DDescription(Format.R8G8B8A8_UNorm, 1, 1, 1, 1, BindFlags.ShaderResource)
        );
        ctx.UpdateSubresource(new uint[] { 0xffffffff }, white, 0, 4);
        whiteView = dev.CreateShaderResourceView(white);
        disc = dev.CreateTexture2D(
            new Texture2DDescription(Format.R8G8B8A8_UNorm, 64, 64, 1, 1, BindFlags.ShaderResource)
        );
        var d = new uint[4096];
        for (int y = 0; y < 64; y++)
        for (int x = 0; x < 64; x++)
        {
            double r = Math.Sqrt(Math.Pow(x - 31.5, 2) + Math.Pow(y - 31.5, 2));
            d[y * 64 + x] = 0xffffffu | ((uint)Math.Round(Math.Clamp(32 - r, 0, 1) * 255) << 24);
        }
        ctx.UpdateSubresource(d, disc, 0, 256);
        discView = dev.CreateShaderResourceView(disc);
    }

    internal sealed class ImageAsset : IDisposable
    {
        public readonly ID3D11Texture2D Texture;
        public readonly ID3D11ShaderResourceView View;

        public ImageAsset(ID3D11Texture2D t, ID3D11ShaderResourceView v)
        {
            Texture = t;
            View = v;
        }

        public void Dispose()
        {
            View.Dispose();
            Texture.Dispose();
        }
    }

    internal ImageAsset Load(Bitmap b)
    {
        using var copy = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(copy))
        {
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            g.DrawImageUnscaled(b, 0, 0);
        }
        var t = dev.CreateTexture2D(
            new Texture2DDescription(
                Format.B8G8R8A8_UNorm,
                (uint)b.Width,
                (uint)b.Height,
                1,
                1,
                BindFlags.ShaderResource
            )
        );
        var bits = copy.LockBits(
            new Rectangle(0, 0, b.Width, b.Height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb
        );
        try
        {
            ctx.UpdateSubresource(t, 0, null, bits.Scan0, (uint)bits.Stride, 0);
            return new(t, dev.CreateShaderResourceView(t));
        }
        catch
        {
            t.Dispose();
            throw;
        }
        finally
        {
            copy.UnlockBits(bits);
        }
    }

    Vertex V(double x, double y, double u, double v, Color c, double a) =>
        new()
        {
            X = (float)(x / w * 2 - 1),
            Y = (float)(1 - y / h * 2),
            U = (float)u,
            V = (float)v,
            R = c.R / 255f,
            G = c.G / 255f,
            B = c.B / 255f,
            A = (float)Math.Clamp(a, 0, 1),
        };

    void Select(ID3D11ShaderResourceView v, bool additive, int need)
    {
        if (texture != v || add != additive || vertices.Count + need > capacity)
        {
            Flush();
            texture = v;
            add = additive;
        }
    }

    void Quad(Vertex a, Vertex b, Vertex c, Vertex d)
    {
        vertices.Add(a);
        vertices.Add(b);
        vertices.Add(c);
        vertices.Add(c);
        vertices.Add(b);
        vertices.Add(d);
    }

    internal void Sprite(
        ImageAsset? asset,
        double x,
        double y,
        double width,
        double height,
        double angle,
        Color c,
        double a,
        bool additive = false,
        double u0 = 0,
        double v0 = 0,
        double u1 = 1,
        double v1 = 1
    )
    {
        if (a <= 0 || width < .02 || height < .02)
            return;
        Select(asset?.View ?? discView, additive, 6);
        double co = Math.Cos(angle),
            si = Math.Sin(angle);
        Vertex At(double dx, double dy, double u, double v) =>
            V(x + dx * co - dy * si, y + dx * si + dy * co, u, v, c, a);
        Quad(
            At(-width / 2, -height / 2, u0, v0),
            At(width / 2, -height / 2, u1, v0),
            At(-width / 2, height / 2, u0, v1),
            At(width / 2, height / 2, u1, v1)
        );
    }

    internal void Fill(Color c, double alpha)
    {
        Select(whiteView, false, 6);
        Quad(
            V(0, 0, .5, .5, c, alpha),
            V(w, 0, .5, .5, c, alpha),
            V(0, h, .5, .5, c, alpha),
            V(w, h, .5, .5, c, alpha)
        );
        Flush();
    }

    internal void Dot(double x, double y, double r, Color c, double a) =>
        Sprite(null, x, y, r * 2, r * 2, 0, c, a, true);

    internal void Line(
        double x,
        double y,
        double xx,
        double yy,
        double width,
        Color c,
        double a,
        bool round = true
    )
    {
        if (a <= 0)
            return;
        double dx = xx - x,
            dy = yy - y,
            len = Math.Sqrt(dx * dx + dy * dy);
        if (len < .00001)
            return;
        double nx = -dy / len,
            ny = dx / len,
            inner = Math.Max(0, width * .5 - .5),
            outer = width * .5 + .5;
        Select(whiteView, true, 18);
        Vertex At(double px, double py, double offset, double alpha) =>
            V(px + nx * offset, py + ny * offset, .5, .5, c, alpha);
        Quad(
            At(x, y, -outer, 0),
            At(xx, yy, -outer, 0),
            At(x, y, -inner, a),
            At(xx, yy, -inner, a)
        );
        Quad(At(x, y, -inner, a), At(xx, yy, -inner, a), At(x, y, inner, a), At(xx, yy, inner, a));
        Quad(At(x, y, inner, a), At(xx, yy, inner, a), At(x, y, outer, 0), At(xx, yy, outer, 0));
        if (round)
        {
            Dot(x, y, width * .5, c, a);
            Dot(xx, yy, width * .5, c, a);
        }
    }

    internal void Stroke(IReadOnlyList<PointF> points, Color color, double alpha, double width)
    {
        if (points.Count < 2 || alpha <= 0)
            return;
        // Shared strip edges avoid accumulating additive brightness at every joint.
        double inner = Math.Max(0, width * .5 - .5),
            outer = width * .5 + .5;
        (double X, double Y) Normal(int i)
        {
            var a = points[Math.Max(0, i - 1)];
            var b = points[Math.Min(points.Count - 1, i + 1)];
            double dx = b.X - a.X,
                dy = b.Y - a.Y,
                len = Math.Sqrt(dx * dx + dy * dy);
            return len < .00001 ? (0, 1) : (-dy / len, dx / len);
        }
        for (int i = 1; i < points.Count; i++)
        {
            var a = points[i - 1];
            var b = points[i];
            var n = Normal(i - 1);
            var m = Normal(i);
            Select(whiteView, true, 18);
            Vertex A(double d, double f) => V(a.X + n.X * d, a.Y + n.Y * d, .5, .5, color, f);
            Vertex B(double d, double f) => V(b.X + m.X * d, b.Y + m.Y * d, .5, .5, color, f);
            Quad(A(-outer, 0), B(-outer, 0), A(-inner, alpha), B(-inner, alpha));
            Quad(A(-inner, alpha), B(-inner, alpha), A(inner, alpha), B(inner, alpha));
            Quad(A(inner, alpha), B(inner, alpha), A(outer, 0), B(outer, 0));
        }
        Dot(points[0].X, points[0].Y, width * .5, color, alpha);
        Dot(points[^1].X, points[^1].Y, width * .5, color, alpha);
    }

    internal void Trail(IReadOnlyList<PointF> points, Color color, double alpha, double width)
    {
        if (points.Count < 2 || alpha <= 0)
            return;
        var curve = new List<PointF>(points.Count * 4);
        curve.Add(points[0]);
        PointF start = points[0];
        for (int i = 1; i < points.Count - 1; i++)
        {
            var control = points[i];
            var next = points[i + 1];
            var end = new PointF((control.X + next.X) / 2, (control.Y + next.Y) / 2);
            for (int k = 1; k <= 4; k++)
            {
                float t = k / 4f,
                    u = 1 - t;
                curve.Add(
                    new(
                        u * u * start.X + 2 * u * t * control.X + t * t * end.X,
                        u * u * start.Y + 2 * u * t * control.Y + t * t * end.Y
                    )
                );
            }
            start = end;
        }
        curve.Add(points[^1]);
        Stroke(curve, color, alpha * .075, width * 3);
        Stroke(curve, color, alpha * .24, width * 1.6);
        Stroke(curve, color, alpha * .92, Math.Max(.75, width * .60));
    }

    internal unsafe void Flush()
    {
        if (vertices.Count == 0)
            return;
        var data = CollectionsMarshal.AsSpan(vertices);
        var mapped = ctx.Map(buffer, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
        try
        {
            fixed (Vertex* ptr = data)
                System.Buffer.MemoryCopy(
                    ptr,
                    (void*)mapped.DataPointer,
                    capacity * 32,
                    data.Length * 32
                );
        }
        finally
        {
            ctx.Unmap(buffer, 0);
        }
        ctx.IASetInputLayout(layout);
        ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        ctx.IASetVertexBuffer(0, buffer, 32);
        ctx.VSSetShader(vs);
        ctx.PSSetShader(ps);
        ctx.PSSetShaderResource(0, texture!);
        ctx.PSSetSampler(0, sampler);
        ctx.OMSetBlendState(add ? additive : normal);
        ctx.RSSetState(raster);
        ctx.Draw((uint)vertices.Count, 0);
        ctx.PSSetShaderResource(0, null!);
        vertices.Clear();
    }

    public void Dispose()
    {
        discView.Dispose();
        whiteView.Dispose();
        disc.Dispose();
        white.Dispose();
        sampler.Dispose();
        raster.Dispose();
        normal.Dispose();
        additive.Dispose();
        buffer.Dispose();
        layout.Dispose();
        ps.Dispose();
        vs.Dispose();
    }
}
