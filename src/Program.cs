using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ArctisSlim
{
    static class Program
    {
        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

        [STAThread]
        static int Main(string[] args)
        {
            bool updated = args.Length == 1 && args[0] == "--updated";   // started by the previous version, which is about to exit
            if (args.Length > 0 && !updated) { AttachConsole(-1); return CommandLine(args); }
            using (var one = new Mutex(false, "ArctisSlim.Window"))
            {
                try { if (!one.WaitOne(updated ? 10000 : 0)) return 0; } catch (AbandonedMutexException) { }
                AppUpdate.CleanUp(AppUpdate.ExePath);
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
            return 0;
        }

        // ArctisSlim.exe --status   |   ArctisSlim.exe sidetone=5 brightness=8
        static int CommandLine(string[] args)
        {
            if (args[0] == "--status")
            {
                var s = Headset.ReadStatus(true);
                if (!s.StationFound) { Console.WriteLine("Base station not found."); return 1; }
                Console.WriteLine("headset={0}\nbattery={1}/4\nspare={2}\nfirmware.station={3}\nfirmware.radio={4}\nfirmware.headset={5}",
                    s.HeadsetOn ? "on" : "off", s.Battery, s.SpareInCharger ? "in charger" : "none", s.StationFirmware, s.RadioFirmware, s.HeadsetFirmware);
                foreach (var x in Setting.All) Console.WriteLine(x.Key + "=" + s.Get(x));
                var d = Dts.Read(); if (d != null) foreach (var x in DtsSetting.All) Console.WriteLine(x.Key + "=" + d[x]);
                return s.Settings == null ? 1 : 0;
            }
            // Check every argument before sending anything.
            var known = new System.Collections.Generic.List<Adjustable>(Setting.All); known.AddRange(DtsSetting.All);
            var set = new Adjustable[args.Length]; var val = new int[args.Length];
            for (int i = 0; i < args.Length; i++)
            {
                var p = args[i].Split('=');
                set[i] = p.Length == 2 ? known.Find(delegate(Adjustable x) { return x.Key == p[0]; }) : null;
                if (set[i] == null || !int.TryParse(p[1], out val[i]) || !set[i].Accepts(val[i])) { Console.WriteLine("Not a valid setting: " + args[i]); return 2; }
            }
            int bad = 0; bool station = false;
            for (int i = 0; i < args.Length; i++) { int now = set[i].Write(val[i]); station |= set[i] is Setting; Console.WriteLine(set[i].Key + "=" + now); if (now != val[i]) bad = 1; }
            return !station || Headset.Save() ? bad : 1;
        }
    }
}
