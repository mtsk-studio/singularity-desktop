using System.Runtime.InteropServices;

namespace SingularityDesktop;

// Devour sound is independent of WebView visibility, autoplay and keyboard focus.
internal sealed class DevourAudio : IDisposable
{
    const int Rate = 44100,
        Frames = 882,
        Buffers = 3;
    const uint WHDR_DONE = 1;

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

    readonly Action<string> log;
    readonly Dictionary<string, short[]> assets = new();
    readonly object gate = new();
    readonly AutoResetEvent wake = new(false);
    readonly Thread worker;
    volatile bool closing,
        ready;
    string requested = "idle";
    int version,
        requestedSpeed = 100,
        requestedBlast = 1;
    float volume = .65f;
    bool enabled = true;
    public bool Ready => ready;
    public long RenderedFrames => Interlocked.Read(ref renderedFrames);
    long renderedFrames;
    public string Phase
    {
        get
        {
            lock (gate)
                return requested;
        }
    }

    public DevourAudio(Action<string> report)
    {
        log = report;
        worker = new Thread(Run) { IsBackground = true, Name = "Singularity native audio" };
        worker.Start();
    }

    public void Configure(bool on, int level)
    {
        lock (gate)
        {
            enabled = on;
            volume = Math.Clamp(level, 0, 100) / 100f;
        }
    }

    public void SetPhase(string phase, int speed = 100, int blast = 1)
    {
        lock (gate)
        {
            requested = phase;
            requestedSpeed = Config.NormalizeDevourSpeed(speed);
            requestedBlast = blast == 2 ? 2 : 1;
            version++;
        }
        wake.Set();
    }

    internal static string AbsorptionAsset(int speed)
    {
        speed = Config.NormalizeDevourSpeed(speed);
        return speed == 100 ? "devour" : "devour-" + speed;
    }

    internal static short[] ReadWave(string path)
    {
        using var r = new BinaryReader(File.OpenRead(path));
        if (new string(r.ReadChars(4)) != "RIFF")
            throw new IOException("Invalid WAV");
        r.ReadUInt32();
        if (new string(r.ReadChars(4)) != "WAVE")
            throw new IOException("Invalid WAVE");
        bool valid = false;
        while (r.BaseStream.Position + 8 <= r.BaseStream.Length)
        {
            var tag = new string(r.ReadChars(4));
            int size = r.ReadInt32();
            if (size < 0 || r.BaseStream.Position + size > r.BaseStream.Length)
                throw new IOException("Invalid WAV chunk");
            long next = r.BaseStream.Position + size + (size & 1);
            if (tag == "fmt ")
            {
                if (size < 16)
                    throw new IOException("WAV format");
                valid = r.ReadUInt16() == 1 && r.ReadUInt16() == 2 && r.ReadUInt32() == Rate;
                if (valid)
                {
                    r.ReadUInt32();
                    valid = r.ReadUInt16() == 4 && r.ReadUInt16() == 16;
                }
            }
            else if (tag == "data" && valid)
            {
                byte[] bytes = r.ReadBytes(size);
                short[] samples = new short[bytes.Length / 2];
                Buffer.BlockCopy(bytes, 0, samples, 0, samples.Length * 2);
                return samples;
            }
            r.BaseStream.Position = next;
        }
        throw new IOException("Expected 44.1k stereo PCM");
    }

    sealed class Voice(short[] data, bool loop)
    {
        public readonly short[] Data = data;
        public readonly bool Loop = loop;
        public int Pos;
        public float Gain = 1;

        public float Sample(int channel) =>
            Pos < Data.Length / 2 ? Data[Pos * 2 + channel] / 32768f : 0;

        public void Advance()
        {
            if (++Pos >= Data.Length / 2 && Loop)
                Pos = 0;
        }
    }

    void Run()
    {
        IntPtr device = IntPtr.Zero;
        var hs = new IntPtr[Buffers];
        var ds = new IntPtr[Buffers];
        var prepared = new bool[Buffers];
        var queued = new bool[Buffers];
        uint hsize = (uint)Marshal.SizeOf<Header>();
        try
        {
            foreach (var n in new[] { "devour", "void", "rebirth", "rebirth-fx" })
                assets[n] = ReadWave(
                    Path.Combine(AppContext.BaseDirectory, "WebWallpaper", "audio", n + ".wav")
                );
            var f = new Format
            {
                Tag = 1,
                Channels = 2,
                Samples = Rate,
                Bytes = Rate * 4,
                Align = 4,
                Bits = 16,
            };
            uint code = waveOutOpen(out device, 0xffffffff, ref f, IntPtr.Zero, IntPtr.Zero, 0);
            if (code != 0)
                throw new IOException("waveOutOpen error " + code);
            for (int i = 0; i < Buffers; i++)
            {
                ds[i] = Marshal.AllocHGlobal(Frames * 4);
                hs[i] = Marshal.AllocHGlobal((int)hsize);
                Marshal.StructureToPtr(
                    new Header { Data = ds[i], Length = Frames * 4 },
                    hs[i],
                    false
                );
                code = waveOutPrepareHeader(device, hs[i], hsize);
                if (code != 0)
                    throw new IOException("waveOutPrepareHeader error " + code);
                prepared[i] = true;
            }
            ready = true;
            log("Native Devour audio ready (44.1 kHz stereo).");
            Voice? active = null,
                previous = null;
            int seen = -1,
                fade = 0,
                fadeLength = 1;
            float level = 0;
            short[] pcm = new short[Frames * 2];
            while (!closing)
            {
                string phase;
                int v,
                    speed,
                    blast;
                float target;
                lock (gate)
                {
                    phase = requested;
                    v = version;
                    speed = requestedSpeed;
                    blast = requestedBlast;
                    target = enabled ? volume : 0;
                }
                if (v != seen)
                {
                    seen = v;
                    previous = active;
                    string basis = phase == "rebirth" && blast == 1 ? "rebirth-fx" : phase;
                    string asset =
                        phase == "devour" ? AbsorptionAsset(speed)
                        : phase == "rebirth" && speed != 100 ? basis + "-" + speed
                        : basis;
                    if (asset != basis && !assets.ContainsKey(asset))
                    {
                        foreach (
                            var k in assets
                                .Keys.Where(k => k.StartsWith(basis + "-") && char.IsDigit(k[^1]))
                                .ToArray()
                        )
                            assets.Remove(k);
                        assets[asset] = ReadWave(
                            Path.Combine(
                                AppContext.BaseDirectory,
                                "WebWallpaper",
                                "audio",
                                asset + ".wav"
                            )
                        );
                    }
                    active = assets.TryGetValue(asset, out var data)
                        ? new Voice(data, phase == "void")
                        : null;
                    fade = 0;
                    fadeLength = (int)(
                        Rate
                        * (
                            phase == "idle" ? .06
                            : phase == "void" ? .25
                            : .48
                        )
                    );
                    if (phase == "devour")
                    {
                        previous = null;
                        fadeLength = (int)(Rate * .025);
                    }
                }
                bool wrote = false;
                for (int i = 0; i < Buffers; i++)
                {
                    if (queued[i] && (Marshal.PtrToStructure<Header>(hs[i]).Flags & WHDR_DONE) == 0)
                        continue;
                    if (active == null && previous == null)
                    {
                        queued[i] = false;
                        continue;
                    }
                    for (int j = 0; j < Frames; j++)
                    {
                        float u = Math.Min(1f, fade / (float)Math.Max(1, fadeLength));
                        float incoming = (float)Math.Sin(u * Math.PI * .5),
                            outgoing = (float)Math.Cos(u * Math.PI * .5);
                        level += (target - level) * .002f;
                        for (int c = 0; c < 2; c++)
                        {
                            float x =
                                (
                                    (active?.Sample(c) ?? 0) * incoming
                                    + (previous?.Sample(c) ?? 0) * outgoing
                                ) * level;
                            pcm[2 * j + c] = (short)Math.Clamp(x * 32767, -32767, 32767);
                        }
                        active?.Advance();
                        previous?.Advance();
                        if (fade < fadeLength)
                            fade++;
                        else
                            previous = null;
                    }
                    if (active != null && !active.Loop && active.Pos >= active.Data.Length / 2)
                        active = null;
                    Marshal.Copy(pcm, 0, ds[i], pcm.Length);
                    code = waveOutWrite(device, hs[i], hsize);
                    if (code != 0)
                        throw new IOException("waveOutWrite error " + code);
                    queued[i] = true;
                    wrote = true;
                    Interlocked.Add(ref renderedFrames, Frames);
                }
                if (phase == "idle" && active == null && previous == null)
                {
                    for (int i = 0; i < Buffers; i++)
                        if (
                            queued[i]
                            && (Marshal.PtrToStructure<Header>(hs[i]).Flags & WHDR_DONE) != 0
                        )
                            queued[i] = false;
                }
                if (active == null && previous == null && !queued.Any(q => q))
                    wake.WaitOne();
                else if (!wrote)
                    wake.WaitOne(4);
                else
                    Thread.Sleep(2);
            }
        }
        catch (Exception ex)
        {
            log("Native Devour audio unavailable: " + ex.Message);
        }
        finally
        {
            ready = false;
            if (device != IntPtr.Zero)
            {
                waveOutReset(device);
                for (int i = 0; i < Buffers; i++)
                    if (prepared[i])
                        waveOutUnprepareHeader(device, hs[i], hsize);
                waveOutClose(device);
            }
            foreach (var h in hs)
                if (h != IntPtr.Zero)
                    Marshal.FreeHGlobal(h);
            foreach (var d in ds)
                if (d != IntPtr.Zero)
                    Marshal.FreeHGlobal(d);
        }
    }

    public void Dispose()
    {
        closing = true;
        wake.Set();
        if (worker.Join(1500))
            wake.Dispose();
    }
}
