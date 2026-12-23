using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Threading;

namespace ArctisSlim
{
    /// <summary>
    /// Gets and installs DTS Headphone:X without SteelSeries GG. GG does not contain the driver either: it downloads a small package from
    /// SteelSeries and runs the setup program in it. This class does the same with the same package, and keeps it for the next time.
    /// </summary>
    public static class DtsDriver
    {
        // What GG 126 names for the Arctis Pro Wireless (sshz_dtshpx_v2_uwp). The checksum is that of this very version.
        const string Version = "2.4.0.0", Url = "https://steelseries.com/sshz-dtshpx/installer/" + Version, Sha256 = "00A56BA84E792FC826F0C55259938EE88F5822EF83DB24675472642592417554";
        /// <summary>
        /// The setup program as GG starts it, and then a restart of the Windows sound service. Without that, the running sound process never loads
        /// DTS: the settings answer, but nothing changes in the sound. In one command, so that Windows only asks once.
        /// </summary>
        internal static string Arguments { get { return "/d /c \"\"" + SetupFile + "\" -p & net stop audiosrv /y & net start audiosrv\""; } }

        /// <summary>True if the sound process of Windows is older than the driver, so it cannot have loaded it.</summary>
        internal static bool Unloaded(string driver)
        {
            if (!File.Exists(driver)) return false;
            foreach (var p in Process.GetProcessesByName("audiodg")) using (p) try { if (p.StartTime < File.GetCreationTime(driver)) return true; } catch (Win32Exception) { } catch (InvalidOperationException) { }
            return false;
        }
        internal static string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"ArctisSlim\DTS");   // the tests use another place
        static readonly object Gate = new object(); static bool looked;

        static string Note { get { return Path.Combine(Folder, "version.txt"); } }
        static string SetupFile { get { return Path.Combine(Folder, @"amd64\ssdtshpx_setup.exe"); } }

        /// <summary>Where GG has put its copy of the package.</summary>
        static string GgCopy { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"SteelSeries\GG\apps\engine\thirdParty\sshz_dtshpx.zip"); } }
        /// <summary>What GG's uninstaller starts to remove DTS.</summary>
        internal static string GgSetup { get { return Path.Combine(Path.GetDirectoryName(GgCopy), @"sshz_dtshpx\amd64\ssdtshpx_setup.exe"); } }

        /// <summary>True if the package is on this PC, ready to be installed.</summary>
        public static bool Kept { get { return File.Exists(SetupFile) && File.Exists(Note) && File.ReadAllText(Note) == Version; } }

        /// <summary>True if DTS answers. Without the headset's Game output, the installed driver has to do.</summary>
        public static bool Works { get { if (!Dts.Installed) return false; if (SoundDevices.GameOutput() == null) return true; try { return Dts.Read() != null; } catch (InvalidOperationException) { return false; } } }

        /// <summary>Makes sure the package is on this PC. Takes the copy of GG if there is one, otherwise downloads 26 MB from SteelSeries.</summary>
        public static void Fetch(Action<int> progress)
        {
            lock (Gate)
            {
                if (Kept) return;
                if (File.Exists(GgCopy) && Genuine(GgCopy)) { Keep(GgCopy); return; }
                Directory.CreateDirectory(GgPackage.DownloadFolder); string zip = Path.Combine(GgPackage.DownloadFolder, "dts.zip");
                try
                {
                    var rq = (HttpWebRequest)WebRequest.Create(Url); rq.UserAgent = "Mozilla/5.0"; rq.Timeout = 20000; rq.ReadWriteTimeout = 30000;
                    using (var rs = rq.GetResponse())
                    {
                        if (!Updates.IsOfficialUrl(rs.ResponseUri.AbsoluteUri)) throw new InvalidDataException("The download was redirected to an unexpected address.");
                        Updates.Receive(rs, zip, progress);
                    }
                    if (!Genuine(zip)) throw new InvalidDataException("The checksum of the DTS package does not match.");
                    Keep(zip);
                }
                finally { File.Delete(zip); if (Directory.Exists(GgPackage.DownloadFolder) && Directory.GetFileSystemEntries(GgPackage.DownloadFolder).Length == 0) Directory.Delete(GgPackage.DownloadFolder); }
            }
        }

        /// <summary>Takes the package from an installed GG, in case that is uninstalled without this app. Looks only once per start.</summary>
        public static void KeepFromGG()
        {
            lock (Gate) { if (looked) return; looked = true; if (!Kept && File.Exists(GgCopy) && Genuine(GgCopy)) Keep(GgCopy); }
        }

        internal static bool Genuine(string file)
        {
            using (var h = SHA256.Create()) using (var fs = File.OpenRead(file)) return BitConverter.ToString(h.ComputeHash(fs)).Replace("-", "") == Sha256;
        }

        static void Keep(string zip)
        {
            string fresh = Folder + ".new"; if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
            try
            {
                Unpack(zip, fresh);
                string problem = Updates.VerifySigner(Path.Combine(fresh, @"amd64\ssdtshpx_setup.exe")); if (problem != null) throw new InvalidDataException("DTS setup: " + problem);
                File.WriteAllText(Path.Combine(fresh, "version.txt"), Version);
                if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
                Directory.Move(fresh, Folder);
            }
            finally { if (Directory.Exists(fresh)) Directory.Delete(fresh, true); }
        }

        /// <summary>Unpacks the part for 64-bit Windows, the only one this app needs.</summary>
        internal static void Unpack(string zip, string folder)
        {
            string root = Path.GetFullPath(folder) + "\\";
            using (var z = ZipFile.OpenRead(zip))
                foreach (var e in z.Entries)
                {
                    string name = e.FullName.Replace('/', '\\'); if (!name.StartsWith(@"amd64\", StringComparison.OrdinalIgnoreCase) || name.EndsWith("\\")) continue;
                    string to = Path.GetFullPath(root + name); if (!to.StartsWith(root + @"amd64\", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The package contains an unexpected path.");
                    Directory.CreateDirectory(Path.GetDirectoryName(to)); e.ExtractToFile(to, true);
                }
        }

        /// <summary>Runs the setup program without a window and restarts the sound service. Windows asks for admin rights. Returns false if that was declined.</summary>
        public static bool Install()
        {
            if (!Kept) throw new FileNotFoundException("The DTS package is missing.");
            string problem = Updates.VerifySigner(SetupFile); if (problem != null) throw new InvalidDataException("DTS setup: " + problem);
            try { using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), Arguments) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })) p.WaitForExit(); }
            catch (Win32Exception e) { if (e.NativeErrorCode == 1223) return false; throw; }
            for (int i = 0; i < 40 && !Works; i++) Thread.Sleep(500);   // Windows sets the sound device up again
            if (!Works) throw new InvalidOperationException("the driver does not answer. A restart of Windows may help.");
            if (Unloaded(Path.Combine(Environment.SystemDirectory, @"DTS\HP\APO4x\SteelSeries\dtsapo64.dll"))) throw new InvalidOperationException("the driver is there, but Windows has not loaded it. Please restart Windows.");
            return true;
        }
    }
}
