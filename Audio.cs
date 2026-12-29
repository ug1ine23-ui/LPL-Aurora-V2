using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AuroraLite
{
    internal sealed class AudioSnapshot
    {
        public readonly double[] Bands;
        public readonly double Level, Bass, Mid, Treble, Transient, Impact;
        public readonly bool Beat;
        public AudioSnapshot(double[] b, double level, double bass, bool beat, double transient = 0, double impact = 0)
        {
            Impact = impact;
            Bands = b;
            Level = level;
            Bass = bass;
            Mid = Group(b, 7, 19);
            Treble = Group(b, 19, 28);
            Beat = beat;
            Transient = transient;
        }

        internal static double Group(double[] b, int from, int to)
        {
            double mean = 0, peak = 0;
            for (int i = from; i < to; i++)
            {
                mean += b[i];
                peak = Math.Max(peak, b[i]);
            }

            return .55 * mean / (to - from) + .45 * peak;
        }

        public static readonly AudioSnapshot Silence = new AudioSnapshot(new double[28], 0, 0, false);
    }

    // Windows 播放端回环，不使用麦克风、不保存音频、不联网。
    internal sealed class LoopbackAudio : IDisposable
    {
        Thread worker;
        string endpointId;
        volatile string endpointLabel = "系统默认";
        long sampleFrames;
        volatile bool stop;
        volatile AudioSnapshot snapshot = AudioSnapshot.Silence;
        volatile string error;
        volatile bool running;
        public AudioSnapshot Snapshot
        {
            get
            {
                return snapshot;
            }
        }

        public string Error
        {
            get
            {
                return error;
            }
        }

        public bool Running
        {
            get
            {
                return running && !stop;
            }
        }

        public string EndpointLabel
        {
            get
            {
                return endpointLabel;
            }
        }

        public long SampleFrames
        {
            get
            {
                return Interlocked.Read(ref sampleFrames);
            }
        }

        public bool Starting
        {
            get
            {
                return worker != null && worker.IsAlive && !running && !stop;
            }
        }

        public void Start(string id = null)
        {
            if (worker != null && worker.IsAlive)
                return;
            stop = false;
            endpointId = id;
            Interlocked.Exchange(ref sampleFrames, 0);
            error = null;
            snapshot = AudioSnapshot.Silence;
            worker = new Thread(Capture)
            {
                IsBackground = true,
                Name = "Aurora audio"
            };
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
        }

        public void RequestStop()
        {
            stop = true;
            snapshot = AudioSnapshot.Silence;
        }

        public void Dispose()
        {
            RequestStop();
            var t = worker;
            if (t != null && t.IsAlive && t != Thread.CurrentThread)
                t.Join(400);
        }

        private void Capture()
        {
            object en = null, dev = null, client = null, capture = null;
            IntPtr fmt = IntPtr.Zero;
            IAudioClient ac = null;
            try
            {
                en = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
                var enumerator = (IMMDeviceEnumerator)en;
                IMMDevice endpoint;
                if (String.IsNullOrEmpty(endpointId))
                    Check(enumerator.GetDefaultAudioEndpoint(0, 1, out endpoint));
                else
                    Check(enumerator.GetDevice(endpointId, out endpoint));
                dev = endpoint;
                endpointLabel = FriendlyName(endpoint);
                Guid aid = typeof(IAudioClient).GUID;
                Check(endpoint.Activate(ref aid, 23, IntPtr.Zero, out client));
                ac = (IAudioClient)client;
                Check(ac.GetMixFormat(out fmt));
                int tag = (ushort)Marshal.ReadInt16(fmt, 0), channels = (ushort)Marshal.ReadInt16(fmt, 2), rate = Marshal.ReadInt32(fmt, 4), align = (ushort)Marshal.ReadInt16(fmt, 12), bits = (ushort)Marshal.ReadInt16(fmt, 14);
                if (tag == 65534)
                    tag = Marshal.ReadInt32(fmt, 24);
                if (channels < 1 || channels > 32 || rate < 8000 || align < 1 || ((tag != 3 || bits != 32) && (tag != 1 || (bits != 16 && bits != 24 && bits != 32))))
                    throw new Exception("默认播放设备格式不支持。");
                Check(ac.Initialize(0, 0x00020000, 1000000, 0, fmt, IntPtr.Zero));
                Guid cid = typeof(IAudioCaptureClient).GUID;
                Check(ac.GetService(ref cid, out capture));
                var cc = (IAudioCaptureClient)capture;
                Check(ac.Start());
                running = true;
                var analyzer = new SpectrumAnalyzer(rate);
                var buffer = new byte[0];
                DateTime lastPacket = DateTime.UtcNow;
                while (!stop)
                {
                    uint count;
                    Check(cc.GetNextPacketSize(out count));
                    if (count == 0 && (DateTime.UtcNow - lastPacket).TotalMilliseconds > 300)
                        snapshot = AudioSnapshot.Silence;
                    while (count > 0 && !stop)
                    {
                        lastPacket = DateTime.UtcNow;
                        IntPtr ptr;
                        uint frames, flags;
                        ulong pos, qpc;
                        Check(cc.GetBuffer(out ptr, out frames, out flags, out pos, out qpc));
                        try
                        {
                            Interlocked.Add(ref sampleFrames, frames);
                            int len = checked((int)frames * align);
                            if (buffer.Length < len)
                                buffer = new byte[len];
                            bool silent = (flags & 2) != 0;
                            if (!silent && len > 0)
                                Marshal.Copy(ptr, buffer, 0, len);
                            int bytes = bits / 8;
                            for (int i = 0; i < frames; i++)
                            {
                                double value = 0;
                                if (!silent)
                                {
                                    for (int c = 0; c < channels; c++)
                                    {
                                        int q = i * align + c * bytes;
                                        double v = 0;
                                        if (tag == 3)
                                            v = BitConverter.ToSingle(buffer, q);
                                        else if (bits == 16)
                                            v = BitConverter.ToInt16(buffer, q) / 32768.0;
                                        else if (bits == 24)
                                        {
                                            int a = buffer[q] | buffer[q + 1] << 8 | buffer[q + 2] << 16;
                                            if ((a & 0x800000) != 0)
                                                a |= unchecked((int)0xff000000);
                                            v = a / 8388608.0;
                                        }
                                        else
                                            v = BitConverter.ToInt32(buffer, q) / 2147483648.0;
                                        if (!Double.IsNaN(v) && !Double.IsInfinity(v))
                                            if (Math.Abs(v) > Math.Abs(value))
                                                value = v;
                                    }
                                }

                                var next = analyzer.Push(Math.Max(-1, Math.Min(1, value)));
                                if (next != null)
                                    snapshot = next;
                            }
                        }
                        finally
                        {
                            Check(cc.ReleaseBuffer(frames));
                        }

                        Check(cc.GetNextPacketSize(out count));
                    }

                    Thread.Sleep(10);
                }
            }
            catch (Exception ex)
            {
                if (!stop)
                    error = ex.Message;
            }
            finally
            {
                running = false;
                snapshot = AudioSnapshot.Silence;
                if (ac != null)
                    try
                    {
                        ac.Stop();
                    }
                    catch
                    {
                    }

                if (fmt != IntPtr.Zero)
                    Marshal.FreeCoTaskMem(fmt);
                Release(capture);
                Release(client);
                Release(dev);
                Release(en);
            }
        }

        internal sealed class AudioEndpoint
        {
            public string Id, Label;
            public override string ToString()
            {
                return Label;
            }
        }

        public static List<AudioEndpoint> ListEndpoints()
        {
            var items = new List<AudioEndpoint>();
            items.Add(new AudioEndpoint { Label = "系统默认播放设备" });
            object en = null;
            IMMDeviceCollection list = null;
            try
            {
                en = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
                Check(((IMMDeviceEnumerator)en).EnumAudioEndpoints(0, 1, out list));
                uint n;
                Check(list.GetCount(out n));
                for (uint i = 0; i < n; i++)
                {
                    IMMDevice d = null;
                    IntPtr p = IntPtr.Zero;
                    try
                    {
                        Check(list.Item(i, out d));
                        Check(d.GetId(out p));
                        items.Add(new AudioEndpoint { Id = Marshal.PtrToStringUni(p), Label = FriendlyName(d) });
                    }
                    finally
                    {
                        if (p != IntPtr.Zero)
                            Marshal.FreeCoTaskMem(p);
                        Release(d);
                    }
                }
            }
            finally
            {
                Release(list);
                Release(en);
            }

            return items;
        }

        static string FriendlyName(IMMDevice d)
        {
            IPropertyStore store = null;
            PropVariant val = new PropVariant();
            try
            {
                Check(d.OpenPropertyStore(0, out store));
                var key = new PropertyKey
                {
                    Format = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
                    Id = 14
                };
                Check(store.GetValue(ref key, out val));
                return val.Type == 31 && val.Pointer != IntPtr.Zero ? Marshal.PtrToStringUni(val.Pointer) : "Windows 播放设备";
            }
            catch
            {
                return "Windows 播放设备";
            }
            finally
            {
                PropVariantClear(ref val);
                Release(store);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PropertyKey
        {
            public Guid Format;
            public uint Id;
        }

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        struct PropVariant
        {
            [FieldOffset(0)]
            public ushort Type;
            [FieldOffset(8)]
            public IntPtr Pointer;
        }

        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PropVariant value);
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig]
            int GetCount(out uint count);
            [PreserveSig]
            int Item(uint index, out IMMDevice device);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig]
            int GetCount(out uint count);
            [PreserveSig]
            int GetAt(uint index, out PropertyKey key);
            [PreserveSig]
            int GetValue(ref PropertyKey key, out PropVariant value);
            [PreserveSig]
            int SetValue(ref PropertyKey key, ref PropVariant value);
            [PreserveSig]
            int Commit();
        }

        static void Release(object x)
        {
            if (x != null && Marshal.IsComObject(x))
                try
                {
                    Marshal.FinalReleaseComObject(x);
                }
                catch
                {
                }
        }

        static void Check(int hr)
        {
            if (hr < 0)
                Marshal.ThrowExceptionForHR(hr);
        }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection collection);
            [PreserveSig]
            int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            [PreserveSig]
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig]
            int RegisterEndpointNotificationCallback(IntPtr callback);
            [PreserveSig]
            int UnregisterEndpointNotificationCallback(IntPtr callback);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, int context, IntPtr paramsPtr, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
            [PreserveSig]
            int OpenPropertyStore(int access, out IPropertyStore store);
            [PreserveSig]
            int GetId(out IntPtr id);
            [PreserveSig]
            int GetState(out uint state);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            [PreserveSig]
            int Initialize(int shareMode, uint streamFlags, long duration, long period, IntPtr format, IntPtr sessionGuid);
            [PreserveSig]
            int GetBufferSize(out uint frames);
            [PreserveSig]
            int GetStreamLatency(out long latency);
            [PreserveSig]
            int GetCurrentPadding(out uint frames);
            [PreserveSig]
            int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
            [PreserveSig]
            int GetMixFormat(out IntPtr format);
            [PreserveSig]
            int GetDevicePeriod(out long defaultPeriod, out long minPeriod);
            [PreserveSig]
            int Start();
            [PreserveSig]
            int Stop();
            [PreserveSig]
            int Reset();
            [PreserveSig]
            int SetEventHandle(IntPtr handle);
            [PreserveSig]
            int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        }

        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioCaptureClient
        {
            [PreserveSig]
            int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
            [PreserveSig]
            int ReleaseBuffer(uint frames);
            [PreserveSig]
            int GetNextPacketSize(out uint frames);
        }
    }

    // 分别分析各个播放端，合并分析结果以兼顾分应用路由，避免叠加原始信号造成削波。
    internal sealed class AudioCaptureHub : IDisposable
    {
        public const string All = "@all";
        readonly object gate = new object ();
        LoopbackAudio[] sources = new LoopbackAudio[0];
        AudioSnapshot[] previous = new AudioSnapshot[0];
        AudioSnapshot merged = AudioSnapshot.Silence;
        int generation;
        bool creating;
        string failure;
        string selected;
        public bool Running
        {
            get
            {
                lock (gate)
                    return sources.Any(x => x.Running);
            }
        }

        public bool Starting
        {
            get
            {
                lock (gate)
                    return creating || (!sources.Any(x => x.Running) && sources.Any(x => x.Starting));
            }
        }

        public string Error
        {
            get
            {
                lock (gate)
                {
                    if (creating || sources.Any(x => x.Running || x.Starting))
                        return null;
                    return failure ?? sources.Select(x => x.Error).FirstOrDefault(x => x != null);
                }
            }
        }

        public long SampleFrames
        {
            get
            {
                lock (gate)
                    return sources.Sum(x => x.SampleFrames);
            }
        }

        public string EndpointLabel
        {
            get
            {
                lock (gate)
                    return selected == All ? "全部播放设备 " + sources.Count(x => x.Running) + "/" + sources.Length + " 已连接" : sources.Length > 0 ? sources[0].EndpointLabel : "播放设备";
            }
        }

        public AudioSnapshot Snapshot
        {
            get
            {
                lock (gate)
                {
                    if (sources.Length == 0)
                        return AudioSnapshot.Silence;
                    if (previous.Length != sources.Length)
                        previous = new AudioSnapshot[sources.Length];
                    bool freshBeat = false, changed = false;
                    for (int i = 0; i < sources.Length; i++)
                    {
                        var next = sources[i].Snapshot;
                        if (Object.ReferenceEquals(next, previous[i]))
                            continue;
                        previous[i] = next;
                        changed = true;
                        freshBeat |= next.Beat;
                    }

                    if (!changed)
                        return merged;
                    if (sources.Length == 1)
                        return merged = previous[0];
                    var all = Merge(previous);
                    merged = new AudioSnapshot(all.Bands, all.Level, all.Bass, freshBeat, all.Transient);
                    return merged;
                }
            }
        }

        internal static AudioSnapshot Merge(IEnumerable<AudioSnapshot> frames)
        {
            double[] bands = new double[28];
            double level = 0, bass = 0, transient = 0;
            bool beat = false;
            foreach (var a in frames)
            {
                if (a == null)
                    continue;
                for (int i = 0; i < bands.Length; i++)
                    bands[i] = Math.Max(bands[i], a.Bands[i]);
                level = Math.Max(level, a.Level);
                bass = Math.Max(bass, a.Bass);
                transient = Math.Max(transient, a.Transient);
                beat |= a.Beat;
            }

            return new AudioSnapshot(bands, level, bass, beat, transient);
        }

        public void Start(string id)
        {
            int token;
            lock (gate)
            {
                if (creating || sources.Any(x => x.Running || x.Starting))
                    return;
                selected = id;
                failure = null;
                creating = true;
                token = ++generation;
            }

            Task.Run(() =>
            {
                try
                {
                    var ids = id == All ? LoopbackAudio.ListEndpoints().Where(x => x.Id != null).Select(x => x.Id).Distinct().ToList() : new List<string>
                    {
                        id
                    };
                    if (ids.Count == 0)
                        ids.Add(null);
                    lock (gate)
                    {
                        if (token != generation)
                            return;
                        var list = new List<LoopbackAudio>();
                        foreach (var endpoint in ids)
                        {
                            var capture = new LoopbackAudio();
                            capture.Start(endpoint);
                            list.Add(capture);
                        }

                        sources = list.ToArray();
                        previous = new AudioSnapshot[0];
                        merged = AudioSnapshot.Silence;
                        creating = false;
                    }
                }
                catch (Exception ex)
                {
                    lock (gate)
                    {
                        if (token == generation)
                        {
                            failure = ex.Message;
                            creating = false;
                        }
                    }
                }
            });
        }

        public Task StopAsync()
        {
            LoopbackAudio[] old;
            lock (gate)
            {
                generation++;
                creating = false;
                old = sources;
                sources = new LoopbackAudio[0];
                previous = new AudioSnapshot[0];
                merged = AudioSnapshot.Silence;
                failure = null;
                foreach (var x in old)
                    x.RequestStop();
            }

            return Task.Run(() =>
            {
                foreach (var x in old)
                    x.Dispose();
            });
        }

        public void Dispose()
        {
            StopAsync();
        }
    }

    // Interpolate FFT snapshots at render cadence, with separate attack and release.
    internal sealed class AudioEnvelope
    {
        readonly double[] bands = new double[28];
        double level, bass, transient, reference = .18, average, fast, impact;
        public double Depth = .72, Release = .14;
        // Compare a fast envelope with the recent local volume. Avoid pinning quiet passages at max.
        public void Reset()
        {
            Array.Clear(bands, 0, bands.Length);
            level = bass = transient = average = fast = impact = 0;
            reference = .18;
        }

        static double Step(double a, double b, double dt, double attack, double release)
        {
            double tau = b > a ? attack : release;
            return a + (b - a) * (1 - Math.Exp(-Math.Max(0, dt) / tau));
        }

        public AudioSnapshot Advance(AudioSnapshot s, double dt)
        {
            // Slow adaptive gain, silence gate, fast highs and slower lows.
            if (s.Level > .0025)
                reference = Step(reference, s.Level, dt, .65, 1.6);
            double adapt = Math.Max(.65, Math.Min(3.5, .29 / Math.Max(.025, reference)));
            double energy = .7 * s.Level + .3 * s.Bass;
            average = Step(average, energy, dt, .43, .65);
            fast = Step(fast, energy, dt, .016, .048);
            double delta = (fast - average) / (.018 + average);
            double target = Math.Max(-.75, Math.Min(1, delta * 1.6));
            impact = Step(impact, target, dt, .025, Release * .65);
            double motion = impact * Depth;
            double gate = ColorMath.Clamp((s.Level - .0006) / .004);
            double boost = adapt * gate;
            for (int i = 0; i < bands.Length; i++)
            {
                double position = i / 27.0;
                bands[i] = Step(bands[i], ColorMath.Clamp(s.Bands[i] * boost), dt, .034 - .020 * position, Release * (1.12 - .62 * position));
            }

            level = Step(level, ColorMath.Clamp(s.Level * boost), dt, .022, Release * .8);
            bass = Step(bass, ColorMath.Clamp(s.Bass * boost), dt, .032, Release);
            transient = Step(transient, ColorMath.Clamp(s.Transient * gate), dt, .012, .065);
            return new AudioSnapshot((double[])bands.Clone(), level, bass, s.Beat, transient, motion);
        }
    }

    internal sealed class SpectrumAnalyzer
    {
        const int N = 4096;
        readonly double[] samples = new double[N], r = new double[N], im = new double[N], window = new double[N];
        readonly int rate;
        readonly double[] previous = new double[28];
        int head, filled, since, refractory;
        double bassAverage = .03, fluxAverage = .018;
        public SpectrumAnalyzer(int rate)
        {
            this.rate = rate;
            for (int i = 0; i < N; i++)
                window[i] = .5 - .5 * Math.Cos(2 * Math.PI * i / (N - 1));
        }

        public AudioSnapshot Push(double sample)
        {
            samples[head] = sample;
            head = (head + 1) % N;
            filled = Math.Min(N, filled + 1);
            if (++since < Math.Max(256, rate / 50) || filled < N)
                return null;
            since = 0;
            double rms = 0;
            for (int i = 0; i < N; i++)
            {
                double x = samples[(head + i) % N];
                r[i] = x * window[i];
                im[i] = 0;
                rms += x * x;
            }

            if (rms > 0)
                Fft(r, im);
            double[] values = new double[28];
            double upper = Math.Min(20000, rate * .48), flux = 0;
            double level = Math.Min(1, Math.Sqrt(rms / N) * 3.1);
            if (rms == 0)
                Array.Clear(previous, 0, previous.Length);
            else
                for (int band = 0; band < 28; band++)
                {
                    double low = 25 * Math.Pow(upper / 25, band / 28.0), high = 25 * Math.Pow(upper / 25, (band + 1) / 28.0);
                    double left = low * N / rate, right = high * N / rate;
                    int first = Math.Max(1, (int)Math.Floor(left - .5)), last = Math.Min(N / 2, (int)Math.Ceiling(right + .5));
                    double peak = 0;
                    for (int k = first; k <= last; k++)
                    {
                        double overlap = Math.Max(0, Math.Min(right, k + .5) - Math.Max(left, k - .5));
                        if (overlap <= 0)
                            continue;
                        double magnitude = Math.Sqrt(r[k] * r[k] + im[k] * im[k]) * 4 / N;
                        peak = Math.Max(peak, magnitude * Math.Sqrt(overlap));
                    }

                    double value = ColorMath.Clamp(Math.Log(1 + peak * 16) / Math.Log(17));
                    values[band] = value;
                    flux += Math.Max(0, value - previous[band]);
                    previous[band] = value;
                }

            flux /= 28;
            double bass = AudioSnapshot.Group(values, 0, 7);
            bool beat = level > .02 && refractory == 0 && ((bass > .11 && bass > bassAverage * 1.36) || (flux > .025 && flux > fluxAverage * 2.1));
            bassAverage = .94 * bassAverage + .06 * bass;
            fluxAverage = .91 * fluxAverage + .09 * flux;
            if (beat)
                refractory = 6;
            else if (refractory > 0)
                refractory--;
            return new AudioSnapshot(values, level, bass, beat, ColorMath.Clamp(flux * 9));
        }

        // The 4096-point FFT always uses the same rotations at every level.
        static readonly double[] cosTable = new double[N / 2], sinTable = new double[N / 2];
        static SpectrumAnalyzer()
        {
            for (int j = 0; j < N / 2; j++)
            {
                double angle = (-2 * Math.PI / N) * j;
                cosTable[j] = Math.Cos(angle);
                sinTable[j] = Math.Sin(angle);
            }
        }

        static void Fft(double[] a, double[] b)
        {
            int n = a.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1)
                    j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    double t = a[i];
                    a[i] = a[j];
                    a[j] = t;
                    t = b[i];
                    b[i] = b[j];
                    b[j] = t;
                }
            }

            for (int len = 2; len <= n; len <<= 1)
            {
                int stride = N / len;
                for (int i = 0; i < n; i += len)
                    for (int j = 0; j < len / 2; j++)
                    {
                        int u = i + j, v = u + len / 2;
                        double w = cosTable[stride * j], z = sinTable[stride * j], x = a[v] * w - b[v] * z, y = a[v] * z + b[v] * w;
                        a[v] = a[u] - x;
                        b[v] = b[u] - y;
                        a[u] += x;
                        b[u] += y;
                    }
            }
        }
    }
}
