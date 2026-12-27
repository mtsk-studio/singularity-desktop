using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Singularity.NativeGpuVideo;

[StructLayout(LayoutKind.Sequential)]
internal struct CinematicDiscParams
{
    internal float W,
        H,
        Extent,
        Span,
        OffsetX,
        OffsetY,
        Angle,
        Opacity,
        Brightness,
        Contrast,
        Saturation,
        Hue,
        Palette,
        Temperature,
        Glow,
        Kind,
        EyeX,
        EyeY,
        Amount,
        Edge;
}

internal sealed class CinematicDiscLayer : IDisposable
{
    readonly ID3D11DeviceContext ctx;
    readonly ID3D11Device dev;
    readonly int w,
        h;
    readonly string shaders;
    readonly ID3D11VertexShader vs;
    readonly ID3D11PixelShader ps;
    readonly ID3D11Buffer cb;
    readonly ID3D11BlendState screenBlend,
        additive;
    readonly ID3D11SamplerState sampler;
    readonly ID3D11RasterizerState raster;
    ID3D11VertexShader? depthVs;
    ID3D11PixelShader? depthPs;
    ID3D11Buffer? mesh,
        index;
    ID3D11InputLayout? layout;
    ID3D11Texture2D? depth;
    ID3D11DepthStencilView? dsv;
    ID3D11DepthStencilState? depthState;
    uint indices;

    internal CinematicDiscLayer(
        ID3D11Device dev,
        ID3D11DeviceContext ctx,
        string shaders,
        int w,
        int h
    )
    {
        this.dev = dev;
        this.ctx = ctx;
        this.shaders = shaders;
        this.w = w;
        this.h = h;
        vs = dev.CreateVertexShader(
            File.ReadAllBytes(Path.Combine(shaders, "CinematicDisc.vs.cso"))
        );
        ps = dev.CreatePixelShader(
            File.ReadAllBytes(Path.Combine(shaders, "CinematicDisc.ps.cso"))
        );
        cb = dev.CreateBuffer(80, BindFlags.ConstantBuffer);
        var blend = new BlendDescription(Blend.One, Blend.InverseSourceColor);
        blend.RenderTarget[0].SourceBlendAlpha = Blend.One;
        blend.RenderTarget[0].DestinationBlendAlpha = Blend.InverseSourceAlpha;
        screenBlend = dev.CreateBlendState(blend);
        additive = dev.CreateBlendState(new BlendDescription(Blend.One, Blend.One));
        sampler = dev.CreateSamplerState(
            new SamplerDescription(
                Filter.MinMagMipLinear,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp
            )
        );
        raster = dev.CreateRasterizerState(RasterizerDescription.CullNone);
    }

    void Bind(
        ID3D11RenderTargetView target,
        ID3D11ShaderResourceView image,
        ID3D11ShaderResourceView? mask,
        in CinematicDiscParams q
    )
    {
        ctx.UpdateSubresource(in q, cb);
        ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        ctx.VSSetConstantBuffer(0, cb);
        ctx.PSSetConstantBuffer(0, cb);
        ctx.PSSetShaderResource(0, image);
        ctx.PSSetShaderResource(1, mask!);
        ctx.PSSetSampler(0, sampler);
        ctx.OMSetRenderTargets(target);
        ctx.RSSetViewport(new Viewport(0, 0, w, h));
        ctx.RSSetState(raster);
    }

    internal void Draw(
        ID3D11RenderTargetView target,
        ID3D11ShaderResourceView image,
        ID3D11ShaderResourceView? mask,
        in CinematicDiscParams q
    )
    {
        if (q.Opacity <= 0)
            return;
        Bind(target, image, mask, in q);
        ctx.IASetInputLayout(null!);
        ctx.VSSetShader(vs);
        ctx.PSSetShader(ps);
        ctx.OMSetBlendState(screenBlend);
        ctx.Draw(3, 0);
        ctx.PSSetShaderResource(0, null!);
        ctx.PSSetShaderResource(1, null!);
    }

    void InitDepth()
    {
        if (depthVs != null)
            return;
        var bytes = File.ReadAllBytes(Path.Combine(shaders, "VoidDepth.vs.cso"));
        depthVs = dev.CreateVertexShader(bytes);
        depthPs = dev.CreatePixelShader(
            File.ReadAllBytes(Path.Combine(shaders, "VoidDepth.ps.cso"))
        );
        layout = dev.CreateInputLayout(
            new[] { new InputElementDescription("POSITION", 0, Format.R32G32_Float, 0, 0) },
            bytes
        );
        const int n = 96;
        var p = new float[(n + 1) * (n + 1) * 2];
        var ix = new ushort[n * n * 6];
        int k = 0,
            j = 0;
        for (int y = 0; y <= n; y++)
        for (int x = 0; x <= n; x++)
        {
            p[k++] = 2 * x / (float)n - 1;
            p[k++] = 2 * y / (float)n - 1;
        }
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            int a = y * (n + 1) + x;
            ix[j++] = (ushort)a;
            ix[j++] = (ushort)(a + 1);
            ix[j++] = (ushort)(a + n + 1);
            ix[j++] = (ushort)(a + 1);
            ix[j++] = (ushort)(a + n + 2);
            ix[j++] = (ushort)(a + n + 1);
        }
        mesh = dev.CreateBuffer(p, BindFlags.VertexBuffer);
        index = dev.CreateBuffer(ix, BindFlags.IndexBuffer);
        indices = (uint)ix.Length;
        depth = dev.CreateTexture2D(
            new Texture2DDescription(
                Format.D24_UNorm_S8_UInt,
                (uint)w,
                (uint)h,
                1,
                1,
                BindFlags.DepthStencil
            )
        );
        dsv = dev.CreateDepthStencilView(depth);
        depthState = dev.CreateDepthStencilState(
            new DepthStencilDescription(true, DepthWriteMask.All, ComparisonFunction.LessEqual)
        );
    }

    internal void DrawDepth(
        ID3D11RenderTargetView target,
        ID3D11ShaderResourceView image,
        in CinematicDiscParams q
    )
    {
        if (q.Opacity <= 0)
            return;
        InitDepth();
        Bind(target, image, null, in q);
        ctx.ClearDepthStencilView(dsv!, DepthStencilClearFlags.Depth, 1, 0);
        ctx.OMSetRenderTargets(target, dsv);
        ctx.OMSetDepthStencilState(depthState);
        ctx.IASetInputLayout(layout!);
        ctx.IASetVertexBuffer(0, mesh!, 8);
        ctx.IASetIndexBuffer(index!, Format.R16_UInt, 0);
        ctx.VSSetShader(depthVs!);
        ctx.PSSetShader(depthPs!);
        ctx.OMSetBlendState(additive);
        ctx.DrawIndexed(indices, 0, 0);
        ctx.PSSetShaderResource(0, null!);
        ctx.OMSetRenderTargets(target);
        ctx.OMSetDepthStencilState(null!);
    }

    public void Dispose()
    {
        depthState?.Dispose();
        dsv?.Dispose();
        depth?.Dispose();
        index?.Dispose();
        mesh?.Dispose();
        layout?.Dispose();
        depthPs?.Dispose();
        depthVs?.Dispose();
        raster.Dispose();
        sampler.Dispose();
        screenBlend.Dispose();
        additive.Dispose();
        cb.Dispose();
        ps.Dispose();
        vs.Dispose();
    }
}
