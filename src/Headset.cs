using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace ArctisSlim
{
    /// <summary>One adjustable value: its command byte and where the 0x12 reply reports it.</summary>
    public sealed class Setting : Adjustable
    {
        public readonly byte Command; public readonly int Offset;
        Setting(string key, byte command, int offset, int min, int max) : base(key, min, max) { Command = command; Offset = offset; }
        public override int Write(int value) { return Headset.Write(this, value); }

        public static readonly Setting Sidetone = new Setting("sidetone", 0x39, 0, 0, 9);
        public static readonly Setting Limiter = new Setting("limiter", 0x27, 1, 0, 1);
        public static readonly Setting AutoOff = new Setting("autooff", 0x3C, 2, 0, 9);          // x10 minutes, 0 = never
        public static readonly Setting Equalizer = new Setting("eq", 0x2E, 3, 0, 6);
        public static readonly Setting MuteLight = new Setting("mutelight", 0x3E, 4, 0, 10);
        public static readonly Setting Brightness = new Setting("brightness", 0x85, 6, 0, 10);
        public static readonly Setting Timeout = new Setting("timeout", 0x60, 11, 3, 60);        // x10 seconds, steps of 3
        public static readonly Setting IdleMode = new Setting("idlemode", 0x89, 12, 0, 2);       // dim, off, screensaver
        public static readonly Setting BtAutoStart = new Setting("btautostart", 0x62, 13, 0, 1);
        public static readonly Setting BtMuteGame = new Setting("btmutegame", 0x63, 14, 0, 1);

        public static readonly Setting[] All = { Sidetone, Limiter, AutoOff, Equalizer, MuteLight, Brightness, Timeout, IdleMode, BtAutoStart, BtMuteGame };

        public override bool Accepts(int v)
        {
            if (!base.Accepts(v)) return false;
            if (this == AutoOff) return v <= 3 || v == 6 || v == 9;   // the values GG offers
            if (this == Timeout) return v % 3 == 0;                   // the station works in 30 s steps
            return true;
        }
    }

    public sealed class Status
    {
        public bool StationFound, HeadsetOn, SpareInCharger;
        public int Battery = -1, Spare;            // 0..4 bars, -1 = unknown; Spare is the battery in the station's charger
        /// <summary>The station reports no charge state, only bars. A battery in the charger that is not full is being charged.</summary>
        public bool SpareCharging { get { return SpareInCharger && Spare < 4; } }
        public byte[] Settings;                    // raw 0x12 reply, null = could not be read
        public string StationFirmware, RadioFirmware, HeadsetFirmware;
        public int Get(Setting s) { return Settings == null ? -1 : Settings[s.Offset]; }
    }

    /// <summary>Talks to the base station (USB 1038:1290, interface 0). Only documented commands are sent.</summary>
    public static class Headset
    {
        const int ReportLength = 33;
        const byte Check = 0xAA;
        static readonly object Gate = new object();

        public static Status ReadStatus(bool withFirmware)
        {
            var s = new Status();
            lock (Gate) using (var io = Open())
            {
                if (io == null) return s;
                ReadBattery(io, s);
                s.Settings = ReadSettings(io);
                if (withFirmware)
                {
                    // [minor, major] pairs: station MCU, station radio, headset MCU, headset radio
                    var r = Query(io, 0x10, delegate(byte[] d) { return d[1] != 0 && d[3] != 0 && d[11] == 0; });
                    if (r != null)
                    {
                        s.StationFirmware = r[1] + "." + r[0];
                        s.RadioFirmware = r[3] + "." + r[2];
                        if (r[5] != 0) s.HeadsetFirmware = r[5] + "." + r[4] + " / " + r[7] + "." + r[6];
                    }
                }
            }
            return s;
        }

        /// <summary>Reads only the connection and the batteries, which takes a few milliseconds.</summary>
        public static Status ReadBattery()
        {
            var s = new Status(); lock (Gate) using (var io = Open()) if (io != null) ReadBattery(io, s); return s;
        }
        static void ReadBattery(FileStream io, Status s)
        {
            s.StationFound = true;
            var r = Query(io, 0x41, delegate(byte[] d) { return (d[0] == 2 || d[0] == 4) && d[1] == 2 && d[11] == 0; });
            s.HeadsetOn = r != null && r[0] == 4;
            r = Query(io, 0x40, IsLevel);
            if (r != null && r[0] <= 4) s.Battery = r[0];
            r = Query(io, 0x42, IsLevel);
            s.SpareInCharger = r != null && r[0] >= 1 && r[0] <= 4; if (s.SpareInCharger) s.Spare = r[0];
        }

        /// <summary>Sends one value and reads it back. Returns what the station now reports, or -1.</summary>
        public static int Write(Setting s, int value)
        {
            if (!s.Accepts(value)) throw new ArgumentOutOfRangeException("value", s.Key + " does not accept " + value);
            lock (Gate) using (var io = Open())
            {
                if (io == null) return -1;
                int now = -1;
                for (int attempt = 0; attempt < 2 && now != value; attempt++)
                {
                    Send(io, s.Command, (byte)value);
                    Thread.Sleep(45);                       // GG leaves at least 35 ms between commands
                    var d = ReadSettings(io);
                    now = d == null ? -1 : d[s.Offset];
                }
                return now;
            }
        }

        /// <summary>Makes the current values survive a power cycle.</summary>
        public static bool Save()
        {
            lock (Gate) using (var io = Open())
            {
                if (io == null) return false;
                Send(io, 0x90, 0);
                Thread.Sleep(45);
                return true;
            }
        }

        static bool IsLevel(byte[] d) { return (d[0] <= 4 || d[0] == 0xFF) && d[1] == 0 && d[11] == 0; }

        // The idle timeout (byte 11) is never 0, which tells this reply apart from the ones GG's own polling causes.
        static byte[] ReadSettings(FileStream io) { return Query(io, 0x12, delegate(byte[] d) { return d[11] != 0; }); }

        static void Send(FileStream io, byte command, byte value)
        {
            var b = new byte[ReportLength]; b[1] = command; b[2] = Check; b[3] = value;
            io.Write(b, 0, b.Length); io.Flush();
        }

        // Replies carry no command echo, so each one is checked against the shape its command produces.
        static byte[] Query(FileStream io, byte command, Predicate<byte[]> valid)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                HidD_FlushQueue(io.SafeFileHandle);
                Send(io, command, 0);
                for (int n = 0; n < 3; n++)
                {
                    var raw = ReadReport(io, 300);
                    if (raw == null) break;
                    var d = new byte[ReportLength - 1]; Array.Copy(raw, 1, d, 0, d.Length);
                    if (valid(d)) return d;
                }
            }
            return null;
        }

        static byte[] ReadReport(FileStream io, int timeoutMs)
        {
            var b = new byte[ReportLength];
            var ar = io.BeginRead(b, 0, b.Length, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) CancelIoEx(io.SafeFileHandle, IntPtr.Zero);
            try { return io.EndRead(ar) == ReportLength ? b : null; }
            catch (IOException) { return null; }
            catch (OperationCanceledException) { return null; }
        }

        static FileStream Open()
        {
            string path = FindPath();
            if (path == null) return null;
            var h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (h.IsInvalid) { h.Dispose(); return null; }
            return new FileStream(h, FileAccess.ReadWrite, 1, true);
        }

        static string FindPath()
        {
            Guid g; HidD_GetHidGuid(out g);
            IntPtr set = SetupDiGetClassDevs(ref g, null, IntPtr.Zero, 0x12);
            if (set == new IntPtr(-1)) return null;
            try
            {
                var d = new InterfaceData(); d.Size = Marshal.SizeOf(typeof(InterfaceData));
                for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d); i++)
                {
                    int need;
                    SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out need, IntPtr.Zero);
                    if (need < 8) continue;
                    IntPtr buf = Marshal.AllocHGlobal(need);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref d, buf, need, out need, IntPtr.Zero)) continue;
                        string p = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                        if (p.IndexOf("vid_1038&pid_1290&mi_00", StringComparison.OrdinalIgnoreCase) >= 0) return p;
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return null;
        }

        [StructLayout(LayoutKind.Sequential)] struct InterfaceData { public int Size; public Guid Class; public int Flags; public IntPtr Reserved; }
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] static extern bool HidD_FlushQueue(SafeFileHandle h);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, string e, IntPtr w, int f);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref InterfaceData o);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref InterfaceData i, IntPtr d, int n, out int need, IntPtr x);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string n, uint a, int s, IntPtr p, int c, int f, IntPtr t);
        [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle h, IntPtr o);
    }
}
