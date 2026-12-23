using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace ArctisSlim
{
    /// <summary>Finds the headset's Windows sound devices.</summary>
    public static class SoundDevices
    {
        const string Root = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\";
        const string DeviceName = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";

        public static string GameOutput() { return Find("Render", "Arctis Pro Wireless Game", "{0.0.0.00000000}."); }
        public static string ChatOutput() { return Find("Render", "Arctis Pro Wireless Chat", "{0.0.0.00000000}."); }
        public static string Microphone() { return Find("Capture", "Arctis Pro Wireless Chat", "{0.0.1.00000000}."); }

        static string Find(string flow, string name, string prefix)
        {
            using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var root = hklm.OpenSubKey(Root + flow))
            {
                if (root == null) return null;
                foreach (string id in root.GetSubKeyNames())
                    using (var k = root.OpenSubKey(id))
                    using (var p = k.OpenSubKey("Properties"))
                        if (p != null && (k.GetValue("DeviceState") as int?) == 1 && (p.GetValue(DeviceName) as string) == name) return prefix + id;
            }
            return null;
        }
    }

    public sealed class DtsSetting : Adjustable
    {
        public readonly string Control, Switch;   // Switch: a separate on/off control that follows "level above 0"
        DtsSetting(string key, string control, string onOff, int min, int max) : base(key, min, max) { Control = control; Switch = onOff; }
        public override int Write(int value) { return Dts.Write(this, value); }

        public static readonly DtsSetting Power = new DtsSetting("dts", null, null, 0, 1);
        public static readonly DtsSetting Surround = new DtsSetting("surround", "SFX:Eagle-I3DA Room Index", null, 0, 2);        // studio, game, cinema
        public static readonly DtsSetting Stereo = new DtsSetting("stereo", "Eagle-Stereo Mode", null, 1, 3);                    // small room, large room, default
        public static readonly DtsSetting Bass = new DtsSetting("bass", "MFX:Eagle-TBHDX Bass Level", "MFX:Eagle-TBHDX Enable", 0, 80);
        public static readonly DtsSetting Dialogue = new DtsSetting("dialogue", "SFX:Eagle-DE Level", "SFX:Eagle-DE Enable", 0, 75);
        public static readonly DtsSetting[] All = { Power, Surround, Stereo, Bass, Dialogue };
    }

    /// <summary>
    /// DTS Headphone:X v2 on the Game output, through the control library DTS installs with its driver (dtscnt64.dll).
    /// The declarations below follow that library's own type library.
    /// </summary>
    public static class Dts
    {
        static readonly Guid SystemClass = new Guid("7766EC50-C2D3-466F-BC7A-9C339C5908A2");
        const string ModeOn = "APO4-Game1", ModeOff = "APO4-Off";
        static readonly object Gate = new object();
        static BlockingCollection<Action> work;

        /// <summary>
        /// Runs all calls on one single-threaded-apartment (STA) thread. Measured: a call takes about 25 ms there, but 750 ms of CPU
        /// on an ordinary thread. The thread ends after 30 idle seconds.
        /// </summary>
        static T OnWorker<T>(Func<T> call)
        {
            T result = default(T); Exception error = null;
            using (var done = new ManualResetEvent(false))
            {
                Action a = delegate { try { result = call(); } catch (Exception e) { error = e; } done.Set(); };
                lock (Gate)
                {
                    if (work == null)
                    {
                        var queue = work = new BlockingCollection<Action>();
                        var t = new Thread(delegate()
                        {
                            while (true)
                            {
                                Action next;
                                if (!queue.TryTake(out next, 30000)) lock (Gate) if (!queue.TryTake(out next)) { work = null; return; }
                                next();
                            }
                        }) { IsBackground = true };
                        t.SetApartmentState(ApartmentState.STA); t.Start();
                    }
                    work.Add(a);
                }
                done.WaitOne();
            }
            if (error != null) throw new InvalidOperationException(error.Message, error);
            return result;
        }

        /// <summary>Current values by setting, or null if the DTS driver or the Game output is missing.</summary>
        public static Dictionary<DtsSetting, int> Read()
        {
            string id = SoundDevices.GameOutput(); if (id == null || !Installed) return null;
            return OnWorker(delegate
            {
                var ep = Endpoint(id); var on = Mode(ep, ModeOn); var r = new Dictionary<DtsSetting, int>();
                foreach (var s in DtsSetting.All) r[s] = Value(ep, on, s);
                return r;
            });
        }

        public static int Write(DtsSetting s, int value)
        {
            if (!s.Accepts(value)) throw new ArgumentOutOfRangeException("value", s.Key + " does not accept " + value);
            string id = SoundDevices.GameOutput(); if (id == null || !Installed) return -1;
            return OnWorker(delegate
            {
                var ep = Endpoint(id); var on = Mode(ep, ModeOn);
                if (s == DtsSetting.Power) ep.set_OpMode(value == 1 ? on : Mode(ep, ModeOff));
                else
                {
                    Control(on, s.Control).set_Value(value);
                    if (s.Switch != null) Control(on, s.Switch).set_Value(value > 0 ? 1 : 0);
                }
                ep = Endpoint(id);   // a fresh look, so this reports what was stored
                return Value(ep, Mode(ep, ModeOn), s);
            });
        }

        static int Value(IDTSEndpointInfo ep, IDTSOperatingMode on, DtsSetting s)
        {
            if (s == DtsSetting.Power) return ((IDTSOperatingMode)ep.get_OpMode()).get_Name().Contains(ModeOn) ? 1 : 0;
            if (s.Switch != null && Control(on, s.Switch).get_Value() == 0) return 0;
            return Control(on, s.Control).get_Value();
        }

        static IDTSOperatingMode Mode(IDTSEndpointInfo ep, string name)
        {
            var m = Modes(ep).Find(delegate(IDTSOperatingMode x) { return x.get_Name().Contains(name); });
            if (m == null) throw new InvalidOperationException("The DTS driver has no " + name + " mode."); return m;
        }

        static string Folder
        {
            get { using (var k = Registry.ClassesRoot.OpenSubKey(@"CLSID\" + SystemClass.ToString("B") + @"\InProcServer32")) return System.IO.Path.GetDirectoryName(Environment.ExpandEnvironmentVariables((string)k.GetValue(null))); }
        }

        public static bool Installed
        {
            get { using (var k = Registry.ClassesRoot.OpenSubKey(@"CLSID\" + SystemClass.ToString("B") + @"\InProcServer32")) return k != null; }
        }

        static IDTSEndpointInfo Endpoint(string id)
        {
            var sys = (IDTSAPOSystem)Activator.CreateInstance(Type.GetTypeFromCLSID(SystemClass, true));
            sys.InitializeSystem(Folder);
            return (IDTSEndpointInfo)((IDTSEndpointEnumerator)sys.EnumerateDTSEndpoints()).GetEndpointFromDevice(id);
        }

        static List<IDTSOperatingMode> Modes(IDTSEndpointInfo ep)
        {
            var list = new List<IDTSOperatingMode>(); var e = (IDTSAPOOpModeEnumerator)ep.GetOpModeEnumerator();
            for (int i = 0; i < 16; i++)
            {
                object m; try { m = e.Next(); } catch (COMException) { break; }
                if (m == null) break;
                list.Add((IDTSOperatingMode)m);
            }
            return list;
        }

        static IDTSAPOControl2 Control(IDTSOperatingMode m, string name) { return (IDTSAPOControl2)((IDTSAPOControlEnumerator2)m.get_Controls(0)).GetControlFromName(name); }

        // Method order is the vtable order. Objects are typed as object and cast to the interface that is needed.
        const ComInterfaceType Unknown = ComInterfaceType.InterfaceIsIUnknown;
        [ComImport, Guid("7a00e0ca-5b10-4f6d-8c20-ed4a1a288f32"), InterfaceType(Unknown)] interface IDTSAPOSystem
        { [return: MarshalAs(UnmanagedType.IUnknown)] object EnumerateDTSEndpoints(); void InitializeSystem([MarshalAs(UnmanagedType.BStr)] string folder); }
        [ComImport, Guid("af721805-05a3-4d9c-9946-06999051168f"), InterfaceType(Unknown)] interface IDTSEndpointEnumerator
        { [return: MarshalAs(UnmanagedType.IUnknown)] object Next(); void Reset(); [return: MarshalAs(UnmanagedType.IUnknown)] object GetEndpointFromDevice([MarshalAs(UnmanagedType.BStr)] string id); }
        [ComImport, Guid("6f079aa4-8604-4260-9f29-525b3124350b"), InterfaceType(Unknown)] interface IDTSEndpointInfo
        {
            [return: MarshalAs(UnmanagedType.BStr)] string get_FriendlyName(); [return: MarshalAs(UnmanagedType.BStr)] string get_ConfigFile(); [return: MarshalAs(UnmanagedType.BStr)] string get_RegistryPath();
            [return: MarshalAs(UnmanagedType.IUnknown)] object GetOpModeEnumerator(); void SetDefault();
            void set_OpMode(IDTSOperatingMode mode); [return: MarshalAs(UnmanagedType.IUnknown)] object get_OpMode();
        }
        [ComImport, Guid("37ec876d-b530-496e-8940-44053ea7d3ef"), InterfaceType(Unknown)] interface IDTSAPOOpModeEnumerator { [return: MarshalAs(UnmanagedType.IUnknown)] object Next(); }
        [ComImport, Guid("93d5ced3-db72-475e-9ea7-aeaed0bc2aa2"), InterfaceType(Unknown)] interface IDTSOperatingMode
        {
            [return: MarshalAs(UnmanagedType.IUnknown)] object get_Controls(int type); [return: MarshalAs(UnmanagedType.BStr)] string get_Name(); void RestoreDefaults();
            int get_APOEnable(); void set_APOEnable(int v); int get_AutoContentModeEnable();
        }
        [ComImport, Guid("92d2ef95-d0f3-4823-8aa3-ca62d2df4267"), InterfaceType(Unknown)] interface IDTSAPOControlEnumerator2
        { [return: MarshalAs(UnmanagedType.IUnknown)] object Next(); [return: MarshalAs(UnmanagedType.IUnknown)] object GetControlFromName([MarshalAs(UnmanagedType.BStr)] string name); }
        [ComImport, Guid("b3c9af9e-aff5-470f-a953-c1c8eda5e70d"), InterfaceType(Unknown)] interface IDTSAPOControl2
        { [return: MarshalAs(UnmanagedType.BStr)] string get_DisplayValue(); int get_Scale(); int get_MinValue(); int get_MaxValue(); int get_Value(); void set_Value(int v); [return: MarshalAs(UnmanagedType.BStr)] string get_StrValue(); void set_StrValue([MarshalAs(UnmanagedType.BStr)] string v); }
    }
}