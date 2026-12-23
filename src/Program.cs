using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ArctisSlim
{
    static class Program
    {
        const string Name = "ArctisSlim.Window";
        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

        [STAThread]
        static int Main(string[] args)
        {
            bool updated = Array.IndexOf(args, "--updated") >= 0;       // started by the previous version, which is about to exit
            bool hidden = Array.IndexOf(args, "--background") >= 0;     // started with Windows
            if (args.Length == 1 && args[0] == "--uninstall") return Uninstall();
            if (args.Length > 0 && !updated && !hidden) { AttachConsole(-1); return CommandLine(args); }
            if (hidden && !Options.Background) return 0;
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Show"))
            using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Quit"))
            using (var one = new Mutex(false, Name))
            {
                try { if (!one.WaitOne(updated ? 10000 : 0)) { if (!hidden) { AllowSetForegroundWindow(-1); show.Set(); } return 0; } } catch (AbandonedMutexException) { }
                AppUpdate.CleanUp(AppUpdate.ExePath);
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                quit.Reset(); Application.Run(new Shell(hidden, updated, show, quit));
            }
            return 0;
        }

        // Started by "Installed apps" in the Windows settings.
        static int Uninstall()
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = g.DpiX / 96f; Theme.Use(Options.ColorTheme);
            string exe = AppUpdate.ExePath; if (!AppUpdate.Installed) { MessageBox.Show("This copy of Arctis Slim is not installed.", "Arctis Slim"); return 1; }
            string text = "This removes the app, its shortcuts and its settings, including your profiles. The headset keeps its current settings, and an installed DTS driver stays."
                + (GgPackage.Ours ? "\n\nThe app added SteelSeries GG for a firmware update. It stays installed. To remove it as well, cancel and use the Updates card first." : "");
            if (!Ask.Confirm(null, "Uninstall Arctis Slim", text, "Uninstall")) return 1;
            using (var one = new Mutex(false, Name))
            {
                try
                {
                    if (!one.WaitOne(0))
                    {
                        EventWaitHandle quit; if (EventWaitHandle.TryOpenExisting(Name + ".Quit", out quit)) using (quit) quit.Set();
                        if (!one.WaitOne(10000)) { MessageBox.Show("Arctis Slim is still running. Close it, then uninstall it again.", "Arctis Slim"); return 1; }
                    }
                }
                catch (AbandonedMutexException) { }
                Setup.Clear(exe, Environment.GetFolderPath(Environment.SpecialFolder.Programs), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                Setup.DeleteSelf(exe); one.ReleaseMutex();
            }
            return 0;
        }

        // ArctisSlim.exe --status   |   ArctisSlim.exe sidetone=5 brightness=8   |   ArctisSlim.exe --profile "Night"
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
                foreach (var x in VolumeSetting.All) Console.WriteLine(x.Key + "=" + x.Read());
                return s.Settings == null ? 1 : 0;
            }
            if (args[0] == "--profiles") { string on = Profiles.Active; foreach (string n in Profiles.Names()) Console.WriteLine((n == on ? "* " : "  ") + n); return 0; }
            if (args[0] == "--profile" && args.Length == 2) { string problem = Profiles.Apply(args[1]); Console.WriteLine(problem ?? "Profile \"" + args[1] + "\" is active."); return problem == null ? 0 : 1; }
            // Check every argument before sending anything.
            var known = new System.Collections.Generic.List<Adjustable>(Setting.All); known.AddRange(DtsSetting.All); known.AddRange(VolumeSetting.All);
            var set = new Adjustable[args.Length]; var val = new int[args.Length];
            for (int i = 0; i < args.Length; i++)
            {
                var p = args[i].Split('=');
                set[i] = p.Length == 2 ? known.Find(delegate(Adjustable x) { return x.Key == p[0]; }) : null;
                if (set[i] == null || !int.TryParse(p[1], out val[i]) || !set[i].Accepts(val[i])) { Console.WriteLine("Not a valid setting: " + args[i]); return 2; }
            }
            int bad = 0; bool station = false;
            for (int i = 0; i < args.Length; i++) { int now = set[i].Write(val[i]); station |= set[i] is Setting; Profiles.Keep(set[i], val[i]); Console.WriteLine(set[i].Key + "=" + now); if (now != val[i]) bad = 1; }
            return !station || Headset.Save() ? bad : 1;
        }
    }
}
