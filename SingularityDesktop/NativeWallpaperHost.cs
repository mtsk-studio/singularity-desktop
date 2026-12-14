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

// Experimental native wallpaper only; compatibility host retains the existing
// effect and procedural paths. No power or desktop-icon mutations here.
internal sealed class NativeWallpaperHost : Form, IWallpaperRenderer
{
    readonly string device;
    readonly Rectangle bounds;
    readonly Action<string> report;
    readonly Action<string> failed;
    readonly Action<string> adaptive;
    readonly Action<long> arrival;
    readonly Func<bool> canWriteFallback;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 8 };
    readonly Stopwatch clock = Stopwatch.StartNew();
    ID3D11Device? dev;
    ID3D11DeviceContext? ctx;
    IDXGISwapChain1? chain;
    ID3D11RenderTargetView? target;
    SceneCompositor? scene;
    NativeGravityLayer? gravity;
    IDXGISurface? surface;
    IMFDXGIDeviceManager? manager;
    IMFMediaEngine? player;
    VideoStallGuard? stallGuard;
    internal int StallPauses { get; private set; }
    internal long DecodedFrames { get; private set; }
    MFByteStream? stream;
    SceneSettings state = new();
    string file = "",
        latest = "";
    double rate,
        frameAt,
        lastFrame,
        mediaStart;
    long layerAt,
        fallbackAt;
    SceneSettings? fallbackKey,
        writtenKey;
    int generation;
    volatile bool canPlay,
        mediaError;
    bool waitForInputDesktop,
        firstLive,
        mediaInitialized,
        started,
        paused,
        dirty = true,
        disposed,
        parked,
        attached,
        mf,
        hidden,
        poster,
        failedOnce;
    IntPtr parent;

    // Offscreen verification uses the production swap chain without taking over Explorer.
    readonly bool Detached;
    internal bool HasLiveFrame => firstLive;
    internal bool HasDecodedVideo => player != null && started && !poster;
    internal int TimerInterval => timer.Interval;

    public bool Ready => attached && !disposed && !parked && !failedOnce;
    public string RenderStatus => Ready ? "Native Direct3D 11" : "Native initializing";
    public string ActiveAdapter { get; private set; } = "";
    public string GpuDetails { get; private set; } = "";
    readonly GpuQualityProbe probe = new();
    readonly Func<string, bool> canAllocate;
    ID3D11Query? timing, beforeDisc, afterDisc;
    bool pendingTiming, timingUnavailable;
    double gpuSeconds;
    bool softwareAdapter;

    // An automatic software fallback shares CPU time with Explorer, decoding,
    // the input loop and desktop recovery. Leave time for those between frames.
    internal static int FrameTimer(bool idle, bool software) => idle ? 125 : software ? 66 : 8;

    internal static bool SlowFrame(double seconds, int fps) =>
        seconds > GpuQualityProbe.Budget(fps);

    static string Assets => Path.Combine(AppContext.BaseDirectory, "WebWallpaper");

    public NativeWallpaperHost(
        string device,
        Rectangle bounds,
        Action<string> report,
        Action<string> failed,
        Func<bool> canWriteFallback,
        Action<long> arrival,
        Action<string> adaptive,
        bool detached = false
    )
    {
        Detached = detached;
        this.device = device;
        canAllocate = CanAllocate;
        this.bounds = bounds;
        this.report = report;
        this.failed = failed;
        this.arrival = arrival;
        this.adaptive = adaptive;
        this.canWriteFallback = canWriteFallback;
        Text = "Singularity Direct3D wallpaper";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(-10000, -10000, bounds.Width, bounds.Height);
        BackColor = Color.Black;
        timer.Tick += (s, e) =>
        {
            try
            {
                TickFrame();
            }
            catch (Exception ex)
            {
                if (!attached && !DesktopIntegration.IsInteractiveDesktop())
                {
                    try
                    {
                        ReleaseGraphics();
                        waitForInputDesktop = true;
                        report("Native prewarm deferred until interactive desktop: " + ex.Message);
                    }
                    catch (Exception release)
                    {
                        Fail(release);
                    }
                }
                else
                    Fail(ex);
            }
        };
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x80 | 0x20;
            return p;
        }
    }

    public Task StartAsync()
    {
        if (disposed)
            return Task.CompletedTask;
        timer.Start();
        return Task.CompletedTask;
    }

    static bool ShellReady() =>
        DesktopIntegration.IsInteractiveDesktop() && Native.ListView() != IntPtr.Zero;

    void Initialize()
    {
        var startupClock = Stopwatch.StartNew();
        report("Native startup: device initialization started.");
        using var selectedFactory = Vortice.DXGI.DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        var selection = GraphicsAdapters.Find(state.GpuAdapter);
        IDXGIAdapter1? selected = null;
        if (selection != null)
            selectedFactory.EnumAdapters1((uint)selection.Index, out selected).CheckError();
        using (selected)
        {
            D3D11CreateDevice(
                    selected?.NativePointer ?? IntPtr.Zero,
                    selected != null ? DriverType.Unknown
                        : state.GpuAdapter == "cpu" ? DriverType.Warp
                        : DriverType.Hardware,
                    DeviceCreationFlags.BgraSupport
                        | (
                            state.GpuAdapter == "cpu"
                                ? DeviceCreationFlags.None
                                : DeviceCreationFlags.VideoSupport
                        ),
                    new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 },
                    out ID3D11Device created,
                    out FeatureLevel level,
                    out ID3D11DeviceContext context
                )
                .CheckError();
            dev = created;
            ctx = context;
            GpuDetails = "";
        }
        var d = dev!;
        var c = ctx!;
        dev = d;
        ctx = c;
        using (var mt = d.QueryInterface<ID3D11Multithread>())
            mt.SetMultithreadProtected(true);
        using var dx = d.QueryInterface<IDXGIDevice>();
        using var adapter = dx.GetAdapter();
        using var factory = adapter.GetParent<IDXGIFactory2>();
        var description = adapter.Description;
        ActiveAdapter = description.Description;
        softwareAdapter = description.VendorId == 0x1414 && description.DeviceId == 0x8c;
        Show();
        report("Native startup: device created in " + startupClock.ElapsedMilliseconds + " ms.");
        chain = factory.CreateSwapChainForHwnd(
            d,
            Handle,
            new SwapChainDescription1
            {
                Width = (uint)bounds.Width,
                Height = (uint)bounds.Height,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                BufferUsage = Usage.RenderTargetOutput,
                BufferCount = 2,
                Scaling = Scaling.Stretch,
                SwapEffect = SwapEffect.FlipDiscard,
                AlphaMode = AlphaMode.Ignore,
            }
        );
        using (var buffer = chain.GetBuffer<ID3D11Texture2D>(0))
            target = d.CreateRenderTargetView(buffer);
        scene = new SceneCompositor(
            d,
            c,
            Assets,
            Path.Combine(AppContext.BaseDirectory, "NativeShaders"),
            bounds.Width,
            bounds.Height,
            state,
            arrival,
            msg =>
            {
                try
                {
                    if (!disposed && IsHandleCreated)
                        BeginInvoke((Action)(() => report(msg)));
                }
                catch { }
            }
        );
        scene.ShowPoster();
        poster = true;
        dirty = true;
        scene.Draw(target!, clock.Elapsed.TotalSeconds, null);
        chain!.Present(0, PresentFlags.None).CheckError();
        if (Detached)
            attached = true;
        else if (ShellReady() && !EarlyWallpaper.HasFrame(device))
            AttachPresented("first poster");
        else
            report("Native startup: prepared poster offscreen; awaiting safe desktop handoff.");
        dirty = true;
    }

    void AttachPresented(string kind)
    {
        if (!Detached)
            parent = DesktopWallpaperLayer.Attach(Handle, bounds).Parent;
        attached = true;
        EarlyWallpaper.MarkLive(device);
        WallpaperCompetition.Reassert();
        report(
            "Native Direct3D wallpaper attached: "
                + ActiveAdapter
                + " ("
                + kind
                + ", "
                + clock.ElapsedMilliseconds
                + " ms since host creation)."
        );
    }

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

    long trimAt;

    void TickFrame()
    {
        if (disposed || parked || failedOnce)
            return;
        bool idle =
            state.Paused
            || (
                state.Static
                && !state.Active
                && !state.Hold
                && state.GravityStrength == 0
                && gravity == null
                && player == null
            );
        bool settled = idle && attached && firstLive && !dirty;
        timer.Interval = FrameTimer(settled, softwareAdapter);
        if (!settled || !state.Static || player != null || gravity != null)
            trimAt = 0;
        if (dev == null)
        {
            if (
                !DesktopIntegration.IsUserDesktop()
                || waitForInputDesktop && !DesktopIntegration.IsInteractiveDesktop()
            )
                return;
            Initialize();
            return;
        }
        long now = Environment.TickCount64;
        if (!Detached && attached && now >= layerAt)
        {
            layerAt = now + 250;
            if (!DesktopWallpaperLayer.Owns(Handle, parent, bounds))
            {
                parent = DesktopWallpaperLayer.Attach(Handle, bounds).Parent;
                dirty = true;
                scene?.RestoreEnvironment();
                WallpaperCompetition.Reassert();
            }
        }
        if (!mediaInitialized)
        {
            mediaInitialized = true;
            UpdateMedia();
            report("Native startup: live media initialization complete.");
        }
        if (mediaError)
            throw new InvalidOperationException("Native video decode failed.");
        double time = clock.Elapsed.TotalSeconds;
        if (player != null)
        {
            if (!started && canPlay)
            {
                player.PlaybackRate = rate;
                player.Play().CheckError();
                started = true;
            }
            if (!started && time - mediaStart > 12 && (attached || ShellReady()))
                throw new TimeoutException("Native video startup timed out.");
            if (started && !paused && !state.Paused)
            {
                stallGuard ??= new VideoStallGuard(player);
                if (stallGuard.Heartbeat())
                {
                    StallPauses++;
                    paused = true;
                }
            }
            if (started && paused != state.Paused)
            {
                paused = state.Paused;
                if (paused)
                {
                    stallGuard?.Dispose();
                    stallGuard = null;
                    player.Pause().CheckError();
                }
                else
                {
                    player.Play().CheckError();
                    lastFrame = time;
                }
            }
            if (
                started
                && !paused
                && player.OnVideoStreamTick(out long stamp)
                && stamp != long.MinValue
            )
            {
                player.TransferVideoFrame(surface!, null, new RawRect(0, 0, 1440, 1440), null);
                scene!.VideoFrameChanged();
                DecodedFrames++;
                poster = false;
                dirty = true;
                lastFrame = time;
            }
            if (
                started
                && !paused
                && time - Math.Max(lastFrame, mediaStart) > 12
                && (attached || ShellReady())
            )
                throw new TimeoutException("Native video stopped presenting.");
        }
        if (!Detached && !attached && ShellReady())
        {
            if (!EarlyWallpaper.HasFrame(device))
                AttachPresented("poster recovery");
            dirty = true;
        }
        scene?.TrimEffects(time);
        if (
            !state.Paused
            && (
                gravity != null
                || state.Motion
                || state.SpaceDebris && !state.Static
                || state.Active
                || state.Hold
                || state.GravityStrength > 0
            )
        )
            dirty = true;
        if (dirty && time >= frameAt)
        {
            Draw(time);
            var interval = 1d / Math.Clamp(state.RenderFps, 15, 240);
            frameAt = gravity == null || time - frameAt >= interval
                ? time + interval : frameAt + interval;
        }
        if (
            attached
            && firstLive
            && !hidden
            && !state.Active
            && !state.Hold
            && state.GravityStrength == 0
            && now >= fallbackAt
            && fallbackKey != writtenKey
            && !Detached
            && canWriteFallback()
        )
        {
            fallbackAt = now + 5000;
            try
            {
                var png = ReadFrame(false);
                EarlyWallpaper.Save(device, bounds, state, png);
                DesktopIntegration.ApplyFallback(png, bounds);
                writtenKey = fallbackKey;
                report("Native static fallback synchronized.");
            }
            catch (Exception ex)
            {
                report("Native fallback deferred: " + ex.Message);
            }
        }
        // Drop driver scratch allocations once after sustained static playback.
        // Keep the swap chain and the environment textures for the next frame.
        if (settled && state.Static && player == null && gravity == null && !dirty)
        {
            if (trimAt == 0)
                trimAt = now + 1500;
            else if (now >= trimAt)
            {
                trimAt = long.MaxValue;
                using var idleDevice = dev.QueryInterfaceOrNull<IDXGIDevice3>();
                if (idleDevice != null)
                {
                    ctx!.ClearState();
                    idleDevice.Trim();
                }
            }
        }
    }

    int GravityDisplay =>
        (int)
            Math.Ceiling(
                state.Disk(bounds.Width, bounds.Height)
                    * 50
                    / 44
                    * Math.Clamp(DeviceDpi / 96d, 1, 2)
            );

    void Draw(double time)
    {
        scene!.Draw(target!, time, RenderDisc(time));
        chain!.Present(1, PresentFlags.None).CheckError();
        dirty = false;
        UpdateGraphicsStatus(time);
        if (
            !firstLive
            && (attached || ShellReady())
            && (
                state.Static
                || !state.HoleEnabled
                || gravity?.Completed > 0
                || gravity == null && !poster
            )
        )
        {
            if (!attached)
                AttachPresented("first usable frame");
            firstLive = true;
            report(
                "Native startup: first live frame presented ("
                    + clock.ElapsedMilliseconds
                    + " ms since host creation)."
            );
        }
    }

    void UpdateGraphicsStatus(double time)
    {
        if (gravity == null)
        {
            GpuDetails = state.HoleEnabled
                ? (state.Static ? "Static image" : "Video (lightweight) | 1440 x 1440 source")
                : "Space environment only";
            return;
        }
        var pixels = gravity.Completed == 0 ? 0 : gravity.EffectivePixels;
        GpuDetails = pixels <= 0 ? "Preparing real-time render..."
            : $"{(probe.Testing ? "Testing" : "Live render")}: {pixels} x {pixels}";
        var decision = probe.Observe(time, gravity.Completed, state.RenderFps,
            state.Paused || state.Active || state.Hold || hidden || state.BatteryRestricted
                || (state.LightSpeed == 0 && !probe.Testing),
            gpuSeconds, canAllocate);
        if (decision != null) adaptive(decision);
    }

    bool CanAllocate(string quality)
    {
        if (softwareAdapter || gpuSeconds <= 0) return false;
        using var dx = dev!.QueryInterface<IDXGIDevice>();
        using var adapter = dx.GetAdapter();
        using var memory = adapter.QueryInterfaceOrNull<IDXGIAdapter3>();
        if (memory == null) return quality == "4k";
        try
        {
            var usage = memory.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local);
            ulong side = (ulong)NativeGravityLayer.Tier(quality).Pixels;
            // RGBA mip chain, output, lookup and driver headroom.
            ulong display = Math.Min(side, (ulong)Math.Max(256, GravityDisplay));
            ulong bytes = side * side * 6 + display * display * 4 + 32UL * 1024 * 1024;
            return usage.Budget > usage.CurrentUsage + bytes;
        }
        catch (SharpGen.Runtime.SharpGenException) { return false; }
    }

    void ReleaseTiming()
    {
        timing?.Dispose();
        beforeDisc?.Dispose();
        afterDisc?.Dispose();
        timing = beforeDisc = afterDisc = null;
        pendingTiming = false;
        gpuSeconds = 0;
    }

    unsafe bool TryTiming<T>(ID3D11Query query, out T value) where T : unmanaged
    {
        T sample = default;
        var result = ctx!.GetData(query, (IntPtr)(&sample), (uint)sizeof(T), AsyncGetDataFlags.DoNotFlush);
        value = sample;
        return result.Code == 0;
    }

    ID3D11ShaderResourceView? RenderDisc(double time)
    {
        if (gravity == null) return null;
        if (gravity.LiveQuality != probe.Quality)
        {
            ReleaseTiming();
            gravity.LiveQuality = probe.Quality;
        }
        gravity.Probing = probe.Testing;
        if (!probe.NeedsTiming || timingUnavailable || state.Paused)
        {
            if (!probe.NeedsTiming && timing != null) ReleaseTiming();
            return gravity.Render(state, time, GravityDisplay);
        }

        // Read GPU timestamps without waiting for the driver or including VSync.
        // A missing measurement prevents promotion to large render targets.
        if (timing == null)
        {
            try
            {
                timing = dev!.CreateQuery(new QueryDescription(QueryType.TimestampDisjoint));
                beforeDisc = dev.CreateQuery(new QueryDescription(QueryType.Timestamp));
                afterDisc = dev.CreateQuery(new QueryDescription(QueryType.Timestamp));
            }
            catch (SharpGen.Runtime.SharpGenException)
            {
                ReleaseTiming();
                timingUnavailable = true;
                return gravity.Render(state, time, GravityDisplay);
            }
        }
        if (pendingTiming)
        {
            if (!TryTiming(timing, out QueryDataTimestampDisjoint clockData)
                || !TryTiming(beforeDisc!, out ulong start) || !TryTiming(afterDisc!, out ulong end))
                return gravity.Render(state, time, GravityDisplay);
            pendingTiming = false;
            if (!clockData.Disjoint && clockData.Frequency > 0 && end > start)
            {
                double seconds = (end - start) / (double)clockData.Frequency;
                gpuSeconds = gpuSeconds == 0 ? seconds : .5 * (gpuSeconds + seconds);
            }
        }

        if (gravity.Completed == 0) return gravity.Render(state, time, GravityDisplay);
        int previous = gravity.Completed;
        ctx!.Begin(timing);
        ctx.End(beforeDisc!);
        try { return gravity.Render(state, time, GravityDisplay); }
        finally
        {
            ctx.End(afterDisc!);
            ctx.End(timing);
            pendingTiming = gravity.Completed > previous;
        }
    }

    void Fail(Exception ex)
    {
        if (failedOnce || disposed)
            return;
        failedOnce = true;
        timer.Stop();
        report("Native renderer compatibility fallback: " + ex.Message);
        failed(ex.Message);
    }

    public void Publish(string json) => PublishScene(json, null);

    internal void PublishScene(string json, SceneSettings? parsed)
    {
        if (disposed || json == latest)
            return;
        timer.Interval = 8;
        latest = json;
        try
        {
            var next = parsed ?? SceneSettings.Parse(json);
            var old = state;
            state = next;
            var key = next with
            {
                Events = default,
                Active = false,
                Hold = false,
                Session = "",
                SoundEnabled = false,
                SoundVolume = 0,
                Vibration = false,
                DynamicGravity = false,
                TopSpeed = 100,
                EdgeSpeed = 100,
                TopStarSpeed = 100,
                EdgeStarSpeed = 100,
                LightSpeed = 100,
                GravityStrength = 0,
                GravityX = 0,
                GravityY = 0,
                RenderPaused = false,
                RenderFps = 60,
            };
            if (key != fallbackKey)
            {
                fallbackKey = key;
                fallbackAt = Environment.TickCount64 + 800;
            }
            if (scene == null)
                return;
            if (next.Top != old.Top)
                poster = false;
            if (next with { Events = default } != old with { Events = default })
            {
                scene.Apply(state);
                if (old.Paused != next.Paused || old.RenderFps != next.RenderFps
                    || old.Active != next.Active || old.Hold != next.Hold)
                    probe.ResetWindow(gravity?.Completed ?? 0);
                if (old.Paused && !next.Paused)
                    scene.RestoreEnvironment();
                UpdateMedia();
                dirty = true;
            }
            else if (next.Active || old.Active || next.Hold || old.Hold)
            {
                scene.ApplyEffects(state);
                dirty = true;
            }
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    byte[] ReadFrame(bool clean)
    {
        if (scene == null || ctx == null || dev == null || target == null)
            throw new InvalidOperationException("Native surface unavailable.");
        // Read an offscreen render target, not the current desktop; no visible flash.
        int w = bounds.Width,
            h = bounds.Height;
        using var render = dev.CreateTexture2D(
            new Texture2DDescription(
                Format.B8G8R8A8_UNorm,
                (uint)w,
                (uint)h,
                1,
                1,
                BindFlags.RenderTarget
            )
        );
        using var rt = dev.CreateRenderTargetView(render);
        using var staging = dev.CreateTexture2D(
            new Texture2DDescription(
                Format.B8G8R8A8_UNorm,
                (uint)w,
                (uint)h,
                1,
                1,
                BindFlags.None,
                ResourceUsage.Staging,
                CpuAccessFlags.Read
            )
        );
        try
        {
            if (clean)
                scene.SetHidden(true);
            scene.Draw(
                rt,
                clock.Elapsed.TotalSeconds,
                clean ? null : RenderDisc(clock.Elapsed.TotalSeconds)
            );
            ctx.CopyResource(staging, render);
        }
        finally
        {
            if (clean)
                scene.SetHidden(hidden);
        }
        using var bitmap = new Bitmap(w, h, PixelFormat.Format32bppRgb);
        var bits = bitmap.LockBits(
            new Rectangle(0, 0, w, h),
            ImageLockMode.WriteOnly,
            PixelFormat.Format32bppRgb
        );
        try
        {
            ctx.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out var mapped)
                .CheckError();
            try
            {
                var row = new byte[w * 4];
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(
                        IntPtr.Add(mapped.DataPointer, (int)(y * mapped.RowPitch)),
                        row,
                        0,
                        row.Length
                    );
                    Marshal.Copy(row, 0, IntPtr.Add(bits.Scan0, y * bits.Stride), row.Length);
                }
            }
            finally
            {
                ctx.Unmap(staging, 0);
            }
        }
        finally
        {
            bitmap.UnlockBits(bits);
        }
        using var ms = new MemoryStream();
        bitmap.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    public Task<string?> TakeDevourMatter() =>
        Task.FromResult<string?>(
            "data:image/png;base64," + Convert.ToBase64String(ReadFrame(true))
        );

    public Task<string?> TakeDevourDisc()
    {
        if (!state.HoleEnabled)
            return Task.FromResult<string?>(null);
        if (gravity != null && dev != null && ctx != null)
        {
            var png = scene!.ProceduralSnapshot(
                RenderDisc(clock.Elapsed.TotalSeconds)!
            );
            return Task.FromResult<string?>(
                JsonSerializer.Serialize(
                    new
                    {
                        kind = "gpu",
                        image = "data:image/png;base64," + Convert.ToBase64String(png),
                        extent = Math.Ceiling(state.Disk(bounds.Width, bounds.Height) * 50 / 44),
                        renderer = state.Renderer,
                    }
                )
            );
        }
        if (player == null || poster)
            return Task.FromResult<string?>(
                JsonSerializer.Serialize(new { kind = "static", renderer = state.Renderer })
            );
        var tag = Path.GetFileNameWithoutExtension(file).Split('-').Last();
        return Task.FromResult<string?>(
            JsonSerializer.Serialize(
                new
                {
                    kind = "video",
                    renderer = state.Renderer,
                    phase = player.CurrentTime / Math.Max(.001, player.Duration) % 1,
                    tag,
                }
            )
        );
    }

    public Task<string?> TakeDevourRocks()
    {
        if (scene == null || !state.SpaceDebris)
            return Task.FromResult<string?>(null);
        scene.UnpinRocks();
        var raw = scene.TakeRocks();
        if (raw == null)
            return Task.FromResult<string?>(null);
        using var doc = JsonDocument.Parse(raw);
        return Task.FromResult<string?>(
            JsonSerializer.Serialize(
                new
                {
                    field = doc.RootElement,
                    settings = new
                    {
                        stars = state.Stars,
                        spaceDebris = state.SpaceDebris,
                        debrisDensity = state.DebrisDensity,
                        debrisSize = state.DebrisSize,
                        debrisDrift = state.DebrisDrift,
                        radiusRatio = state.RadiusRatio,
                        batteryRestricted = state.BatteryRestricted,
                        renderer = state.Renderer,
                    },
                }
            )
        );
    }

    public Task ReturnDevourRocks(string? s)
    {
        scene?.ReturnRocks(s);
        return Task.CompletedTask;
    }

    public Task UnpinDevourRocks()
    {
        scene?.UnpinRocks();
        return Task.CompletedTask;
    }

    public async Task SetDevourHoleHidden(bool v)
    {
        hidden = v;
        scene?.SetHidden(v);
        dirty = true;
        if (attached)
            Draw(clock.Elapsed.TotalSeconds);
        await Task.Delay(90);
    }

    public void Park()
    {
        parked = true;
        timer.Stop();
        stallGuard?.Dispose();
        stallGuard = null;
        if (player != null && started)
            try
            {
                player.Pause();
                paused = true;
            }
            catch { }
        Hide();
    }

    public void Resume()
    {
        if (disposed || failedOnce)
            return;
        parked = false;
        probe.ResetWindow(gravity?.Completed ?? 0);
        scene?.RestoreEnvironment();
        dirty = true;
        if (dev != null)
        {
            Show();
            if (!Detached)
                parent = DesktopWallpaperLayer.Attach(Handle, bounds).Parent;
        }
        timer.Start();
    }

    void ReleaseGraphics()
    {
        StopMedia();
        ctx?.ClearState();
        if (gravity != null)
        {
            gravity.Dispose();
            gravity = null;
            probe.ResetWindow(0);
            ReleaseTiming();
        }
        scene?.Dispose();
        scene = null;
        target?.Dispose();
        target = null;
        chain?.Dispose();
        chain = null;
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
        mediaInitialized = firstLive = false;
        dirty = true;
        poster = true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            timer.Stop();
            timer.Dispose();
            ReleaseGraphics();
        }
        base.Dispose(disposing);
    }
}
