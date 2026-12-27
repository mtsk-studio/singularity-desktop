using System.Diagnostics;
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

internal sealed class NativeDevourSurface : Control
{
    readonly Action<string> message;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 8 };
    readonly Stopwatch clock = Stopwatch.StartNew();
    ID3D11Device? dev;
    ID3D11DeviceContext? ctx;
    IDXGISwapChain1? chain;
    ID3D11RenderTargetView? target;
    NativeCinematicScene? scene;
    IDXGISurface? surface;
    IMFDXGIDeviceManager? manager;
    IMFMediaEngine? player;
    MFByteStream? stream;
    string phase = "idle";
    double start,
        next,
        rate,
        seek,
        preparedAt,
        lastVideo;
    bool mf,
        playing,
        joined,
        disposed;
    volatile bool canPlay,
        mediaError;
    int generation;

    internal NativeDevourSurface(Action<string> receive)
    {
        message = receive;
        Dock = DockStyle.Fill;
        BackColor = Color.Black;
        SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint, true);
        timer.Tick += (s, e) =>
        {
            try
            {
                Tick();
            }
            catch (Exception ex)
            {
                Clear();
                message("error:native cinematic " + ex.Message);
            }
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (scene == null)
            e.Graphics.Clear(Color.Black);
    }

    static JsonElement Get(JsonElement q, string key) =>
        q.ValueKind == JsonValueKind.Object && q.TryGetProperty(key, out var v) ? v : default;

    static double Num(JsonElement q, string key, double def) =>
        Get(q, key).ValueKind == JsonValueKind.Number ? Get(q, key).GetDouble() : def;

    static bool Bool(JsonElement q, string key) => Get(q, key).ValueKind == JsonValueKind.True;

    internal void Prepare(JsonElement q, Bitmap shot)
    {
        Clear();
        try
        {
            var s = SceneSettings.Parse(q.GetRawText());
            var disc = Get(q, "disc");
            var config = new NativeCinematicTimeline.Settings(
                Num(q, "devourSpeed", 100),
                Num(q, "devourBlast", 1),
                Num(q, "shutdownMs", 8000),
                3000
            )
            {
                Shutdown = Bool(q, "shutdown"),
                Style = s.Style,
                SizePercent = s.Size,
                RotationDegrees = s.Rotation,
                DiscSpanPercent = s.DiscSpan,
                Vibration = s.Vibration,
                ForegroundCoversCenter = Bool(q, "foregroundCoversCenter"),
                ForegroundHasLargeWindow = Bool(q, "foregroundHasLargeWindow"),
            };
            D3D11CreateDevice(
                    IntPtr.Zero,
                    DriverType.Hardware,
                    DeviceCreationFlags.BgraSupport | DeviceCreationFlags.VideoSupport,
                    new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 },
                    out ID3D11Device d,
                    out _,
                    out ID3D11DeviceContext c
                )
                .CheckError();
            dev = d;
            ctx = c;
            using (var mt = d.QueryInterface<ID3D11Multithread>())
                mt.SetMultithreadProtected(true);
            using var dx = d.QueryInterface<IDXGIDevice>();
            using var adapter = dx.GetAdapter();
            using var factory = adapter.GetParent<IDXGIFactory2>();
            chain = factory.CreateSwapChainForHwnd(
                d,
                Handle,
                new SwapChainDescription1
                {
                    Width = (uint)shot.Width,
                    Height = (uint)shot.Height,
                    Format = Format.B8G8R8A8_UNorm,
                    SampleDescription = new SampleDescription(1, 0),
                    BufferUsage = Usage.RenderTargetOutput,
                    BufferCount = 2,
                    Scaling = Scaling.Stretch,
                    SwapEffect = SwapEffect.FlipDiscard,
                    AlphaMode = AlphaMode.Ignore,
                }
            );
            using (var b = chain.GetBuffer<ID3D11Texture2D>(0))
                target = d.CreateRenderTargetView(b);
            string assets = Path.Combine(AppContext.BaseDirectory, "WebWallpaper");
            scene = new NativeCinematicScene(
                d,
                c,
                assets,
                Path.Combine(AppContext.BaseDirectory, "NativeShaders"),
                shot,
                s,
                config,
                disc,
                Get(q, "rocks"),
                Get(q, "rockWindows"),
                Bool(q, "suppressRocks")
            );
            scene.WarmRupture();
            phase = "preparing";
            preparedAt = clock.Elapsed.TotalSeconds;
            if (scene.Kind == "video")
            {
                MFStartup().CheckError();
                mf = true;
                manager = MFCreateDXGIDeviceManager();
                manager.ResetDevice(d);
                surface = scene.VideoSurface();
                var tag =
                    Get(disc, "tag").ValueKind == JsonValueKind.String
                        ? Get(disc, "tag").GetString()
                        : "smooth";
                if (tag is not ("quarter" or "half" or "smooth" or "original"))
                    tag = "smooth";
                string file = Path.Combine(
                    assets,
                    (s.Top ? "top" : "edge")
                        + (tag == "original" ? "-fast.webm" : "-" + tag + ".mp4")
                );
                rate =
                    Math.Clamp(Num(q, "playbackSpeed", 100), 25, 200)
                    / 100d
                    * (
                        tag == "quarter" ? 4
                        : tag == "half" ? 2
                        : 1
                    );
                seek = Math.Clamp(Num(disc, "phase", 0), 0, .999);
                int token = ++generation;
                using var mfFactory = new IMFMediaEngineClassFactory();
                using var a = MFCreateAttributes(2);
                a.VideoOutputFormat = Format.B8G8R8A8_UNorm;
                a.DxgiManager = manager;
                player = mfFactory.CreateInstance(MediaEngineCreateFlags.None, a, (e, p1, p2) =>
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
            }
            timer.Start();
        }
        catch
        {
            Clear();
            throw;
        }
    }

    internal void Receive(JsonElement q)
    {
        switch (Get(q, "type").GetString())
        {
            case "start":
                if (phase == "prepared")
                {
                    phase = "absorb";
                    start = clock.Elapsed.TotalSeconds;
                }
                break;
            case "restore":
                if (phase == "void")
                {
                    phase = "restore";
                    start = clock.Elapsed.TotalSeconds;
                    joined = false;
                }
                break;
            case "shutdown-final":
                if (phase == "void")
                {
                    phase = "shutdown-final";
                    start = clock.Elapsed.TotalSeconds;
                }
                break;
            case "clear":
                Clear();
                break;
            case "audio-fallback":
                if (Bool(q, "soundEnabled"))
                {
                    Clear();
                    message("error:native audio unavailable");
                }
                break;
        }
    }

    void Tick()
    {
        if (scene == null || target == null || chain == null)
            return;
        double now = clock.Elapsed.TotalSeconds;
        if (mediaError)
            throw new InvalidOperationException("Media Foundation cinematic video decode failed.");
        bool frame = false;
        if (player != null)
        {
            if (!playing && canPlay)
            {
                player.PlaybackRate = rate;
                if (seek > 0 && double.IsFinite(player.Duration) && player.Duration > 0)
                    player.CurrentTime = seek * player.Duration;
                player.Play().CheckError();
                playing = true;
                lastVideo = now;
            }
            if (playing && player.OnVideoStreamTick(out long stamp) && stamp != long.MinValue)
            {
                player.TransferVideoFrame(surface!, null, new RawRect(0, 0, 1440, 1440), null);
                scene.VideoReady();
                lastVideo = now;
                frame = true;
            }
            if (now - (playing ? lastVideo : preparedAt) > 9)
                throw new TimeoutException("Cinematic video frame timed out.");
        }
        if (phase == "preparing")
        {
            if (player != null && !frame)
                return;
            scene.Draw(target, "prepared", 0, now);
            chain.Present(0, PresentFlags.None).CheckError();
            phase = "prepared";
            message("prepared:Direct3D 11 native");
            return;
        }
        if (phase is "prepared" or "done" or "idle" || now < next)
            return;
        next = now + 1d / 60;
        var sample = scene.Draw(target, phase, now - start, now);
        chain.Present(1, PresentFlags.None).CheckError();
        if (phase == "absorb" && sample.EnterVoid)
        {
            phase = "void";
            start = now;
            message("void");
            return;
        }
        if (phase == "restore")
        {
            double t = sample.MatterRestoreSeconds ?? 0;
            if (!joined && t >= 19.3)
            {
                joined = true;
                message("joined");
            }
            if (t >= 20)
            {
                phase = "done";
                var front = scene.FrontRocks();
                var rocks = scene.RockSnapshot();
                if (front != null)
                    message("rocks-front:" + front);
                if (rocks != null)
                    message("rocks-return:" + rocks);
                message("restored");
                return;
            }
        }
        if (phase == "shutdown-final" && sample.ShutdownFinished)
        {
            phase = "done";
            message("shutdown-finished");
        }
    }

    void Clear()
    {
        timer.Stop();
        phase = "idle";
        ++generation;
        try
        {
            player?.Shutdown();
        }
        catch { }
        player?.Dispose();
        player = null;
        stream?.Dispose();
        stream = null;
        playing = canPlay = mediaError = joined = false;
        next = 0;
        ctx?.ClearState();
        surface?.Dispose();
        surface = null;
        scene?.Dispose();
        scene = null;
        target?.Dispose();
        target = null;
        chain?.Dispose();
        chain = null;
        manager?.Dispose();
        manager = null;
        ctx?.Flush();
        ctx?.Dispose();
        ctx = null;
        dev?.Dispose();
        dev = null;
        if (mf)
        {
            MFShutdown();
            mf = false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            Clear();
            timer.Dispose();
        }
        base.Dispose(disposing);
    }
}
