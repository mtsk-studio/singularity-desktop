using System.Runtime.InteropServices;

// Both window close modes play the exact Ctrl+D absorption recording from sample zero.
internal sealed class WindowCloseAudio : IDisposable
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

    // Queue the complete PCM interval before playing it. The expensive
    // window animation cannot starve a sequence of tiny refill buffers.
    void Run()
    {
        int seen = -1,
            loadedSpeed = -1;
        short[]? source = null;
        var format = new Format
        {
            Tag = 1,
            Channels = 2,
            Samples = Rate,
            Bytes = Rate * 4,
            Align = 4,
            Bits = 16,
        };
        try
        {
            while (!quitting)
            {
                int v,
                    gain,
                    speed;
                double duration;
                lock (gate)
                {
                    v = generation;
                    gain = enabled ? volume : 0;
                    speed = selectedSpeed;
                    duration = seconds;
                }
                if (v == seen)
                {
                    wake.WaitOne();
                    continue;
                }
                seen = v;
                try
                {
                    if (duration > 0 && gain > 0)
                    {
                        string asset = SingularityDesktop.DevourAudio.AbsorptionAsset(speed);
                        if (loadedSpeed != speed || source == null)
                        {
                            source = SingularityDesktop.DevourAudio.ReadWave(
                                Path.Combine(
                                    AppContext.BaseDirectory,
                                    "WebWallpaper",
                                    "audio",
                                    asset + ".wav"
                                )
                            );
                            loadedSpeed = speed;
                        }
                        PlayAbsorption(format, source, duration, gain, v, asset);
                    }
                }
                catch (Exception ex)
                {
                    log("Window close contiguous audio failed: " + ex.Message);
                }
                finally
                {
                    Settle(v);
                }
            }
        }
        finally
        {
            lock (gate)
                unavailable = true;
        }
    }

    void PlayAbsorption(
        Format format,
        short[] source,
        double duration,
        int gain,
        int requestedGeneration,
        string asset
    )
    {
        IntPtr device = IntPtr.Zero;
        uint hs = (uint)Marshal.SizeOf<Header>();
        var buffers = new List<(IntPtr Header, IntPtr Data)>();
        var voice = new Voice(duration, 0, devour: source);
        int frames = 0;
        bool Cancelled()
        {
            lock (gate)
                return quitting || generation != requestedGeneration || !enabled || volume == 0;
        }
        void Submit(double length, int level)
        {
            int total = (int)(Rate * Math.Clamp(length, .5, 7)),
                count = total - frames;
            if (count <= 0)
                return;
            voice.ExtendDuration(length);
            var pcm = new short[count * 2];
            for (int i = 0; i < count; i++)
                voice.Next(level, out pcm[i * 2], out pcm[i * 2 + 1]);
            IntPtr data = Marshal.AllocHGlobal(pcm.Length * 2),
                header = IntPtr.Zero;
            bool prepared = false;
            try
            {
                header = Marshal.AllocHGlobal((int)hs);
                Marshal.Copy(pcm, 0, data, pcm.Length);
                Marshal.StructureToPtr(
                    new Header { Data = data, Length = (uint)(pcm.Length * 2) },
                    header,
                    false
                );
                Check(waveOutPrepareHeader(device, header, hs), "contiguous prepare");
                prepared = true;
                lock (gate)
                {
                    if (
                        quitting
                        || generation != requestedGeneration
                        || !enabled
                        || volume == 0
                        || completion
                    )
                        return;
                    Check(waveOutWrite(device, header, hs), "contiguous write");
                }
                buffers.Add((header, data));
                header = data = IntPtr.Zero;
                frames = total;
                Interlocked.Increment(ref absorptionWrites);
                Interlocked.Add(ref submitted, count);
                log(
                    "Window close absorption: "
                        + asset
                        + ".wav | contiguous PCM | "
                        + count
                        + " frames | no realtime refill."
                );
            }
            finally
            {
                if (header != IntPtr.Zero)
                {
                    if (prepared && waveOutUnprepareHeader(device, header, hs) != 0)
                    {
                        header = data = IntPtr.Zero;
                    }
                    if (header != IntPtr.Zero)
                        Marshal.FreeHGlobal(header);
                }
                if (data != IntPtr.Zero)
                    Marshal.FreeHGlobal(data);
            }
        }
        try
        {
            if (Cancelled())
                return;
            Check(
                waveOutOpen(out device, 0xffffffff, ref format, IntPtr.Zero, IntPtr.Zero, 0),
                "contiguous open"
            );
            Submit(duration, gain);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!Cancelled())
            {
                double requested;
                int level;
                lock (gate)
                {
                    requested = seconds;
                    level = volume;
                }
                // Grouped closes may extend the timeline. Only append new source
                // samples; never restart or overlap the original recording.
                if ((int)(Rate * requested) > frames)
                    Submit(requested, level);
                if (buffers.All(b => (Marshal.PtrToStructure<Header>(b.Header).Flags & 1) != 0))
                    break;
                if (clock.ElapsedMilliseconds > 10000)
                    throw new IOException("Contiguous absorption timed out");
                wake.WaitOne(10);
            }
        }
        finally
        {
            if (device != IntPtr.Zero)
            {
                if (buffers.Any(b => (Marshal.PtrToStructure<Header>(b.Header).Flags & 1) == 0))
                    waveOutReset(device);
                foreach (var b in buffers)
                {
                    if (waveOutUnprepareHeader(device, b.Header, hs) == 0)
                    {
                        Marshal.FreeHGlobal(b.Header);
                        Marshal.FreeHGlobal(b.Data);
                    }
                    else
                        log(
                            "Window close audio driver retained buffer; memory not freed prematurely."
                        );
                }
                waveOutClose(device);
            }
        }
    }

    static void Check(uint code, string operation)
    {
        if (code != 0)
            throw new IOException("WinMM " + operation + " error " + code);
    }

    void PlayCompletionOnce(Format format, short[] sparkle, int gain, int requestedGeneration)
    {
        IntPtr device = IntPtr.Zero,
            header = IntPtr.Zero,
            data = IntPtr.Zero;
        bool prepared = false,
            submittedBuffer = false;
        uint hs = (uint)Marshal.SizeOf<Header>();
        try
        {
            short[] pcm = new short[CompletionFrames * 2];
            if (gain == 100)
                Array.Copy(sparkle, 0, pcm, CompletionDelay * 2, sparkle.Length);
            else
                for (int i = 0; i < sparkle.Length; i++)
                    pcm[CompletionDelay * 2 + i] = (short)(sparkle[i] * (gain / 100.0));
            Check(
                waveOutOpen(out device, 0xffffffff, ref format, IntPtr.Zero, IntPtr.Zero, 0),
                "completion open"
            );
            data = Marshal.AllocHGlobal(pcm.Length * 2);
            header = Marshal.AllocHGlobal((int)hs);
            Marshal.Copy(pcm, 0, data, pcm.Length);
            Marshal.StructureToPtr(
                new Header { Data = data, Length = (uint)(pcm.Length * 2) },
                header,
                false
            );
            Check(waveOutPrepareHeader(device, header, hs), "completion prepare");
            prepared = true;
            lock (gate)
            {
                if (quitting || generation != requestedGeneration || !enabled || volume == 0)
                    return;
                Check(waveOutWrite(device, header, hs), "completion write");
                submittedBuffer = true;
            }
            Interlocked.Increment(ref completionWrites);
            Interlocked.Add(ref submitted, CompletionFrames);
            Interlocked.Add(ref completionSubmitted, CompletionFrames);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while ((Marshal.PtrToStructure<Header>(header).Flags & 1) == 0)
            {
                bool cancelled;
                lock (gate)
                    cancelled =
                        quitting || generation != requestedGeneration || !enabled || volume == 0;
                if (cancelled)
                {
                    Check(waveOutReset(device), "completion cancel");
                    return;
                }
                if (clock.ElapsedMilliseconds > 10000)
                    throw new IOException("Completion buffer timed out");
                wake.WaitOne(5);
            }
            Interlocked.Add(ref completionCompleted, CompletionFrames);
            log(
                "Window close cue: single contiguous PCM buffer completed; "
                    + CompletionFrames
                    + " frames."
            );
        }
        catch (Exception ex)
        {
            log("Window close cue playback failed: " + ex.Message);
        }
        finally
        {
            if (device != IntPtr.Zero)
            {
                if (submittedBuffer && (Marshal.PtrToStructure<Header>(header).Flags & 1) == 0)
                    waveOutReset(device);
                if (prepared && waveOutUnprepareHeader(device, header, hs) != 0)
                {
                    log("Window close cue buffer still owned by device; retained safely.");
                    header = data = IntPtr.Zero; // Never free memory still referenced by the driver.
                }
                waveOutClose(device);
            }
            if (header != IntPtr.Zero)
                Marshal.FreeHGlobal(header);
            if (data != IntPtr.Zero)
                Marshal.FreeHGlobal(data);
        }
    }

    public void Dispose()
    {
        quitting = true;
        wake.Set();
        if (worker.Join(1500))
            wake.Dispose();
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct Format
    {
        public ushort Tag,
            Channels;
        public uint Samples,
            Bytes;
        public ushort Align,
            Bits,
            Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public IntPtr Data;
        public uint Length,
            Recorded;
        public UIntPtr User;
        public uint Flags,
            Loops;
        public IntPtr Next;
        public UIntPtr Reserved;
    }

    [DllImport("winmm.dll")]
    static extern uint waveOutOpen(
        out IntPtr device,
        uint id,
        ref Format format,
        IntPtr callback,
        IntPtr instance,
        uint flags
    );

    [DllImport("winmm.dll")]
    static extern uint waveOutPrepareHeader(IntPtr device, IntPtr header, uint size);

    [DllImport("winmm.dll")]
    static extern uint waveOutWrite(IntPtr device, IntPtr header, uint size);

    [DllImport("winmm.dll")]
    static extern uint waveOutUnprepareHeader(IntPtr device, IntPtr header, uint size);

    [DllImport("winmm.dll")]
    static extern uint waveOutReset(IntPtr device);

    [DllImport("winmm.dll")]
    static extern uint waveOutClose(IntPtr device);
}
