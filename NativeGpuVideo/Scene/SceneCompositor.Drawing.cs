using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Singularity.NativeGpuVideo;

internal sealed partial class SceneCompositor
{
    internal void Draw(
        ID3D11RenderTargetView target,
        double seconds,
        ID3D11ShaderResourceView? procedural = null,
        long? stampOverride = null
    )
    {
        double dt = lastTime < 0 ? 0 : Math.Clamp(seconds - lastTime, 0, .1);
        lastTime = seconds;
        if (!settings.Paused)
            orbitPhase += dt * settings.StarSpeed;
        UpdateOrbit(seconds);
        if (!settings.Paused && !settings.BatteryRestricted)
            trailClock +=
                dt
                * (
                    settings.Renderer is "auto" or "procedural"
                        ? Math.Clamp(settings.LightSpeed, 0, 300) / 100d
                        : 1
                );
        TrimEffects(seconds);
        state.Procedural = procedural == null ? 0 : 1;
        state.AnchorX =
            procedural != null ? .5f
            : settings.Top ? .50025f
            : .5145f;
        state.AnchorY =
            procedural != null ? .5f
            : settings.Top ? .49733f
            : .5015f;
        long stamp = stampOverride ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var vibration = procedural == null && !hidden ? icons?.Vibration(state.Disk, stamp) : null;
        state.OffsetX = vibration?.X ?? 0;
        state.OffsetY = vibration?.Y ?? 0;
        context.UpdateSubresource(in state, constants);
        PrepareBloom(procedural == null && state.Glow > 100 && state.HoleVisible > 0);
        context.IASetInputLayout(null!);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.VSSetShader(vertex);
        context.PSSetShader(backgroundShader);
        context.OMSetBlendState(opaque);
        context.PSSetConstantBuffer(0, constants);
        context.PSSetShaderResource(0, sourceView);
        context.PSSetShaderResource(1, maskView);
        context.PSSetShaderResource(2, backgroundView);
        context.PSSetShaderResource(3, orbitView!);
        context.PSSetShaderResource(4, nebulaView);
        context.PSSetSampler(0, sampler);
        context.OMSetRenderTargets(target);
        context.RSSetViewport(new Viewport(0, 0, width, height));
        context.Draw(3, 0);
        context.OMSetBlendState(alpha);
        DrawDistant();
        context.OMSetBlendState(alpha);
        rocks?.Draw(state.Disk, seconds, hidden);
        context.IASetInputLayout(null!);
        context.VSSetShader(vertex);
        context.PSSetShader(holeShader);
        context.PSSetConstantBuffer(0, constants);
        context.PSSetShaderResource(0, procedural ?? sourceView);
        context.PSSetShaderResource(1, maskView);
        context.PSSetShaderResource(5, bloomYView!);
        context.PSSetSampler(0, sampler);
        context.Draw(3, 0);
        context.PSSetShaderResource(5, null!);
        if (!hidden && effects != null)
        {
            NativeGravityTrails.Draw(
                effects,
                width,
                height,
                state.Disk,
                settings,
                trailClock,
                raster
            );
            icons?.Draw(state.Disk, stamp);
        }
        context.OMSetBlendState(opaque);
        context.PSSetShaderResource(0, null!);
        context.OMSetRenderTargets((ID3D11RenderTargetView)null!);
    }

    static double Rnd(int i)
    {
        double v = Math.Sin(i * 127.1 + 311.7) * 43758.5453123;
        return v - Math.Floor(v);
    }

    void DrawDistant()
    {
        if (!settings.RealisticSpace || settings.Stars <= 0)
        {
            distant?.Dispose();
            distant = null;
            return;
        }
        // At most 44 sprites plus 7 two-stroke highlights. A small buffer
        // avoids renaming a 1 MiB dynamic vertex buffer on each material change.
        distant ??= new NativeEffectBatch(device, context, shaderRoot, width, height, 512);
        int n = (int)Math.Floor(44 * Math.Sqrt(Math.Clamp(settings.Stars, 0, 10000) / 10000d));
        for (int i = 0; i < n; i++)
        {
            double x = Rnd(i + 500) * width,
                y = Rnd(i + 700) * height,
                dx = x - width * .5,
                dy = y - height * .5;
            if (dx * dx + dy * dy < state.Disk * state.Disk * .53 * .53)
                continue;
            var c =
                i % 3 == 0 ? System.Drawing.Color.FromArgb(133, 175, 255)
                : i % 3 == 1 ? System.Drawing.Color.FromArgb(255, 211, 162)
                : System.Drawing.Color.FromArgb(210, 224, 255);
            double r = .7 + Rnd(i + 900) * 1.15;
            distant.Sprite(null, x, y, r * 2, r * 2, 0, c, .22 + .25 * Rnd(i + 1000));
            if (i % 7 == 0)
            {
                distant.Line(x - 3, y, x + 3, y, .7, c, .11, false);
                distant.Line(x, y - 3, x, y + 3, .7, c, .11, false);
            }
        }
        distant.Flush();
        context.IASetInputLayout(null!);
    }

    // Only the low-frequency glow uses smaller targets. The source,
    // star mask, disc detail and presentation surface remain full size.
    const int BloomSize = 720;
    bool bloomDirty = true;

    void PrepareBloom(bool on)
    {
        if (!on)
        {
            ReleaseBloom();
            return;
        }
        // Orbit and debris can animate between decoded frames. Reuse glow
        // until its source texture or colour inputs change.
        if (bloomX != null && !bloomDirty)
            return;
        if (bloomX == null)
        {
            blurX = device.CreatePixelShader(
                File.ReadAllBytes(Path.Combine(shaderRoot, "Scene.blurx.cso"))
            );
            blurY = device.CreatePixelShader(
                File.ReadAllBytes(Path.Combine(shaderRoot, "Scene.blury.cso"))
            );
            var desc = new Texture2DDescription(
                Format.R8G8B8A8_UNorm,
                BloomSize,
                BloomSize,
                1,
                1,
                BindFlags.RenderTarget | BindFlags.ShaderResource
            );
            bloomX = device.CreateTexture2D(desc);
            bloomY = device.CreateTexture2D(desc);
            bloomXView = device.CreateShaderResourceView(bloomX);
            bloomYView = device.CreateShaderResourceView(bloomY);
            bloomXTarget = device.CreateRenderTargetView(bloomX);
            bloomYTarget = device.CreateRenderTargetView(bloomY);
        }
        context.PSSetShaderResource(5, null!);
        context.PSSetShaderResource(0, null!);
        context.IASetInputLayout(null!);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.VSSetShader(vertex);
        context.OMSetBlendState(opaque);
        context.PSSetConstantBuffer(0, constants);
        context.PSSetSampler(0, sampler);
        context.RSSetViewport(new Viewport(0, 0, BloomSize, BloomSize));
        context.OMSetRenderTargets(bloomXTarget!);
        context.PSSetShader(blurX!);
        context.PSSetShaderResource(0, sourceView);
        context.Draw(3, 0);
        context.PSSetShaderResource(0, null!);
        context.OMSetRenderTargets(bloomYTarget!);
        context.PSSetShader(blurY!);
        context.PSSetShaderResource(0, bloomXView!);
        context.Draw(3, 0);
        context.PSSetShaderResource(0, null!);
        context.OMSetRenderTargets((ID3D11RenderTargetView)null!);
        bloomDirty = false;
    }

    void ReleaseBloom()
    {
        if (bloomX == null)
            return;
        context.PSSetShaderResource(5, null!);
        bloomXTarget?.Dispose();
        bloomYTarget?.Dispose();
        bloomXView?.Dispose();
        bloomYView?.Dispose();
        bloomX.Dispose();
        bloomY?.Dispose();
        blurX?.Dispose();
        blurY?.Dispose();
        bloomX = bloomY = null;
        bloomXTarget = bloomYTarget = null;
        bloomXView = bloomYView = null;
        blurX = blurY = null;
    }

    internal byte[] ProceduralSnapshot(ID3D11ShaderResourceView view)
    {
        using var resource = view.Resource;
        using var texture = resource.QueryInterface<ID3D11Texture2D>();
        var desc = texture.Description;
        using var result = device.CreateTexture2D(
            new Texture2DDescription(
                desc.Format,
                desc.Width,
                desc.Height,
                1,
                1,
                BindFlags.RenderTarget
            )
        );
        using var rt = device.CreateRenderTargetView(result);
        detailShader ??= device.CreatePixelShader(
            File.ReadAllBytes(Path.Combine(shaderRoot, "Scene.detail.cso"))
        );
        context.IASetInputLayout(null!);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.VSSetShader(vertex);
        context.PSSetShader(detailShader);
        context.OMSetBlendState(opaque);
        context.PSSetConstantBuffer(0, constants);
        context.OMSetRenderTargets(rt);
        context.RSSetViewport(new Viewport(0, 0, desc.Width, desc.Height));
        context.PSSetShaderResource(0, view);
        context.Draw(3, 0);
        context.PSSetShaderResource(0, null!);
        context.OMSetRenderTargets((ID3D11RenderTargetView)null!);
        return NativeGpuReadback.Png(device, context, result, true, false);
    }

    public void Dispose()
    {
        ReleaseBloom();
        distant?.Dispose();
        detailShader?.Dispose();
        icons?.Dispose();
        audio?.Dispose();
        effects?.Dispose();
        orbitView?.Dispose();
        orbit?.Dispose();
        backgroundView.Dispose();
        maskView.Dispose();
        sourceView.Dispose();
        background.Dispose();
        mask.Dispose();
        source.Dispose();
        sampler.Dispose();
        constants.Dispose();
        rocks?.Dispose();
        nebulaView.Dispose();
        nebula.Dispose();
        opaque.Dispose();
        alpha.Dispose();
        backgroundShader.Dispose();
        holeShader.Dispose();
        vertex.Dispose();
    }
}
