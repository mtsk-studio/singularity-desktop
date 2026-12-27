using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Singularity.NativeGpuVideo;

// Render one bounded strip per completed event query. The display texture
// retains the last completed image; partial high-resolution frames never appear.
internal sealed class NativeTiledGravity : IDisposable
{
    readonly ID3D11Device dev;
    readonly ID3D11DeviceContext ctx;
    readonly ID3D11VertexShader vs,
        copyVs;
    readonly ID3D11PixelShader ps,
        copy;
    readonly ID3D11Buffer cb;
    readonly ID3D11BlendState opaque;
    readonly ID3D11RasterizerState tiled;
    readonly ID3D11SamplerState sampler;
    readonly ID3D11Query fence;
    readonly ID3D11Texture2D texture,
        output,
        lookup;
    readonly ID3D11ShaderResourceView view,
        outView,
        table;
    readonly ID3D11RenderTargetView target,
        outTarget;
    readonly int n,
        display,
        steps;
    bool waiting,
        downsample,
        active,
        disposed;
    int row;
    double tilePixels = 524288,
        submitted,
        next,
        frameStarted;
    GravityParams packet;
    internal int Completed { get; private set; }
    internal double FrameSeconds { get; private set; }
    internal int EffectivePixels => Completed > 0 ? n : display;

    internal NativeTiledGravity(
        ID3D11Device dev,
        ID3D11DeviceContext ctx,
        string root,
        int n,
        int steps,
        int display
    )
    {
        this.dev = dev;
        this.ctx = ctx;
        this.n = n;
        this.steps = steps;
        this.display = Math.Clamp(display, 256, n);
        vs = dev.CreateVertexShader(File.ReadAllBytes(Path.Combine(root, "Gravity.vs.cso")));
        ps = dev.CreatePixelShader(File.ReadAllBytes(Path.Combine(root, "Gravity.ps.cso")));
        copy = dev.CreatePixelShader(File.ReadAllBytes(Path.Combine(root, "Copy.ps.cso")));
        copyVs = dev.CreateVertexShader(File.ReadAllBytes(Path.Combine(root, "Copy.vs.cso")));
        cb = dev.CreateBuffer(48, BindFlags.ConstantBuffer);
        opaque = dev.CreateBlendState(BlendDescription.Opaque);
        var raster = RasterizerDescription.CullNone;
        raster.ScissorEnable = true;
        tiled = dev.CreateRasterizerState(raster);
        sampler = dev.CreateSamplerState(
            new SamplerDescription(
                Filter.MinMagMipLinear,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp
            )
        );
        fence = dev.CreateQuery(new QueryDescription(QueryType.Event));
        lookup = dev.CreateTexture2D(
            new Texture2DDescription(
                Format.R32_Float,
                (uint)(steps + 1),
                8192,
                1,
                1,
                BindFlags.ShaderResource
            )
        );
        ctx.UpdateSubresource(OrbitTable.Generate(steps, 8192), lookup, 0, (uint)((steps + 1) * 4));
        table = dev.CreateShaderResourceView(lookup);
        texture = dev.CreateTexture2D(
            new Texture2DDescription(
                Format.R8G8B8A8_UNorm,
                (uint)n,
                (uint)n,
                1,
                0,
                BindFlags.RenderTarget | BindFlags.ShaderResource,
                ResourceUsage.Default,
                CpuAccessFlags.None
            )
            {
                MiscFlags = ResourceOptionFlags.GenerateMips,
            }
        );
        view = dev.CreateShaderResourceView(texture);
        target = dev.CreateRenderTargetView(
            texture,
            new RenderTargetViewDescription(
                texture,
                RenderTargetViewDimension.Texture2D,
                Format.R8G8B8A8_UNorm,
                0
            )
        );
        output = dev.CreateTexture2D(
            new Texture2DDescription(
                Format.R8G8B8A8_UNorm,
                (uint)this.display,
                (uint)this.display,
                1,
                1,
                BindFlags.RenderTarget | BindFlags.ShaderResource
            )
        );
        outView = dev.CreateShaderResourceView(output);
        outTarget = dev.CreateRenderTargetView(output);
        ctx.ClearRenderTargetView(outTarget, new Color4(0, 0, 0, 0));
    }

    GravityParams Params(SceneSettings s, double phase, int size) =>
        new()
        {
            Width = size,
            Height = size,
            Top = s.Top ? 1 : 0,
            Clock = (float)(phase % 12),
            Temperature = s.Temperature,
            Brightness = s.Brightness / 100f,
            Glow = s.Glow / 100f,
            Activity = (float)s.GravityStrength,
            Steps = steps,
            Palette = s.PaletteId,
            DiscStyle = s.DiscStyleId,
            OrbitRows = 8192,
        };

    void Draw(ID3D11RenderTargetView rt, int size, int y, int h, in GravityParams p)
    {
        ctx.PSSetShaderResource(0, null!);
        ctx.IASetInputLayout(null!);
        ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        ctx.VSSetShader(vs);
        ctx.PSSetShader(ps);
        ctx.PSSetShaderResource(0, table);
        ctx.PSSetConstantBuffer(0, cb);
        ctx.UpdateSubresource(in p, cb);
        ctx.OMSetBlendState(opaque);
        ctx.OMSetRenderTargets(rt);
        ctx.RSSetViewport(new Viewport(0, 0, size, size));
        ctx.RSSetState(tiled);
        ctx.RSSetScissorRect(0, y, size, h);
        ctx.Draw(3, 0);
        ctx.PSSetShaderResource(0, null!);
        ctx.OMSetRenderTargets((ID3D11RenderTargetView)null!);
        ctx.RSSetState(null!);
    }

    void Submit(double time)
    {
        ctx.End(fence);
        ctx.Flush();
        waiting = true;
        submitted = time;
    }

    internal ID3D11ShaderResourceView Render(
        SceneSettings s,
        double time,
        double phase,
        bool live = false
    )
    {
        if (waiting)
        {
            var result = ctx.GetData(fence, IntPtr.Zero, 0, AsyncGetDataFlags.DoNotFlush);
            if (result.Code == 1)
            {
                if (time - submitted > 10)
                    throw new TimeoutException("Procedural GPU strip stalled");
                return outView;
            }
            result.CheckError();
            waiting = false;
            if (downsample)
            {
                downsample = false;
                active = false;
                Completed++;
                FrameSeconds = time - frameStarted;
                next = time + 1d / Math.Clamp(s.RenderFps, 15, 240);
            }
            else
            {
                double elapsed = time - submitted;
                if (elapsed < .014)
                    tilePixels = Math.Min(4194304, tilePixels * 1.5);
                else if (elapsed > .05)
                    tilePixels = Math.Max(65536, tilePixels * .65);
            }
        }
        if (!active)
        {
            if (!live && Completed == 0)
            {
                var preview = Params(s, phase, display);
                Draw(outTarget, display, 0, display, in preview);
            }
            if (s.Paused && Completed > 0 || !live && time < next)
                return outView;
            packet = Params(s, phase, n);
            row = 0;
            active = true;
            frameStarted = time;
        }
        // A live tier has already passed the lower-resolution timing and budget checks.
        // Queue its strips together so each strip does not consume an entire display frame.
        // The standalone unprobed path still waits for the GPU between strips.
        if (live)
        {
            int rows = Math.Max(1, 4194304 / n);
            while (row < n)
            {
                int count = Math.Min(n - row, rows);
                Draw(target, n, row, count, in packet);
                row += count;
            }
        }
        if (row < n)
        {
            int h = Math.Min(n - row, Math.Max(1, (int)(tilePixels / n)));
            Draw(target, n, row, h, in packet);
            row += h;
            Submit(time);
            return outView;
        }
        ctx.GenerateMips(view);
        ctx.IASetInputLayout(null!);
        ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        ctx.VSSetShader(copyVs);
        ctx.PSSetShader(copy);
        ctx.PSSetShaderResource(0, view);
        ctx.PSSetSampler(0, sampler);
        ctx.OMSetBlendState(opaque);
        ctx.OMSetRenderTargets(outTarget);
        ctx.RSSetViewport(new Viewport(0, 0, display, display));
        ctx.Draw(3, 0);
        ctx.PSSetShaderResource(0, null!);
        ctx.OMSetRenderTargets((ID3D11RenderTargetView)null!);
        downsample = true;
        Submit(time);
        return outView;
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        ctx.PSSetShaderResource(0, null!);
        ctx.OMSetRenderTargets((ID3D11RenderTargetView)null!);
        fence.Dispose();
        outTarget.Dispose();
        target.Dispose();
        table.Dispose();
        view.Dispose();
        outView.Dispose();
        lookup.Dispose();
        output.Dispose();
        texture.Dispose();
        sampler.Dispose();
        tiled.Dispose();
        opaque.Dispose();
        cb.Dispose();
        copy.Dispose();
        copyVs.Dispose();
        ps.Dispose();
        vs.Dispose();
    }
}
