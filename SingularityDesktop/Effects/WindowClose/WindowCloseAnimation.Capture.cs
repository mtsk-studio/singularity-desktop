using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SingularityDesktop;

internal sealed partial class WindowCloseAnimation
{
    void Prepare(IntPtr h, Point? clicked, int timeout)
    {
        if (
            h == IntPtr.Zero
            || h == GetShellWindow()
            || h == GetDesktopWindow()
            || !IsWindowVisible(h)
            || IsIconic(h)
        )
            return;
        uint thread = GetWindowThreadProcessId(h, out uint pid);
        if (pid == Environment.ProcessId || thread == 0 || pid == 0)
            return;
        if (GetWindowDisplayAffinity(h, out uint affinity) && affinity != 0)
            return;
        ObservePending();
        if (
            pending.Any(c =>
                c.ConfirmedAt < 0 && c.Window == h && c.Process == pid && c.Thread == thread
            )
        )
            return;
        if (
            pending.Count >= MaxWaiting
            || (overlay?.RetainedClothCount ?? 0) + pending.Count >= MaxWaiting + 1
        )
            return;
        Rectangle original = WindowBounds(h);
        Rectangle bounds = Rectangle.Intersect(original, Screen.FromHandle(h).Bounds);
        if (
            bounds.Width < 100
            || bounds.Height < 70
            || (long)bounds.Width * bounds.Height > 18000000
        )
            return;
        Point anchor = CloseAnchor(h, original, clicked);
        if (
            !bounds.Contains(anchor)
            || (long)bounds.Width * bounds.Height * 4
                > MaxWaitingBytes - waitingBytes - (overlay?.RetainedBytes ?? 0)
        )
            return;
        Bitmap? bmp = null;
        try
        {
            bool obscured = overlay != null && overlay.Bounds.IntersectsWith(bounds);
            bool foreground = GetForegroundWindow() == h;
            var cls = new System.Text.StringBuilder(96);
            GetClassName(h, cls, cls.Capacity);
            bool explorer = cls.ToString() is "CabinetWClass" or "ExploreWClass";
            // Explorer can render its exact contents even behind the active layered surface.
            // Use the target capture for every Explorer, occluded, or nonforeground window.
            if (explorer || obscured || !foreground)
                bmp = CaptureWindowBehindOverlay(h, pid, thread, bounds);
            if (bmp == null)
            {
                if (obscured || !foreground)
                    return; // never substitute another app's pixels
                bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
                using (var g = Graphics.FromImage(bmp))
                    g.CopyFromScreen(
                        bounds.Location,
                        Point.Empty,
                        bounds.Size,
                        CopyPixelOperation.SourceCopy
                    );
            }
            var capture = new Capture(
                h,
                pid,
                thread,
                bounds,
                anchor,
                bmp,
                Environment.TickCount64 + timeout
            )
            {
                Maximized = IsMaximizedLike(IsZoomed(h), bounds, Screen.FromHandle(h).WorkingArea),
            };
            pending.Add(capture);
            waitingBytes += capture.Bytes;
            bmp = null;
        }
        finally
        {
            bmp?.Dispose();
        }
    }

    Bitmap? CaptureWindowBehindOverlay(IntPtr h, uint pid, uint thread, Rectangle bounds)
    {
        if (Interlocked.CompareExchange(ref windowCaptureInFlight, 1, 0) != 0)
            return null;
        Task<Bitmap?> task;
        try
        {
            task = Task.Run(() =>
            {
                try
                {
                    if (
                        GetWindowThreadProcessId(h, out uint current) != thread
                        || current != pid
                        || !GetWindowRect(h, out var wr)
                    )
                        return null;
                    var rawBounds = Rectangle.FromLTRB(wr.L, wr.T, wr.R, wr.B);
                    if (
                        !rawBounds.Contains(bounds)
                        || rawBounds.Width <= 0
                        || rawBounds.Height <= 0
                        || (long)rawBounds.Width * rawBounds.Height > 18000000
                    )
                        return null;
                    using var raw = new Bitmap(
                        rawBounds.Width,
                        rawBounds.Height,
                        PixelFormat.Format32bppRgb
                    );
                    using (var g = Graphics.FromImage(raw))
                    {
                        var dc = g.GetHdc();
                        try
                        {
                            if (!PrintWindow(h, dc, 2))
                                return null;
                        }
                        finally
                        {
                            g.ReleaseHdc(dc);
                        }
                    }
                    if (GetWindowThreadProcessId(h, out current) != thread || current != pid)
                        return null;
                    var crop = new Rectangle(
                        bounds.X - rawBounds.X,
                        bounds.Y - rawBounds.Y,
                        bounds.Width,
                        bounds.Height
                    );
                    return raw.Clone(crop, PixelFormat.Format32bppRgb);
                }
                catch
                {
                    return null;
                }
                finally
                {
                    Interlocked.Exchange(ref windowCaptureInFlight, 0);
                }
            });
        }
        catch
        {
            Interlocked.Exchange(ref windowCaptureInFlight, 0);
            return null;
        }
        // A hung foreign window must never hold a system-wide input hook.
        // Only one native capture may be outstanding; a late bitmap is disposed.
        if (task.Wait(80))
            return task.Result;
        _ = task.ContinueWith(
            t =>
            {
                if (t.Status == TaskStatus.RanToCompletion)
                    t.Result?.Dispose();
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        return null;
    }

    // On a close-button release, hold an exact click-through snapshot over the
    // closing window before Windows paints the uncovered desktop. Never intercept
    // or suppress the actual close, and remove the hold immediately on a veto.
    void PrimeHandoff(IntPtr hwnd)
    {
        if (overlay != null || primed != null || holeFrames == null)
            return;
        var c = pending.FirstOrDefault(x => x.Window == hwnd && x.ConfirmedAt < 0);
        if (c == null)
            return;
        try
        {
            var clone = c.Image.Clone(
                new Rectangle(Point.Empty, c.Image.Size),
                PixelFormat.Format32bppRgb
            );
            primed = new ClothOverlay(
                clone,
                c.Bounds,
                c.Anchor,
                SelectedSpeed(c),
                holeFrames,
                c.Maximized,
                centralHoleVisible
            );
            primed.Prime();
            primedCapture = c;
            primeUntil = Environment.TickCount64 + 100;
        }
        catch
        {
            CancelPrime();
        }
    }

    void CancelPrime()
    {
        primed?.Dispose();
        primed = null;
        primedCapture = null;
    }

    void Tick()
    {
        if (!enabled || !allowed())
        {
            if (!suspended)
            {
                suspended = true;
                Clear();
                audio.Stop();
                overlay?.Dispose();
                overlay = null;
            }
            return;
        }
        suspended = false;
        ObservePending();
        if (
            primed != null
            && (
                primedCapture == null
                || !pending.Contains(primedCapture)
                || primedCapture.ConfirmedAt < 0 && Environment.TickCount64 >= primeUntil
            )
        )
            CancelPrime();
        if (overlay?.Finished == true)
        {
            if (!overlay.ClothAbsorbed)
                audio.Stop();
            overlay.Dispose();
            overlay = null;
        }
        // No delayed animation queue. Every confirmed window is admitted on this tick.
        // A vetoed close does not block an unrelated successful close.
        for (int i = 0; i < pending.Count; )
        {
            if (pending[i].ConfirmedAt < 0)
            {
                i++;
                continue;
            }
            var capture = RemoveAt(i, false);
            try
            {
                if (overlay != null && !overlay.ClothAbsorbed)
                {
                    if (!capture.Maximized && overlay.TryAdd(capture.Image, capture.Bounds))
                    {
                        audio.Extend(overlay.SessionDeadline);
                        continue;
                    }
                    // A different monitor, capture cap, or expired session fails open.
                    capture.Image.Dispose();
                    continue;
                }
                // Once the prior cloth group is gone, a new close starts immediately.
                // The audio worker cancels and drains any old completion cue first.
                if (overlay != null)
                {
                    overlay.Dispose();
                    overlay = null;
                }
                int selectedSpeed = SelectedSpeed(capture);
                if (primed != null && ReferenceEquals(primedCapture, capture))
                {
                    overlay = primed;
                    primed = null;
                    primedCapture = null;
                    capture.Image.Dispose();
                    overlay.Absorbed += audio.Complete;
                    overlay.StartMotion();
                }
                else
                {
                    CancelPrime();
                    overlay = new ClothOverlay(
                        capture.Image,
                        capture.Bounds,
                        capture.Anchor,
                        selectedSpeed,
                        holeFrames,
                        capture.Maximized,
                        centralHoleVisible
                    );
                    overlay.Absorbed += audio.Complete;
                    overlay.Begin();
                }
                var monitor = Screen.FromPoint(capture.Anchor).Bounds;
                double pan = 0;
                log(
                    "Window close animation: "
                        + (capture.Maximized ? "centered Devour fragments" : "corner cloth")
                        + " | "
                        + selectedSpeed
                        + "% | "
                        + overlay.SessionDeadline.ToString(
                            "F2",
                            System.Globalization.CultureInfo.InvariantCulture
                        )
                        + "s | "
                        + capture.Bounds.Width
                        + "x"
                        + capture.Bounds.Height
                );
                audio.Play(overlay.SessionDeadline, pan, absorptionSpeed());
            }
            catch (Exception ex)
            {
                audio.Stop();
                if (overlay != null)
                    overlay.Dispose();
                overlay = null;
                // Bitmap.Dispose is idempotent; ownership may have transferred before rendering failed.
                capture.Image.Dispose();
                log("Window absorption skipped: " + ex.Message);
            }
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        Stop();
        audio.Dispose();
        timer.Dispose();
    }
}
