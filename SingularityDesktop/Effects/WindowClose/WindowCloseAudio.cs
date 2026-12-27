using System.Runtime.InteropServices;

// Both window close modes play the exact Ctrl+D absorption recording from sample zero.
internal sealed partial class WindowCloseAudio : IDisposable
{
    const int Rate = 44100;
    internal const int CompletionDelay = 441,
        CompletionFrames = 66000; // 10ms gap + exact user-provided 65559 frames
    internal const int CompletionQueuedFrames = CompletionFrames; // exact one-shot buffer
    readonly AutoResetEvent wake = new(false);
    readonly object gate = new();
    readonly Thread worker;
    readonly Action<string> log;
    volatile bool quitting;
    int generation,
        settledGeneration,
        selectedSpeed = 100;
    bool unavailable;
    internal bool IsIdle
    {
        get
        {
            lock (gate)
                return unavailable || settledGeneration == generation;
        }
    }

    void Settle(int g)
    {
        lock (gate)
        {
            if (generation == g)
                settledGeneration = g;
        }
    }

    bool enabled = true,
        completion,
        playing;
    int volume = 65;
    double seconds;
    long submitted,
        completionSubmitted,
        completionCompleted,
        completionWrites,
        absorptionWrites;
    internal long AbsorptionWrites => Interlocked.Read(ref absorptionWrites);
    public long CompletionCompletedFrames => Interlocked.Read(ref completionCompleted);
    public long CompletionWrites => Interlocked.Read(ref completionWrites);
    public long CompletionSubmittedFrames => Interlocked.Read(ref completionSubmitted);
    public long SubmittedFrames => Interlocked.Read(ref submitted);

    public WindowCloseAudio(Action<string> log)
    {
        this.log = log;
        worker = new Thread(Run) { IsBackground = true, Name = "Singularity window suction audio" };
        worker.Start();
    }

    public void Configure(bool on, int level)
    {
        lock (gate)
        {
            enabled = on;
            volume = Math.Clamp(level, 0, 100);
            if (!on || volume == 0)
            {
                seconds = 0;
                completion = false;
                playing = false;
                generation++;
            }
        }
        wake.Set();
    }

    public void Play(double duration, double stereoPan, int speed = 100)
    {
        lock (gate)
        {
            seconds = enabled && volume > 0 ? Math.Clamp(duration, .5, 7) : 0;
            selectedSpeed = SingularityDesktop.Config.NormalizeDevourSpeed(speed);
            completion = false;
            playing = seconds > 0;
            generation++;
        }
        wake.Set();
    }

    // Extend the ongoing suction only; never restart a voice or duplicate the final cue.
    internal void Extend(double duration)
    {
        lock (gate)
        {
            if (playing)
                seconds = Math.Max(seconds, Math.Clamp(duration, .5, 7));
        }
        wake.Set();
    }

    public void Complete()
    {
        lock (gate)
        {
            if (!playing)
                return;
            playing = false;
            completion = true; // Fade and drain the existing voice; do not launch a different sound.
        }
        wake.Set();
    }

    public void Stop()
    {
        lock (gate)
        {
            seconds = 0;
            completion = false;
            playing = false;
            generation++;
        }
        wake.Set();
    }

    internal static short[] ReadCompletionSample()
    {
        string path = Path.Combine(
            AppContext.BaseDirectory,
            "WebWallpaper",
            "audio",
            "window-close-sparkle.wav"
        );
        using var stream = File.OpenRead(path);
        using var r = new BinaryReader(stream);
        string Tag() => new(r.ReadChars(4));
        if (Tag() != "RIFF")
            throw new InvalidDataException("Expected RIFF");
        r.ReadUInt32();
        if (Tag() != "WAVE")
            throw new InvalidDataException("Expected WAVE");
        bool valid = false;
        while (stream.Position + 8 <= stream.Length)
        {
            string tag = Tag();
            int n = r.ReadInt32();
            if (n < 0 || n > stream.Length - stream.Position)
                throw new InvalidDataException("Invalid WAV chunk");
            long next = stream.Position + n + (n & 1);
            if (tag == "fmt " && n >= 16)
            {
                valid = r.ReadUInt16() == 1 && r.ReadUInt16() == 2 && r.ReadUInt32() == Rate;
                if (valid)
                {
                    r.ReadUInt32();
                    valid = r.ReadUInt16() == 4 && r.ReadUInt16() == 16;
                }
            }
            else if (tag == "data" && valid)
            {
                if (n != (CompletionFrames - CompletionDelay) * 4)
                    throw new InvalidDataException("Unexpected sparkle sample duration");
                byte[] bytes = r.ReadBytes(n);
                short[] pcm = new short[n / 2];
                Buffer.BlockCopy(bytes, 0, pcm, 0, n);
                return pcm;
            }
            stream.Position = next;
        }
        throw new InvalidDataException("Missing 44.1kHz stereo PCM sparkle");
    }

    // All envelopes are normalized to visual progress, while oscillator pitch
    // and the filtered air noise use physical time, not stretched samples.
    internal sealed class Voice
    {
        int total;
        bool ending;
        float devourLevel;
        double lastProgress;
        readonly double pan;
        readonly bool tick;
        readonly short[]? sparkle;
        readonly short[]? devour;
        int pos;
        uint rng = 0x8a35ef91;
        double slow,
            mid,
            fast,
            phase,
            phase2,
            level;

        internal Voice(
            double duration,
            double pan,
            bool tick = false,
            short[]? sparkle = null,
            short[]? devour = null
        )
        {
            this.tick = tick;
            this.sparkle = tick ? (sparkle ?? ReadCompletionSample()) : null;
            this.devour = tick ? null : devour;
            total = tick ? CompletionFrames : (int)(Rate * Math.Clamp(duration, .5, 7));
            this.pan = Math.Clamp(pan, -.8, .8);
        }

        internal bool Done => pos >= total;

        internal void ExtendDuration(double duration)
        {
            if (!tick && !ending)
                total = Math.Max(total, (int)(Rate * Math.Clamp(duration, .5, 7)));
        }

        internal void Finish()
        {
            if (!ending)
            {
                ending = true;
                total = Math.Min(total, pos + Rate * 60 / 1000);
            }
        }

        static double Smooth(double a, double b, double v)
        {
            double u = Math.Clamp((v - a) / (b - a), 0, 1);
            return u * u * (3 - 2 * u);
        }

        internal void Next(int volume, out short left, out short right)
        {
            if (Done)
            {
                left = right = 0;
                return;
            }
            double t = Math.Max(lastProgress, pos / (double)Math.Max(1, total - 1));
            lastProgress = t;
            if (tick)
            {
                // User-provided WAV; original PCM samples, no processing.
                // Keep the original stereo balance for this completion cue.
                int index = (pos - CompletionDelay) * 2;
                if (index < 0 || sparkle == null || index + 1 >= sparkle.Length)
                {
                    left = right = 0;
                }
                else
                {
                    double gain = volume / 100.0;
                    left = volume == 100 ? sparkle[index] : (short)(sparkle[index] * gain);
                    right = volume == 100 ? sparkle[index + 1] : (short)(sparkle[index + 1] * gain);
                }
                pos++;
                return;
            }
            if (devour is { Length: > 2 })
            {
                // Exactly the same source position, stereo mix and onset as Ctrl+D.
                int index = pos;
                float u = Math.Min(1f, pos / (float)(int)(Rate * .025));
                float incoming = (float)Math.Sin(u * Math.PI * .5);
                devourLevel += (volume / 100f - devourLevel) * .002f;
                float outgoing = (float)
                    Math.Sin(
                        Math.Min(1f, Math.Max(0, total - 1 - pos) / (float)(Rate * .060))
                            * Math.PI
                            * .5
                    );
                float gain = incoming * outgoing * devourLevel;
                left =
                    index < devour.Length / 2
                        ? (short)
                            Math.Clamp(devour[index * 2] / 32768f * gain * 32767, -32767, 32767)
                        : (short)0;
                right =
                    index < devour.Length / 2
                        ? (short)
                            Math.Clamp(devour[index * 2 + 1] / 32768f * gain * 32767, -32767, 32767)
                        : (short)0;
                pos++;
                return;
            }
            rng ^= rng << 13;
            rng ^= rng >> 17;
            rng ^= rng << 5;
            double noise = (rng / (double)uint.MaxValue) * 2 - 1;
            slow += (noise - slow) * .009;
            mid += (noise - mid) * (.055 + .065 * t);
            fast += (noise - fast) * (.18 + .22 * t);
            double rise = Smooth(0, .13, t);
            // Keep suction at full intensity until the last 2 ms. This
            // imperceptible de-click ramp prevents a digital pop, not an audible fade.
            double cut = Math.Clamp((total - 1 - pos) / 88.0, 0, 1);
            double wind = rise * cut * (.30 + .70 * Smooth(.12, .82, t));
            double freq = 44 + 84 * Math.Pow(t, 1.65);
            phase += Math.Tau * freq / Rate;
            phase2 += Math.Tau * (freq * .51 + 4) / Rate;
            double rumble = (Math.Sin(phase) * .13 + Math.Sin(phase2) * .10 + slow * .9) * wind;
            double air = ((mid - slow) * 1.75 + (fast - mid) * .47) * wind;
            double flutter = .82 + .18 * Math.Sin(Math.Tau * (3 * t + 12 * t * t));
            double signal = Math.Tanh((rumble + air) * flutter) * .76;
            level += (volume / 100.0 - level) * .0035;
            double p = pan * (.35 + .65 * Smooth(.10, .95, t));
            double l = Math.Sqrt((1 - p) * .5),
                r = Math.Sqrt((1 + p) * .5);
            left = (short)Math.Clamp(signal * level * l * 32767, -32767, 32767);
            right = (short)Math.Clamp(signal * level * r * 32767, -32767, 32767);
            pos++;
        }
    }
}
