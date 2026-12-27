using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Singularity.NativeGpuVideo;

// Own only the requested tier's lookup and target. No cached duplicate orbit tables.
internal sealed class NativeGravityLayer : IDisposable
{
    readonly ID3D11Device dev;
    readonly ID3D11DeviceContext ctx;
    readonly ID3D11VertexShader vs;
    readonly ID3D11PixelShader ps;
    readonly ID3D11Buffer cb;
    readonly ID3D11BlendState opaque;
    readonly ID3D11Query fence;
    bool waiting;
    double submitted;
    int completed;
    double frameSeconds;
    ID3D11Texture2D? lookup,
        image;
    ID3D11ShaderResourceView? table,
        view;
    ID3D11RenderTargetView? target;
    readonly string root;
    NativeTiledGravity? tiled;
    int tiledSize,
        tiledDisplay;
    int n,
        steps;
    double last = -1,
        phase,
        next;
    SceneSettings? lastSettings;

    internal NativeGravityLayer(ID3D11Device dev, ID3D11DeviceContext ctx, string root)
    {
        this.dev = dev;
        this.ctx = ctx;
        this.root = root;
        vs = dev.CreateVertexShader(File.ReadAllBytes(Path.Combine(root, "Gravity.vs.cso")));
        ps = dev.CreatePixelShader(File.ReadAllBytes(Path.Combine(root, "Gravity.ps.cso")));
        cb = dev.CreateBuffer(48, BindFlags.ConstantBuffer);
        opaque = dev.CreateBlendState(BlendDescription.Opaque);
        fence = dev.CreateQuery(new QueryDescription(QueryType.Event));
    }

    internal string? LiveQuality { get; set; }
    internal bool Probing { get; set; }
    internal int EffectivePixels => tiled?.EffectivePixels ?? (completed > 0 ? n : 0);
    internal int Completed => tiled?.Completed ?? completed;
    internal double FrameSeconds => tiled?.FrameSeconds ?? frameSeconds;

    internal static (int Pixels, int Steps) Tier(string q) =>
        q switch
        {
            "720p" => (720, 112),
            "1440p" => (1440, 176),
            "4k" => (2160, 224),
            "8k" => (4320, 224),
            "16k" => (8640, 224),
            _ => (1080, 144),
        };

    internal ID3D11ShaderResourceView Render(SceneSettings s, double time, int display = 1080)
    {
        var tier = Tier(LiveQuality ?? s.GpuQuality);
        double dt = last < 0 ? 0 : Math.Clamp(time - last, 0, .25);
        last = time;
        if (!s.Paused)
            phase += dt * Math.Clamp(s.LightSpeed, 0, 300) / 100d;
        if (tier.Pixels >= 2160)
        {
            display = Math.Clamp(display, 256, tier.Pixels);
            if (tiled == null || tiledSize != tier.Pixels || tiledDisplay != display)
            {
                tiled?.Dispose();
                ReleaseDirect();
                tiled = new NativeTiledGravity(dev, ctx, root, tier.Pixels, tier.Steps, display);
                tiledSize = tier.Pixels;
                tiledDisplay = display;
            }
            return tiled.Render(s, time, phase, LiveQuality != null);
        }
        if (tiled != null)
        {
            tiled.Dispose();
            tiled = null;
        }
        if (n != tier.Pixels || steps != tier.Steps)
        {
            ctx.PSSetShaderResource(0, null!);
            ctx.OMSetRenderTargets((ID3D11RenderTargetView)null!);
            ReleaseDirect();
            n = tier.Pixels;
            steps = tier.Steps;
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
            ctx.UpdateSubresource(
                OrbitTable.Generate(steps, 8192),
                lookup,
                0,
                (uint)((steps + 1) * 4)
            );
            table = dev.CreateShaderResourceView(lookup);
            image = dev.CreateTexture2D(
                new Texture2DDescription(
                    Format.R8G8B8A8_UNorm,
                    (uint)n,
                    (uint)n,
                    1,
                    1,
                    BindFlags.RenderTarget | BindFlags.ShaderResource
                )
            );
            target = dev.CreateRenderTargetView(image);
            view = dev.CreateShaderResourceView(image);
            lastSettings = null;
        }

        if (waiting)
        {
            var result = ctx.GetData(fence, IntPtr.Zero, 0, AsyncGetDataFlags.DoNotFlush);
            if (result.Code == 1)
            {
                if (time - submitted > 10)
                    throw new TimeoutException("Procedural GPU frame stalled");
                return view!;
            }
            result.CheckError();
            waiting = false;
            completed++;
            frameSeconds = time - submitted;
        }
        var key = s;
        if (
            (ReferenceEquals(lastSettings, key) || lastSettings == key)
            && (s.Paused || s.LightSpeed == 0 && !Probing || LiveQuality == null && time < next)
        )
            return view!;
        lastSettings = key;
        next = time + 1d / Math.Clamp(s.RenderFps, 15, 240);
        ctx.PSSetShaderResource(0, null!);
        var p = new GravityParams
        {
            Width = n,
            Height = n,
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
        ctx.UpdateSubresource(in p, cb);
        ctx.IASetInputLayout(null!);
        ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        ctx.VSSetShader(vs);
        ctx.PSSetShader(ps);
        ctx.PSSetShaderResource(0, table!);
        ctx.PSSetConstantBuffer(0, cb);
        ctx.OMSetBlendState(opaque);
        ctx.OMSetRenderTargets(target!);
        ctx.RSSetViewport(new Viewport(0, 0, n, n));
        ctx.Draw(3, 0);
        ctx.PSSetShaderResource(0, null!);
        ctx.OMSetRenderTargets((ID3D11RenderTargetView)null!);
        ctx.End(fence);
        ctx.Flush();
        submitted = time;
        waiting = true;
        return view!;
    }

    void ReleaseDirect()
    {
        view?.Dispose();
        target?.Dispose();
        image?.Dispose();
        table?.Dispose();
        lookup?.Dispose();
        view = null;
        target = null;
        image = null;
        table = null;
        lookup = null;
        n = steps = 0;
        lastSettings = null;
        waiting = false;
        completed = 0;
        frameSeconds = 0;
    }

    public void Dispose()
    {
        tiled?.Dispose();
        ReleaseDirect();
        fence.Dispose();
        opaque.Dispose();
        cb.Dispose();
        ps.Dispose();
        vs.Dispose();
    }
}
