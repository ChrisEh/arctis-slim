using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace ArctisSlim
{
    /// <summary>Plays the headset microphone back to the headset and measures its level. Nothing is recorded or stored.</summary>
    public sealed class MicPreview : IDisposable
    {
        const int Rate = 48000, BufferMs = 10, Buffers = 8, BufferBytes = Rate * BufferMs / 1000 * 2;
        const int Done = 1, Prepared = 2, InQueue = 16;
        volatile bool stop; volatile float level; Thread worker;

        /// <summary>Loudest sample of the last moments, 0 to 1.</summary>
        public float Level { get { return level; } }
        public int BuffersPlayed { get; private set; }
        /// <summary>Raised on a worker thread when the preview ends; the text is null after a normal stop.</summary>
        public event Action<string> Ended;

        public void Start(string microphone, string output)
        {
            stop = false; BuffersPlayed = 0;
            worker = new Thread(delegate()
            {
                string problem = null;
                try { Run(microphone, output); } catch (Exception e) { problem = e.Message; }
                level = 0; if (Ended != null) Ended(problem);
            }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            worker.Start();
        }

        public void Dispose() { stop = true; if (worker != null) worker.Join(1000); worker = null; }

        void Run(string microphone, string output)
        {
            int inId = Find(microphone, waveInGetNumDevs(), waveInMessage), outId = Find(output, waveOutGetNumDevs(), waveOutMessage);
            if (inId < 0) throw new InvalidOperationException("The headset microphone was not found.");
            if (outId < 0) throw new InvalidOperationException("The headset output was not found.");
            var f = new WaveFormat { Tag = 1, Channels = 1, Rate = Rate, BytesPerSec = Rate * 2, Block = 2, Bits = 16 };
            IntPtr hin = IntPtr.Zero, hout = IntPtr.Zero; int size = Marshal.SizeOf(typeof(Header));
            var inH = new IntPtr[Buffers]; var outH = new IntPtr[Buffers];
            using (var ready = new AutoResetEvent(false))
                try
                {
                    Ok(waveOutOpen(out hout, outId, ref f, IntPtr.Zero, IntPtr.Zero, 0), "The headset output is not available.");
                    Ok(waveInOpen(out hin, inId, ref f, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000), "The microphone is not available. Check the Windows microphone permission.");
                    for (int i = 0; i < Buffers; i++)
                    {
                        inH[i] = NewHeader(size); outH[i] = NewHeader(size);
                        waveInPrepareHeader(hin, inH[i], size); waveInAddBuffer(hin, inH[i], size); waveOutPrepareHeader(hout, outH[i], size);
                    }
                    Ok(waveInStart(hin), "The microphone could not be started.");
                    var samples = new short[BufferBytes / 2]; int next = 0, idle = 0;
                    while (!stop)
                    {
                        if (!ready.WaitOne(200)) { if (++idle > 10) throw new InvalidOperationException("The microphone stopped sending sound."); continue; }
                        idle = 0;
                        for (; ; next = (next + 1) % Buffers)
                        {
                            var h = (Header)Marshal.PtrToStructure(inH[next], typeof(Header));
                            if ((h.Flags & Done) == 0) break;
                            int n = h.Recorded / 2; Marshal.Copy(h.Data, samples, 0, n);
                            int peak = 0; for (int i = 0; i < n; i++) peak = Math.Max(peak, Math.Abs((int)samples[i]));
                            level = Math.Max(peak / 32768f, level * 0.93f);
                            Play(hout, outH, samples, n, size);
                            Ok(waveInAddBuffer(hin, inH[next], size), "The microphone was disconnected.");
                        }
                    }
                }
                finally
                {
                    if (hin != IntPtr.Zero) { waveInReset(hin); foreach (var h in inH) if (h != IntPtr.Zero) waveInUnprepareHeader(hin, h, size); waveInClose(hin); }
                    if (hout != IntPtr.Zero) { waveOutReset(hout); foreach (var h in outH) if (h != IntPtr.Zero) waveOutUnprepareHeader(hout, h, size); waveOutClose(hout); }
                    foreach (var h in inH) Marshal.FreeHGlobal(h); foreach (var h in outH) Marshal.FreeHGlobal(h);
                }
        }

        // Uses any free buffer. If all are queued the sound is dropped, so the delay cannot grow.
        void Play(IntPtr hout, IntPtr[] headers, short[] samples, int n, int size)
        {
            foreach (var p in headers)
            {
                var h = (Header)Marshal.PtrToStructure(p, typeof(Header));
                if ((h.Flags & InQueue) != 0) continue;
                Marshal.Copy(samples, 0, h.Data, n); h.Length = n * 2; Marshal.StructureToPtr(h, p, false);
                Ok(waveOutWrite(hout, p, size), "The headset output was disconnected."); BuffersPlayed++; return;
            }
        }

        // Header and sound data share one allocation.
        static IntPtr NewHeader(int size)
        {
            IntPtr p = Marshal.AllocHGlobal(size + BufferBytes);
            Marshal.StructureToPtr(new Header { Data = new IntPtr(p.ToInt64() + size), Length = BufferBytes }, p, false); return p;
        }

        static void Ok(int result, string message) { if (result != 0) throw new InvalidOperationException(message); }

        // Matches the old numbered wave devices to a Windows endpoint id; their names are cut off at 31 characters.
        delegate int Message(IntPtr id, int msg, IntPtr a, IntPtr b);
        static int Find(string endpoint, int count, Message send)
        {
            if (endpoint == null) return -1;
            IntPtr buf = Marshal.AllocHGlobal(1024);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    if (send(new IntPtr(i), 0x812, buf, IntPtr.Zero) != 0) continue;      // DRV_QUERYFUNCTIONINSTANCEIDSIZE
                    int len = Marshal.ReadInt32(buf); if (len <= 0 || len > 1024) continue;
                    if (send(new IntPtr(i), 0x811, buf, new IntPtr(len)) != 0) continue;  // DRV_QUERYFUNCTIONINSTANCEID
                    if (endpoint.Equals(Marshal.PtrToStringUni(buf), StringComparison.OrdinalIgnoreCase)) return i;
                }
                return -1;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)] struct WaveFormat { public short Tag, Channels; public int Rate, BytesPerSec; public short Block, Bits, Extra; }
        [StructLayout(LayoutKind.Sequential)] struct Header { public IntPtr Data; public int Length, Recorded; public IntPtr User; public int Flags, Loops; public IntPtr Next, Reserved; }
        const string Mm = "winmm.dll";
        [DllImport(Mm)] static extern int waveInGetNumDevs(); [DllImport(Mm)] static extern int waveOutGetNumDevs();
        [DllImport(Mm)] static extern int waveInMessage(IntPtr h, int m, IntPtr a, IntPtr b); [DllImport(Mm)] static extern int waveOutMessage(IntPtr h, int m, IntPtr a, IntPtr b);
        [DllImport(Mm)] static extern int waveInOpen(out IntPtr h, int id, ref WaveFormat f, IntPtr cb, IntPtr inst, int flags); [DllImport(Mm)] static extern int waveOutOpen(out IntPtr h, int id, ref WaveFormat f, IntPtr cb, IntPtr inst, int flags);
        [DllImport(Mm)] static extern int waveInPrepareHeader(IntPtr h, IntPtr p, int n); [DllImport(Mm)] static extern int waveOutPrepareHeader(IntPtr h, IntPtr p, int n);
        [DllImport(Mm)] static extern int waveInUnprepareHeader(IntPtr h, IntPtr p, int n); [DllImport(Mm)] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr p, int n);
        [DllImport(Mm)] static extern int waveInAddBuffer(IntPtr h, IntPtr p, int n); [DllImport(Mm)] static extern int waveOutWrite(IntPtr h, IntPtr p, int n);
        [DllImport(Mm)] static extern int waveInStart(IntPtr h); [DllImport(Mm)] static extern int waveInReset(IntPtr h); [DllImport(Mm)] static extern int waveOutReset(IntPtr h);
        [DllImport(Mm)] static extern int waveInClose(IntPtr h); [DllImport(Mm)] static extern int waveOutClose(IntPtr h);
    }
}
