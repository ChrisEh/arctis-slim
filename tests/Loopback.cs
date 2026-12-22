using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

/// <summary>Plays a quiet tone on one output and measures how strongly it arrives there on each channel, after all Windows effects.</summary>
static class Loopback
{
    /// <summary>Left and right level of the tone in dB relative to what was played.</summary>
    public static double[] Tone(string device, double hz, bool rightToo, double amplitude, int ms)
    {
        var en = (IMMDeviceEnumerator)new Enumerator(); IMMDevice dev; en.GetDevice(device, out dev);
        var play = Client(dev); var rec = Client(dev); IntPtr fmt; play.GetMixFormat(out fmt);
        int ch = Marshal.ReadInt16(fmt, 2), rate = Marshal.ReadInt32(fmt, 4), bits = Marshal.ReadInt16(fmt, 14);
        if (bits != 32) throw new Exception("unexpected mix format");
        var none = Guid.Empty;
        Marshal.ThrowExceptionForHR(play.Initialize(0, 0, 2000000, 0, fmt, ref none)); Marshal.ThrowExceptionForHR(rec.Initialize(0, 0x20000, 5000000, 0, fmt, ref none));
        object o; Guid r = typeof(IAudioRenderClient).GUID, c = typeof(IAudioCaptureClient).GUID;
        play.GetService(ref r, out o); var render = (IAudioRenderClient)o; rec.GetService(ref c, out o); var capture = (IAudioCaptureClient)o;
        int size; play.GetBufferSize(out size); var got = new List<float>(); long n = 0; IntPtr p;
        rec.Start(); play.Start(); var end = DateTime.UtcNow.AddMilliseconds(ms);
        while (DateTime.UtcNow < end)
        {
            int pad; play.GetCurrentPadding(out pad); int free = size - pad;
            if (free > 0 && render.GetBuffer(free, out p) == 0)
            {
                var b = new float[free * ch];
                for (int i = 0; i < free; i++, n++) { float v = (float)(amplitude * Math.Min(1, n / 4800.0) * Math.Sin(2 * Math.PI * hz * n / rate)); b[i * ch] = v; if (rightToo) b[i * ch + 1] = v; }
                Marshal.Copy(b, 0, p, b.Length); render.ReleaseBuffer(free, 0);
            }
            int frames, flags; long a1, a2;
            while (capture.GetBuffer(out p, out frames, out flags, out a1, out a2) == 0 && frames > 0) { var b = new float[frames * ch]; if ((flags & 2) == 0) Marshal.Copy(p, b, 0, b.Length); got.AddRange(b); capture.ReleaseBuffer(frames); }
            Thread.Sleep(5);
        }
        play.Stop(); rec.Stop(); Marshal.FreeCoTaskMem(fmt);
        // Only the middle second counts, and only the energy at the tone's own frequency.
        int total = got.Count / ch, len = Math.Min(rate, total / 2), from = total - len - rate / 20; var res = new double[2];
        for (int k = 0; k < 2; k++)
        {
            double re = 0, im = 0; for (int i = 0; i < len; i++) { double x = got[(from + i) * ch + k], w = 2 * Math.PI * hz * i / rate; re += x * Math.Cos(w); im += x * Math.Sin(w); }
            res[k] = Math.Round(20 * Math.Log10(Math.Max(1e-6, 2 * Math.Sqrt(re * re + im * im) / len / amplitude)), 1);
        }
        return res;
    }

    static IAudioClient Client(IMMDevice d) { object o; var g = typeof(IAudioClient).GUID; Marshal.ThrowExceptionForHR(d.Activate(ref g, 23, IntPtr.Zero, out o)); return (IAudioClient)o; }

    const ComInterfaceType U = ComInterfaceType.InterfaceIsIUnknown;
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(U)] interface IMMDeviceEnumerator { void EnumAudioEndpoints(); void GetDefaultAudioEndpoint(); void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(U)] interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(U)] interface IAudioClient
    {
        [PreserveSig] int Initialize(int share, int flags, long dur, long period, IntPtr fmt, ref Guid session); void GetBufferSize(out int n); void GetStreamLatency(out long l); void GetCurrentPadding(out int n);
        void IsFormatSupported(); void GetMixFormat(out IntPtr f); void GetDevicePeriod(out long a, out long b); void Start(); void Stop(); void Reset(); void SetEventHandle(IntPtr h); void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }
    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(U)] interface IAudioRenderClient { [PreserveSig] int GetBuffer(int n, out IntPtr p); void ReleaseBuffer(int n, int flags); }
    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(U)] interface IAudioCaptureClient { [PreserveSig] int GetBuffer(out IntPtr p, out int n, out int flags, out long a, out long b); void ReleaseBuffer(int n); }
}
