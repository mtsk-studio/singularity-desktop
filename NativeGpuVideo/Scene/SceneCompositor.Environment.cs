using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Singularity.NativeGpuVideo;

internal sealed partial class SceneCompositor
{
    void RefreshStars()
    {
        bool hole = settings.HoleEnabled && !hidden,
            motion = settings.Motion && !hidden;
        var key = (
            Math.Clamp(settings.Stars, 0, 10000),
            (double)state.Disk,
            settings.Top,
            settings.Angle,
            settings.Span,
            hole,
            motion
        );
        if (starKey == key)
            return;
        raster.DrawAlpha(
            backgroundPixels,
            key.Item1,
            key.Item2,
            key.Item3,
            key.Item4,
            key.Item5,
            hole,
            motion
        );
        context.PSSetShaderResource(2, null!);
        context.UpdateSubresource(backgroundPixels, background, 0, (uint)width);
        context.PSSetShaderResource(3, null!);
        orbitView?.Dispose();
        orbit?.Dispose();
        orbitView = null;
        orbit = null;
        starKey = key;
        state.OrbitW = state.OrbitH = 0;
        orbitPhase = 0;
        lastOrbit = -1;
        if (!motion || key.Item1 == 0)
        {
            // Retain only a bounded CPU pair across transient battery changes.
            // Oversized views and permanent opt-outs release their buffers.
            if (!settings.BatteryRestricted || orbitPixels?.Length > 1024 * 1024 || key.Item1 == 0)
                orbitMask = orbitPixels = null;
            return;
        }
        int margin = (int)Math.Ceiling(state.Disk * .552 * Math.Max(1, state.Span) + 4),
            x = Math.Max(0, width / 2 - margin),
            y = Math.Max(0, height / 2 - margin);
        orbitBounds = new Rectangle(
            x,
            y,
            Math.Min(width - x, margin * 2),
            Math.Min(height - y, margin * 2)
        );
        int count = orbitBounds.Width * orbitBounds.Height;
        if (orbitPixels?.Length != count || orbitMask == null)
        {
            orbitPixels = new byte[count];
            orbitMask = new byte[count];
        }
        else
            Array.Clear(orbitMask); // Disk geometry or angle may have changed.
        orbit = device.CreateTexture2D(
            new Texture2DDescription(
                Format.R8_UNorm,
                (uint)orbitBounds.Width,
                (uint)orbitBounds.Height,
                1,
                1,
                BindFlags.ShaderResource
            )
        );
        orbitView = device.CreateShaderResourceView(orbit);
        state.OrbitX = orbitBounds.X;
        state.OrbitY = orbitBounds.Y;
        state.OrbitW = orbitBounds.Width;
        state.OrbitH = orbitBounds.Height;
        UpdateOrbit(0);
    }

    void UploadBitmap(Bitmap image, ID3D11Texture2D texture)
    {
        using var copy = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(copy))
        {
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            g.DrawImageUnscaled(image, 0, 0);
        }
        var bits = copy.LockBits(
            new Rectangle(0, 0, copy.Width, copy.Height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb
        );
        try
        {
            context.UpdateSubresource(texture, 0, null, bits.Scan0, (uint)bits.Stride, 0);
        }
        finally
        {
            copy.UnlockBits(bits);
        }
    }

    internal void ShowPoster()
    {
        bloomDirty = true;
        context.PSSetShaderResource(0, null!);
        using var image = new Bitmap(
            Path.Combine(assets, (settings.Top ? "top" : "edge") + "-preview.jpg")
        );
        UploadBitmap(image, source);
    }

    // Media Foundation writes the texture through its DXGI surface.
    internal void VideoFrameChanged() => bloomDirty = true;

    internal IDXGISurface MediaSurface() => source.QueryInterface<IDXGISurface>();

    internal string TakeRocks() => Rocks.Snapshot();

    internal void ReturnRocks(string? snapshot) => Rocks.Return(snapshot);

    internal void UnpinRocks() => rocks?.Unpin();

    // Retain the same projected field and orbital phase across desktop changes.
    // A resume can invalidate static content without changing any settings.
    internal void RestoreEnvironment()
    {
        bloomDirty = true;
        context.PSSetShaderResource(2, null!);
        context.UpdateSubresource(backgroundPixels, background, 0, (uint)width);
        context.PSSetShaderResource(4, null!);
        context.UpdateSubresource(NativeSpaceAssets.Nebula(), nebula, 0, 384 * 4);
        rocks?.RestoreAtlas();
        lastOrbit = -1;
        lastTime = -1;
    }

    double uploadedPhase = double.NaN;

    void UpdateOrbit(double seconds)
    {
        if (
            orbit == null
            || orbitPixels == null
            || orbitMask == null
            || lastOrbit >= 0 && (uploadedPhase == orbitPhase || seconds - lastOrbit < 1d / 30)
        )
            return;
        lastOrbit = seconds;
        uploadedPhase = orbitPhase;
        raster.DrawAlpha(
            orbitPixels,
            settings.Stars,
            state.Disk,
            settings.Top,
            settings.Angle,
            settings.Span,
            true,
            true,
            true,
            orbitPhase,
            orbitBounds,
            orbitMask
        );
        context.PSSetShaderResource(3, null!);
        context.UpdateSubresource(orbitPixels, orbit, 0, (uint)orbitBounds.Width);
    }
}
