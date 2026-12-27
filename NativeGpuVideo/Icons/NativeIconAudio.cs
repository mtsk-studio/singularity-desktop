using System.Runtime.InteropServices;

namespace Singularity.NativeGpuVideo;

// Lazy stereo PCM mixer for original icon recordings, with elapsed-time
// offsets, equal-power stereo panning and a bounded soft-knee compressor.
internal sealed class NativeIconAudio : IDisposable
{
    const int Rate = 44100,
        Frames = 441,
        Buffers = 3;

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
        out IntPtr h,
        uint id,
        ref Format f,
        IntPtr callback,
        IntPtr instance,
        uint flags
    );

    [DllImport("winmm.dll")]
    static extern uint waveOutPrepareHeader(IntPtr h, IntPtr p, uint n);

    [DllImport("winmm.dll")]
    static extern uint waveOutWrite(IntPtr h, IntPtr p, uint n);

    [DllImport("winmm.dll")]
    static extern uint waveOutUnprepareHeader(IntPtr h, IntPtr p, uint n);

    [DllImport("winmm.dll")]
    static extern uint waveOutReset(IntPtr h);

    [DllImport("winmm.dll")]
    static extern uint waveOutClose(IntPtr h);

    sealed class Voice(short[] pcm, int pos, double pan)
    {
        internal readonly short[] Pcm = pcm;
        internal int Pos = pos;
        internal readonly double Pan = pan;
    }

    readonly Dictionary<string, short[]> cache = new();
    readonly Dictionary<string, Voice> voices = new();
    readonly object gate = new();
    readonly AutoResetEvent wake = new(false);
    readonly Thread worker;
    readonly string root;
    readonly Action<string>? log;
    volatile bool closing;
    bool enabled = true;
    double volume = .65;
    bool reset;
    long completedBuffers;
    internal long CompletedBuffers => Interlocked.Read(ref completedBuffers);

    internal NativeIconAudio(string assets, Action<string>? log)
    {
        root = assets;
        this.log = log;
        worker = new Thread(Run) { IsBackground = true, Name = "Singularity icon PCM mixer" };
        worker.Start();
    }

    internal void Configure(bool on, int level)
    {
        lock (gate)
        {
            enabled = on;
            volume = Math.Clamp(level, 0, 100) / 100d;
            if (!on)
            {
                voices.Clear();
                reset = true;
            }
        }
        wake.Set();
    }

    internal void Play(string key, string name, double age, double pan)
    {
        lock (gate)
        {
            if (!enabled || closing || voices.ContainsKey(key))
                return;
            if (
                name
                is not (
                    "icon-edge-in"
                    or "icon-top-in"
                    or "icon-direct-in"
                    or "icon-edge-out"
                    or "icon-top-out"
                )
            )
                return;
            if (!cache.TryGetValue(name, out var data))
            {
                data = ReadWave(Path.Combine(root, "audio", name + ".wav"));
                cache[name] = data;
            }
            int pos = (int)(Math.Max(0, age) * Rate);
            if (pos >= data.Length / 2)
                return;
            voices.Add(key, new Voice(data, pos, Math.Clamp(pan, -1, 1)));
        }
        wake.Set();
    }

    internal void Stop(string prefix)
    {
        lock (gate)
        {
            foreach (
                var k in voices
                    .Keys.Where(x =>
                        x == prefix || x.StartsWith(prefix + ":", StringComparison.Ordinal)
                    )
                    .ToArray()
            )
                voices.Remove(k);
            if (voices.Count == 0)
                reset = true;
        }
        wake.Set();
    }

    internal static short[] ReadWave(string path)
    {
        using var r = new BinaryReader(File.OpenRead(path));
        string Tag() => new(r.ReadChars(4));
        if (Tag() != "RIFF")
            throw new InvalidDataException();
        r.ReadUInt32();
        if (Tag() != "WAVE")
            throw new InvalidDataException();
        bool valid = false;
        while (r.BaseStream.Position + 8 <= r.BaseStream.Length)
        {
            string tag = Tag();
            int n = r.ReadInt32();
            if (n < 0 || n > r.BaseStream.Length - r.BaseStream.Position)
                throw new InvalidDataException();
            long next = r.BaseStream.Position + n + (n & 1);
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
                var bytes = r.ReadBytes(n);
                var a = new short[n / 2];
                System.Buffer.BlockCopy(bytes, 0, a, 0, n);
                return a;
            }
            r.BaseStream.Position = next;
        }
        throw new InvalidDataException("Invalid stereo PCM icon asset");
    }

    static double Compression(double peak)
    {
        double db = 20 * Math.Log10(Math.Max(peak, 1e-10)),
            d = db + 13;
        double gain =
            d <= -10 ? 0
            : d >= 10 ? -.8 * d
            : -.8 * Math.Pow(d + 10, 2) / 40;
        return Math.Pow(10, gain / 20);
    }

    void Run()
    {
        // After a device failure, only a new sound should reopen the output.
        // Never replay stale effects or continuously retry an absent device.
        while (!closing)
        {
            wake.WaitOne();
            lock (gate)
            {
                if (closing || voices.Count == 0)
                    continue;
            }
            RunDevice();
        }
    }

    void RunDevice()
    {
        IntPtr device = IntPtr.Zero;
        var headers = new IntPtr[Buffers];
        var samples = new IntPtr[Buffers];
        var prepared = new bool[Buffers];
        var queued = new bool[Buffers];
        uint size = (uint)Marshal.SizeOf<Header>();
        try
        {
            var f = new Format
            {
                Tag = 1,
                Channels = 2,
                Samples = Rate,
                Bytes = Rate * 4,
                Align = 4,
                Bits = 16,
            };
            uint result = waveOutOpen(out device, 0xffffffff, ref f, IntPtr.Zero, IntPtr.Zero, 0);
            if (result != 0)
                throw new IOException($"waveOutOpen failed with WinMM code {result}.");
            for (int i = 0; i < Buffers; i++)
            {
                samples[i] = Marshal.AllocHGlobal(Frames * 4);
                headers[i] = Marshal.AllocHGlobal((int)size);
                Marshal.StructureToPtr(
                    new Header { Data = samples[i], Length = Frames * 4 },
                    headers[i],
                    false
                );
                if (waveOutPrepareHeader(device, headers[i], size) != 0)
                    throw new IOException("waveOutPrepareHeader");
                prepared[i] = true;
            }
            var pcm = new short[Frames * 2];
            var mixed = new double[Frames * 2];
            double level = 0,
                gain = 1;
            while (!closing)
            {
                bool wrote = false;
                lock (gate)
                {
                    if (reset)
                    {
                        waveOutReset(device);
                        Array.Clear(queued);
                        reset = false;
                    }
                    for (int i = 0; i < Buffers; i++)
                    {
                        if (
                            queued[i]
                            && (Marshal.PtrToStructure<Header>(headers[i]).Flags & 1) == 0
                        )
                            continue;
                        if (queued[i])
                            Interlocked.Increment(ref completedBuffers);
                        queued[i] = false;
                        if (voices.Count == 0)
                            continue;
                        Array.Clear(mixed);
                        foreach (var v in voices.Values)
                        {
                            double a = v.Pan <= 0 ? (v.Pan + 1) * Math.PI / 2 : v.Pan * Math.PI / 2,
                                co = Math.Cos(a),
                                si = Math.Sin(a);
                            for (int j = 0; j < Frames && v.Pos < v.Pcm.Length / 2; j++, v.Pos++)
                            {
                                double l = v.Pcm[v.Pos * 2] / 32768d,
                                    r = v.Pcm[v.Pos * 2 + 1] / 32768d;
                                mixed[j * 2] += (v.Pan <= 0 ? l + r * co : l * co) * .70;
                                mixed[j * 2 + 1] += (v.Pan <= 0 ? r * si : r + l * si) * .70;
                            }
                        }
                        foreach (
                            var k in voices
                                .Where(p => p.Value.Pos >= p.Value.Pcm.Length / 2)
                                .Select(p => p.Key)
                                .ToArray()
                        )
                            voices.Remove(k);
                        for (int j = 0; j < Frames; j++)
                        {
                            level +=
                                ((enabled ? volume : 0) - level)
                                * (1 - Math.Exp(-1d / (Rate * .025)));
                            double l = mixed[j * 2] * level,
                                r = mixed[j * 2 + 1] * level,
                                target = Compression(Math.Max(Math.Abs(l), Math.Abs(r)));
                            gain +=
                                (target - gain)
                                * (1 - Math.Exp(-1d / (Rate * (target < gain ? .004 : .24))));
                            pcm[j * 2] = (short)Math.Clamp(l * gain * 32767, -32767, 32767);
                            pcm[j * 2 + 1] = (short)Math.Clamp(r * gain * 32767, -32767, 32767);
                        }
                        Marshal.Copy(pcm, 0, samples[i], pcm.Length);
                        if (waveOutWrite(device, headers[i], size) != 0)
                            throw new IOException("waveOutWrite");
                        queued[i] = true;
                        wrote = true;
                    }
                }
                if (!wrote)
                    wake.WaitOne(queued.Any(x => x) ? 4 : 100);
                else
                    Thread.Sleep(1);
            }
        }
        catch (Exception ex)
        {
            lock (gate)
                voices.Clear();
            log?.Invoke("Native icon audio: " + ex.Message);
        }
        finally
        {
            if (device != IntPtr.Zero)
            {
                waveOutReset(device);
                for (int i = 0; i < Buffers; i++)
                    if (prepared[i])
                        waveOutUnprepareHeader(device, headers[i], size);
                waveOutClose(device);
            }
            foreach (var h in headers)
                if (h != IntPtr.Zero)
                    Marshal.FreeHGlobal(h);
            foreach (var d in samples)
                if (d != IntPtr.Zero)
                    Marshal.FreeHGlobal(d);
        }
    }

    public void Dispose()
    {
        if (closing)
            return;
        closing = true;
        wake.Set();
        if (worker.Join(1500))
            wake.Dispose();
    }
}
