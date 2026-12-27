using System.Runtime.InteropServices;

internal sealed partial class WindowCloseAudio
{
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
