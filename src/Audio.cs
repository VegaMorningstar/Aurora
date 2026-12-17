using System;
using System.Runtime.InteropServices;

namespace Aurora
{
    // The parts of Windows Core Audio used below. Keep every method, used or not, in this
    // order: Windows finds them by position, not by name.
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorClass { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        void Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
        void OpenPropertyStore(int access, out IntPtr store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        void Initialize(int shareMode, int flags, long duration, long periodicity, IntPtr format, IntPtr session);
        void GetBufferSize(out int frames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out int frames);
        void IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod(out long defaultPeriod, out long minPeriod);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr handle);
        void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        void GetBuffer(out IntPtr data, out int frames, out int flags, out long devicePosition, out long qpcPosition);
        void ReleaseBuffer(int frames);
        void GetNextPacketSize(out int frames);
    }

    // Listens to whatever the default output device is playing (WASAPI loopback).
    // The microphone is never opened and nothing is stored or sent anywhere.
    public sealed class LoopbackAudio : IDisposable
    {
        public const int FftSize = 1024;

        // the latest samples, mixed to mono, written round and round
        readonly float[] ring = new float[FftSize];
        int ringPos;
        IMMDeviceEnumerator enumerator;
        IAudioClient client;
        IAudioCaptureClient capture;
        string deviceId;
        int channels, blockAlign, bits;
        DateTime nextCheck = DateTime.MinValue;
        DateTime lastData = DateTime.UtcNow;

        public int SampleRate { get; private set; }

        // Starts listening to the default output.
        void Open()
        {
            if (enumerator == null) enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorClass();
            IMMDevice device;
            enumerator.GetDefaultAudioEndpoint(0, 0, out device);
            device.GetId(out deviceId);

            Guid iid = typeof(IAudioClient).GUID;
            object obj;
            device.Activate(ref iid, 23, IntPtr.Zero, out obj);
            client = (IAudioClient)obj;

            IntPtr format;
            client.GetMixFormat(out format);
            try
            {
                // the fields of WAVEFORMATEX, by position in bytes
                channels = Marshal.ReadInt16(format, 2);
                SampleRate = Marshal.ReadInt32(format, 4);
                blockAlign = Marshal.ReadInt16(format, 12);
                bits = Marshal.ReadInt16(format, 14);
                // shared mode, loopback, 200 ms buffer
                client.Initialize(0, 0x00020000, 2000000, 0, format, IntPtr.Zero);
            }
            finally { Marshal.FreeCoTaskMem(format); }

            Guid captureId = typeof(IAudioCaptureClient).GUID;
            client.GetService(ref captureId, out obj);
            capture = (IAudioCaptureClient)obj;
            client.Start();
        }

        void Close()
        {
            try { if (client != null) client.Stop(); }
            catch (COMException) { }
            if (capture != null) Marshal.ReleaseComObject(capture);
            if (client != null) Marshal.ReleaseComObject(client);
            capture = null;
            client = null;
        }

        // Reopens after the user switches speakers/headphones or the device drops.
        void CheckDevice()
        {
            DateTime now = DateTime.UtcNow;
            if (now < nextCheck) return;
            nextCheck = now.AddSeconds(2);
            try
            {
                if (capture != null)
                {
                    IMMDevice device;
                    string id;
                    enumerator.GetDefaultAudioEndpoint(0, 0, out device);
                    device.GetId(out id);
                    if (id == deviceId) return;
                    Close();
                }
                Open();
            }
            catch (Exception) { Close(); }      // no device, or it is busy: the next check tries again
        }

        // Drains pending packets. Returns false when nothing has played recently.
        public unsafe bool Poll()
        {
            CheckDevice();
            if (capture == null) return false;
            try
            {
                int packet;
                capture.GetNextPacketSize(out packet);
                while (packet > 0)
                {
                    IntPtr data;
                    int frames, flags;
                    long p, q;
                    capture.GetBuffer(out data, out frames, out flags, out p, out q);
                    bool silent = (flags & 2) != 0;     // AUDCLNT_BUFFERFLAGS_SILENT
                    for (int i = 0; i < frames; i++)
                    {
                        float sum = 0;
                        if (!silent)
                        {
                            byte* frame = (byte*)data + i * blockAlign;
                            for (int c = 0; c < channels; c++)
                            {
                                if (bits == 32) sum += ((float*)frame)[c];
                                else if (bits == 16) sum += ((short*)frame)[c] / 32768f;
                            }
                        }
                        ring[ringPos] = sum / channels;
                        ringPos = (ringPos + 1) % FftSize;
                    }
                    capture.ReleaseBuffer(frames);
                    if (frames > 0) lastData = DateTime.UtcNow;
                    capture.GetNextPacketSize(out packet);
                }
            }
            catch (COMException)        // the device went away
            {
                Close();
                return false;
            }
            return (DateTime.UtcNow - lastData).TotalMilliseconds < 150;
        }

        // The last FftSize samples, oldest first.
        public void CopyLatest(float[] destination)
        {
            for (int i = 0; i < FftSize; i++) destination[i] = ring[(ringPos + i) % FftSize];
        }

        public void Dispose() { Close(); }
    }

    // Turns raw samples into smoothed, auto-levelled frequency bands (0..1).
    public sealed class Spectrum
    {
        public const int Bands = 32;
        public readonly float[] Level = new float[Bands];
        public float Bass, Overall;     // averages of the six lowest bands and of all of them

        readonly float[] re = new float[LoopbackAudio.FftSize];
        readonly float[] im = new float[LoopbackAudio.FftSize];
        readonly float[] window = new float[LoopbackAudio.FftSize];
        readonly float[] target = new float[Bands];
        float peak = 0.02f;             // the recent loudest, which counts as full
        public float Gain = 1f;         // the player's orange slider

        public Spectrum()
        {
            // Hann window: fades both ends of each stretch of sound, so cutting it out adds no false notes
            for (int i = 0; i < window.Length; i++)
                window[i] = 0.5f - 0.5f * (float)Math.Cos(2 * Math.PI * i / (window.Length - 1));
        }

        // Takes the latest sound and moves the levels towards it.
        public void Analyze(LoopbackAudio audio)
        {
            audio.CopyLatest(re);
            for (int i = 0; i < re.Length; i++) { re[i] *= window[i]; im[i] = 0; }
            Fft(re, im);

            double binHz = (double)audio.SampleRate / LoopbackAudio.FftSize;
            double lo = 40, hi = 14000;     // hertz; every band covers the same musical interval
            float loudest = 0;
            for (int b = 0; b < Bands; b++)
            {
                int from = (int)(lo * Math.Pow(hi / lo, (double)b / Bands) / binHz);
                int to = (int)(lo * Math.Pow(hi / lo, (double)(b + 1) / Bands) / binHz);
                from = Math.Max(1, from);
                to = Math.Min(LoopbackAudio.FftSize / 2, Math.Max(from + 1, to));
                float max = 0;
                for (int k = from; k < to; k++)
                    max = Math.Max(max, re[k] * re[k] + im[k] * im[k]);
                // tilt upwards so highs, which carry less energy, still show
                target[b] = (float)Math.Sqrt(max) * 4f / LoopbackAudio.FftSize * (1f + b * 0.12f);
                loudest = Math.Max(loudest, target[b]);
            }

            // slow-falling peak, so quiet videos and loud music both fill the sky
            peak = Math.Max(0.02f, Math.Max(loudest, peak * 0.995f));
            for (int b = 0; b < Bands; b++) target[b] = Math.Min(1f, target[b] / peak * Gain);
            Smooth();
        }

        // Made-up levels for measuring compute without playing anything (--demo).
        public void Demo(double seconds)
        {
            for (int b = 0; b < Bands; b++)
                target[b] = (float)(0.4 + 0.35 * Math.Sin(seconds * 2.3 + b * 0.55));
            Smooth();
        }

        public void Silence()
        {
            Array.Clear(target, 0, Bands);
            Smooth();
        }

        void Smooth()
        {
            float bass = 0, all = 0;
            for (int b = 0; b < Bands; b++)
            {
                float rate = target[b] > Level[b] ? 0.55f : 0.12f;   // fast rise, slow fall
                Level[b] += (target[b] - Level[b]) * rate;
                if (b < 6) bass += Level[b];
                all += Level[b];
            }
            Bass = bass / 6;
            Overall = all / Bands;
        }

        // Fast Fourier transform in place. The length must be a power of two.
        static void Fft(float[] re, float[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    float t = re[i]; re[i] = re[j]; re[j] = t;
                    t = im[i]; im[i] = im[j]; im[j] = t;
                }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double angle = -2 * Math.PI / len;
                float wr = (float)Math.Cos(angle), wi = (float)Math.Sin(angle);
                for (int i = 0; i < n; i += len)
                {
                    float cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = a + len / 2;
                        float xr = re[b] * cr - im[b] * ci, xi = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - xr; im[b] = im[a] - xi;
                        re[a] += xr; im[a] += xi;
                        float next = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = next;
                    }
                }
            }
        }
    }
}
