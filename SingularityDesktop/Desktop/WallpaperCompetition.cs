using System.Diagnostics;

namespace SingularityDesktop;

internal static class WallpaperCompetition
{
    static readonly object gate = new();
    static readonly Dictionary<int, (string Path, DateTime Started, long Checked)> stopped = new();
    static System.Threading.Timer? timer;

    // Serialize external commands off the UI thread. On deactivation the queued
    // release runs after any in-flight scan, before a later activation can stop playback.
    static Task worker = Task.CompletedTask;
    static bool queued,
        active;
    static long lastForced,
        activeSince;
    static int generation;

    static void Enqueue(Action work)
    {
        worker = worker.ContinueWith(
            _ =>
            {
                try
                {
                    work();
                }
                catch (Exception ex)
                {
                    Program.LogUnhandled("Wallpaper Engine integration", ex);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default
        );
    }

    internal static void Start()
    {
        lock (gate)
        {
            if (active)
                return;
            active = true;
            fastPolling = true;
            activeSince = Environment.TickCount64;
            lastForced = 0;
            timer = new System.Threading.Timer(_ => Schedule(false), null, 0, 750);
        }
    }

    internal static void Reassert() => Schedule(true);

    static void Schedule(bool force)
    {
        lock (gate)
        {
            long now = Environment.TickCount64;
            if (!active || queued || force && now - lastForced < 3000)
                return;
            if (force)
                lastForced = now;
            queued = true;
            int token = generation;
            long since = activeSince;
            Enqueue(() =>
            {
                try
                {
                    if (token == Volatile.Read(ref generation))
                        Scan(force, since, token);
                }
                finally
                {
                    lock (gate)
                    {
                        if (token == generation)
                            queued = false;
                    }
                }
            });
        }
    }

    static void Scan(bool force, long since, int token)
    {
        using var self = Process.GetCurrentProcess();
        int session = self.SessionId;
        foreach (string name in new[] { "wallpaper32", "wallpaper64" })
        {
            foreach (var proc in Process.GetProcessesByName(name))
                using (proc)
                {
                    try
                    {
                        if (
                            token != Volatile.Read(ref generation)
                            || proc.SessionId != session
                            || proc.HasExited
                        )
                            continue;
                        string? path = proc.MainModule?.FileName;
                        if (
                            path == null
                            || !string.Equals(
                                Path.GetFileName(Path.GetDirectoryName(path)),
                                "wallpaper_engine",
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                            continue;
                        DateTime started = proc.StartTime;
                        if (
                            stopped.TryGetValue(proc.Id, out var prior)
                            && prior.Started == started
                            && !force
                            && Environment.TickCount64 - prior.Checked
                                < (Environment.TickCount64 - since < 20000 ? 1500 : 15000)
                        )
                            continue;
                        bool initial =
                            !stopped.TryGetValue(proc.Id, out var known)
                            || known.Started != started;
                        bool paused = (initial || force) && Command(path, "pause");
                        if (Command(path, "stop") || paused)
                        {
                            bool first = !stopped.ContainsKey(proc.Id);
                            stopped[proc.Id] = (path, started, Environment.TickCount64);
                            if (first || force)
                                Program.LogUnhandled(
                                    "Wallpaper Engine control acknowledged (PID " + proc.Id + ")",
                                    null
                                );
                        }
                    }
                    catch (Exception ex)
                    {
                        Program.LogUnhandled("Wallpaper competitor check", ex);
                    }
                }
        }

        if (Environment.TickCount64 - since >= 20000)
            lock (gate)
            {
                if (generation == token && timer != null && fastPolling)
                {
                    timer.Change(5000, 5000);
                    fastPolling = false;
                }
            }
    }

    static bool fastPolling;

    static bool Command(string path, string verb)
    {
        try
        {
            using var proc = Process.Start(
                new ProcessStartInfo(path, "-control " + verb)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(path)!,
                }
            );
            return proc != null && proc.WaitForExit(2500) && proc.ExitCode == 0;
        }
        catch (Exception ex)
        {
            Program.LogUnhandled("Wallpaper Engine " + verb, ex);
            return false;
        }
    }

    internal static void Stop(bool resume, bool exiting = true)
    {
        Task completion;
        lock (gate)
        {
            if (active)
            {
                active = false;
                timer?.Dispose();
                timer = null;
                Interlocked.Increment(ref generation);
                queued = false;
                Enqueue(() => Release(resume));
            }
            completion = worker;
        }
        if (exiting && !completion.Wait(3000))
            Program.LogUnhandled("Wallpaper Engine release still pending at exit", null);
    }

    static void Release(bool resume)
    {
        try
        {
            if (!resume)
                return;
            foreach (var (pid, info) in stopped)
            {
                try
                {
                    using var proc = Process.GetProcessById(pid);
                    if (
                        !proc.HasExited
                        && proc.StartTime == info.Started
                        && string.Equals(
                            proc.MainModule?.FileName,
                            info.Path,
                            StringComparison.OrdinalIgnoreCase
                        )
                        && Command(info.Path, "play")
                    )
                        Program.LogUnhandled("Wallpaper Engine playback released", null);
                }
                catch (ArgumentException)
                { /* original process already exited */
                }
                catch (Exception ex)
                {
                    Program.LogUnhandled("Wallpaper Engine release", ex);
                }
            }
        }
        finally
        {
            stopped.Clear();
        }
    }
}
