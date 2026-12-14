namespace SingularityDesktop;

// Each display tests one tier at a time. Only completed disc frames count,
// even when the compositor keeps presenting stars over the same image.
internal sealed class GpuQualityProbe
{
    static readonly string[] Tiers = WallpaperProfile.Qualities;
    int requested = -1, tier, completed, samples, slowWindows, severe;
    double last = -1, elapsed, worst;
    bool settled, reported;

    internal string Quality => Tiers[tier];
    internal bool Testing => !settled && !reported;
    internal bool NeedsTiming => Testing && tier >= 2 && tier < requested;

    internal void Request(string quality)
    {
        int index = Array.IndexOf(Tiers, WallpaperProfile.NormalizeQuality(quality));
        if (index == requested) return;
        requested = index;
        // A downshift confirmed by the configuration must not start another climb.
        if (reported && index == tier)
        {
            reported = false;
            settled = true;
            ResetWindow(completed);
            return;
        }
        SetTier(Math.Min(index, 1));
    }

    void SetTier(int index)
    {
        tier = index;
        settled = reported = false;
        ResetWindow(0);
    }

    internal void ResetWindow(int done)
    {
        completed = done;
        last = -1;
        samples = slowWindows = severe = 0;
        elapsed = worst = 0;
    }

    internal static double Budget(int fps) => 1d / Math.Clamp(fps * .75, 12, 24);

    string? Settle()
    {
        settled = true;
        if (tier >= requested) return null;
        reported = true;
        return "adaptive-quality:" + Quality;
    }

    string? Reduce()
    {
        if (tier == 0)
        {
            reported = true;
            return "720p below smooth frame-rate budget.";
        }
        SetTier(tier - 1);
        return Settle();
    }

    internal string? Observe(double now, int done, int fps, bool suspended,
        double gpuSeconds, Func<string, bool> canAllocate)
    {
        if (reported) return null;
        if (suspended || done < completed)
        {
            ResetWindow(done);
            return null;
        }
        if (last < 0) last = now;
        double dt = now - last;
        if (done == completed)
            return dt > .5 ? Reduce() : null;

        completed = done;
        last = now;
        // The first completion includes allocation and shader warmup.
        if (samples == 0) { samples++; return null; }
        var limit = Budget(fps);
        severe = dt > 3 * limit ? severe + 1 : 0;
        if (severe >= 2) return Reduce();
        elapsed += dt;
        worst = Math.Max(worst, dt);
        samples++;
        if (samples < 9) return null;

        // Drop one outlier. A settled tier gets a second window before falling back.
        double average = (elapsed - worst) / 7;
        samples = 1;
        elapsed = worst = 0;
        if (NativeWallpaperHost.SlowFrame(average, fps))
        {
            if (!settled || ++slowWindows >= 2) return Reduce();
            return null;
        }
        slowWindows = 0;
        if (settled) return null;
        if (tier >= requested) return Settle();

        // Timings exclude the presentation interval. Avoid a large allocation
        // if scaling this shader by pixel count already exceeds the budget.
        string next = Tiers[tier + 1];
        if (tier >= 2)
        {
            double scale = tier == 2 ? 2.25 : 4;
            if (gpuSeconds * scale > limit || !canAllocate(next)) return Settle();
        }
        SetTier(tier + 1);
        return null;
    }
}
