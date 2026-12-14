using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed class Wallpaper : IDisposable
{
    public readonly Scene View;
    public readonly Config Config;
    public readonly string Device;
    public readonly Rectangle Bounds,
        WorkingArea;
    readonly IWallpaperRenderer host;
    readonly Action<Wallpaper, string, bool> graphicsRecovery;
    string markerKey = "";
    readonly System.Windows.Forms.Timer tick = new() { Interval = 250 };
    bool disposed,
        wasPlaying;
    public readonly string AdapterKey,
        ResolvedAdapter;
    public string ActiveAdapter => host.ActiveAdapter;
    public string GpuDetails => host.GpuDetails;
    public bool Ready => host.Ready;
    public bool Disposed => disposed;
    public string RenderStatus => host.RenderStatus;

    public Task SetDevourHoleHidden(bool hidden) => host.SetDevourHoleHidden(hidden);

    public Task<string?> TakeDevourRocks() => host.TakeDevourRocks();

    public Task<string?> TakeDevourDisc() => host.TakeDevourDisc();

    public Task<string?> TakeDevourMatter() => host.TakeDevourMatter();

    public Task ReturnDevourRocks(string? state) => host.ReturnDevourRocks(state);

    public Task UnpinDevourRocks() => host.UnpinDevourRocks();

    public Wallpaper(
        Config c,
        Screen screen,
        bool primary,
        Action<string> report,
        Action<Wallpaper, long> arrival,
        Action<Wallpaper, string, bool> recover,
        Func<bool>? canWriteFallback = null
    )
    {
        graphicsRecovery = recover;
        Config = c;
        AdapterKey = c.GpuAdapter;
        Device = screen.DeviceName;
        ResolvedAdapter = GraphicsAdapters.Resolve(AdapterKey, Device);
        Bounds = screen.Bounds;
        WorkingArea = screen.WorkingArea;
        View = new(c, Bounds.Size, ResolvedAdapter);
        host = File.Exists(Path.Combine(AppContext.BaseDirectory, "native-renderer-trial.enabled"))
            ? new AdaptiveWallpaperHost(
                report,
                id => arrival(this, id),
                Device,
                Bounds,
                (why, balanced) => graphicsRecovery(this, why, balanced),
                ResolvedAdapter,
                canWriteFallback
            )
            : new StandaloneHost(
                report,
                id => arrival(this, id),
                Device,
                Bounds,
                (why, balanced) => graphicsRecovery(this, why, balanced),
                ResolvedAdapter,
                canWriteFallback
            );
        Publish();
        tick.Tick += (s, e) =>
        {
            bool playing = View.Playing || View.Hold;
            if (playing || wasPlaying)
                Publish();
            wasPlaying = playing;
        };
        tick.Start();
        _ = host.StartAsync();
    }

    public Point Local(Point p) => new(p.X - Bounds.X, p.Y - Bounds.Y);

    public Point Global(PointF p) =>
        new(Bounds.X + (int)Math.Round(p.X), Bounds.Y + (int)Math.Round(p.Y));

    public void Park()
    {
        View.Budget = View.Budget with { Paused = true };
        Publish();
        host.Park();
    }

    public void Resume()
    {
        host.Resume();
        UpdateBudget(false, false);
        Publish();
    }

    public void UpdateBudget(bool interaction, bool devour)
    {
        var b = PerformancePolicy.Calculate(Config, Bounds, interaction || View.Playing, devour);
        if (View.Budget != b)
        {
            View.Budget = b;
            Publish();
        }
    }

    public void SetGravity(Point p, double strength)
    {
        var l = Local(p);
        strength = Math.Clamp(strength, 0, 1);
        double x = Math.Clamp(l.X / (double)Bounds.Width, 0, 1),
            y = Math.Clamp(l.Y / (double)Bounds.Height, 0, 1);
        if (
            Math.Abs(View.GravityStrength - strength) < .025
            && (strength == 0 || Math.Abs(View.GravityX - x) + Math.Abs(View.GravityY - y) < .015)
        )
            return;
        View.GravityX = x;
        View.GravityY = y;
        View.GravityStrength = strength;
        Publish();
    }

    public void Publish()
    {
        if (disposed)
            return;
        var key = Config.Renderer + ":" + Config.Quality;
        if (markerKey != key)
        {
            GpuRecovery.Set(Device, Config.Renderer, Config.Quality);
            markerKey = key;
        }
        var json = View.StateJson();
        host.Publish(json);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        tick.Dispose();
        host.Dispose();
        GpuRecovery.Clear(Device);
    }
}
