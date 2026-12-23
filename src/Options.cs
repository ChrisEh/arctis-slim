using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ArctisSlim
{
    /// <summary>What this app remembers for the current user. All switches are off until someone turns them on.</summary>
    public static class Options
    {
        internal static string Root = @"Software\ArctisSlim";   // the tests use another place
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "Arctis Slim";

        /// <summary>Install new versions of this app without asking.</summary>
        public static bool AutoApp { get { return Get("AutoUpdate"); } set { Set("AutoUpdate", value); } }
        /// <summary>Look for a newer firmware package and download it. Installing it always takes a click.</summary>
        public static bool AutoFirmware { get { return Get("AutoFirmware"); } set { Set("AutoFirmware", value); } }
        /// <summary>Look for headset drivers on Windows Update.</summary>
        public static bool AutoDriver { get { return Get("AutoDriver"); } set { Set("AutoDriver", value); } }

        /// <summary>Up to 1.2 one switch covered everything. Runs once and keeps what the user had.</summary>
        public static void Migrate()
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Root)) if (k.GetValue("AutoFirmware") != null) return;
            AutoFirmware = AutoApp; AutoDriver = Background;
        }

        /// <summary>Stay in the notification area after the window closes, and start there with Windows.</summary>
        public static bool Background
        {
            get { return Get("Background"); }
            set
            {
                Set("Background", value);
                using (var k = Registry.CurrentUser.CreateSubKey(Run))
                    if (value) k.SetValue(RunName, "\"" + AppUpdate.ExePath + "\" --background"); else k.DeleteValue(RunName, false);
            }
        }

        /// <summary>Lifts a block set in the Task Manager, for someone who switches the background mode on again.</summary>
        public static void AllowStart() { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true)) if (k != null) k.DeleteValue(RunName, false); }

        /// <summary>While a game has switched the profile: the one to return to and the one of the game. Otherwise null.</summary>
        public static string[] GameReturn
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(Root)) { var v = k == null ? null : k.GetValue("GameReturn") as string[]; return v != null && v.Length == 2 ? v : null; } }
            set { using (var k = Registry.CurrentUser.CreateSubKey(Root)) if (value == null) k.DeleteValue("GameReturn", false); else k.SetValue("GameReturn", value); }
        }

        /// <summary>Warn about a low headset battery. Off at first. The warning is part of the background mode.</summary>
        public static bool BatteryWarning { get { return Get("BatteryWarning"); } set { Set("BatteryWarning", value); } }

        /// <summary>Points the Windows start entry to this file if the app was installed or moved.</summary>
        public static void RefreshStart()
        {
            if (!Background) return;
            using (var k = Registry.CurrentUser.OpenSubKey(Run))
            {
                string now = k == null ? null : k.GetValue(RunName) as string;
                if (now == null) return;   // removed by the user or a cleanup tool: leave it
                if (AppUpdate.Installed || !File.Exists(now.Split('"').Length > 1 ? now.Split('"')[1] : now)) Background = true;
            }
        }

        /// <summary>The color theme, an index into Theme.Names.</summary>
        public static int ColorTheme
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(Root)) return k == null ? 0 : (k.GetValue("ColorTheme") as int?) ?? 0; }
            set { using (var k = Registry.CurrentUser.CreateSubKey(Root)) k.SetValue("ColorTheme", value); }
        }

        /// <summary>Identifies the GG installation this app added, 0 if it added none. See GgPackage.</summary>
        public static long AddedGG
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(Root)) return k == null ? 0 : (k.GetValue("AddedGG") as long?) ?? 0; }
            set { using (var k = Registry.CurrentUser.CreateSubKey(Root)) if (value == 0) k.DeleteValue("AddedGG", false); else k.SetValue("AddedGG", value, RegistryValueKind.QWord); }
        }

        /// <summary>The newest GG version whose firmware is known to be on the headset. Lets the app stay quiet after GG is gone.</summary>
        public static string FirmwareFrom
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(Root)) return k == null ? null : k.GetValue("FirmwareFrom") as string; }
            set { using (var k = Registry.CurrentUser.CreateSubKey(Root)) k.SetValue("FirmwareFrom", value); }
        }

        static bool Get(string name) { using (var k = Registry.CurrentUser.OpenSubKey(Root)) return k != null && (k.GetValue(name) as int?) == 1; }
        static void Set(string name, bool on) { using (var k = Registry.CurrentUser.CreateSubKey(Root)) k.SetValue(name, on ? 1 : 0); }
    }

    /// <summary>Tells whether this is a good moment for background work.</summary>
    public static class Moment
    {
        /// <summary>True while a full-screen game, video or presentation is in front, or the PC is locked.</summary>
        public static bool Busy { get { int s; return SHQueryUserNotificationState(out s) == 0 && s < 5; } }

        /// <summary>True on a connection Windows treats as metered, such as a phone hotspot.</summary>
        public static bool Metered
        {
            get
            {
                try { uint cost; ((INetworkCostManager)new NetworkListManager()).GetCost(out cost, IntPtr.Zero); return cost != 0 && (cost & 1) == 0; }
                catch (COMException) { return false; }
            }
        }

        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [ComImport, Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")] class NetworkListManager { }
        [ComImport, Guid("DCB00008-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface INetworkCostManager { void GetCost(out uint cost, IntPtr address); }
    }
}
