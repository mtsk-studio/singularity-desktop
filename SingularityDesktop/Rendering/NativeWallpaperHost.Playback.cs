using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using Singularity.NativeGpuVideo;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;
using static Vortice.Direct3D11.D3D11;
using static Vortice.MediaFoundation.MediaFactory;

namespace SingularityDesktop;

internal sealed partial class NativeWallpaperHost
{
    void UpdateMedia()
    {
        if (scene == null)
            return;
        bool procedural =
            state.Renderer is "procedural" or "auto" && !state.Static && state.HoleEnabled;
        if (procedural)
        {
            StopMedia();
            probe.Request(state.GpuQuality);
            gravity ??= new NativeGravityLayer(
                dev!,
                ctx!,
                Path.Combine(AppContext.BaseDirectory, "NativeShaders")
            );
            return;
        }
        if (gravity != null)
        {
            gravity.Dispose();
            gravity = null;
            probe.ResetWindow(0);
            ReleaseTiming();
        }
        bool staticMode = state.Static || !state.HoleEnabled;
        if (staticMode)
        {
            StopMedia();
            if (!poster)
            {
                scene.ShowPoster();
                poster = true;
            }
            return;
        }
        var next = state.Video(Assets);
        if (player != null && file == next.File)
        {
            if (rate != next.Rate)
            {
                rate = next.Rate;
                if (started)
                    player.PlaybackRate = rate;
            }
            return;
        }
        if (!mf)
        {
            MFStartup().CheckError();
            mf = true;
        }
        StopMedia();
        surface = scene.MediaSurface();
        manager = MFCreateDXGIDeviceManager();
        manager.ResetDevice(dev!).CheckError();
        file = next.File;
        rate = next.Rate;
        // A static frame already contains this view's poster. Reuse it until
        // the first decoded frame instead of decoding and uploading it again.
        if (!poster)
        {
            scene.ShowPoster();
            poster = true;
        }
        int token = ++generation;
        using var factory = new IMFMediaEngineClassFactory();
        using var a = MFCreateAttributes(2);
        a.VideoOutputFormat = Format.B8G8R8A8_UNorm;
        a.DxgiManager = manager!;
        player = factory.CreateInstance(MediaEngineCreateFlags.RealTimeMode, a, (e, p1, p2) =>
        {
            if (token != generation)
                return;
            if (e == MediaEngineEvent.CanPlay)
                canPlay = true;
            else if (e is MediaEngineEvent.Error or MediaEngineEvent.Abort)
                mediaError = true;
        });
        player.Muted = true;
        player.Loop = true;
        stream = new MFByteStream(file);
        using var ex = player.QueryInterface<IMFMediaEngineEx>();
        ex.SetSourceFromByteStream(stream, file);
        mediaStart = clock.Elapsed.TotalSeconds;
    }

    void StopMedia()
    {
        ++generation;
        stallGuard?.Dispose();
        stallGuard = null;
        try
        {
            player?.Shutdown();
        }
        catch { }
        player?.Dispose();
        player = null;
        try { stream?.Close(); }
        catch (Exception ex) { report("Closing video stream: " + ex.Message); }
        stream?.Dispose();
        stream = null;
        surface?.Dispose();
        surface = null;
        manager?.Dispose();
        manager = null;
        file = "";
        started = canPlay = mediaError = paused = false;
    }
}
