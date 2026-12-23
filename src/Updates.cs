using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ArctisSlim
{
    /// <summary>A GG release. Headset firmware is only shipped inside these packages.</summary>
    public sealed class Release { public string Version, Url, Md5; }

    public sealed class DriverInfo { public string Provider, Version, Date; }

    public static class Updates
    {
        const string Feed = "https://steelseries.com/api/v2/releases/gg/check-version?platform=windows&platform_version=Windows+10&architecture=x64&current_version=";
        const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\SteelSeries GG";

        // ---- firmware ----------------------------------------------------------------------------------

        public static string InstalledGG()
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (var k = hklm.OpenSubKey(UninstallKey))
                    if (k != null && k.GetValue("DisplayVersion") != null) return k.GetValue("DisplayVersion").ToString();
            return null;
        }

        public static string GGFolder
        {
            get { return Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"SteelSeries\GG"); }
        }

        /// <summary>Firmware versions in the installed GG package: station, then headset. Null if GG is absent.</summary>
        public static string[] BundledFirmware()
        {
            string station = ManifestVersion("272110224"), headset = ManifestVersion("272110226");   // 0x10381290, 0x10381292
            return station == null || headset == null ? null : new[] { station, headset };
        }

        static string ManifestVersion(string id)
        {
            string f = Path.Combine(GGFolder, @"apps\engine\firmware\" + id + @"\version.json");
            return File.Exists(f) ? ParseManifest(File.ReadAllText(f)) : null;
        }

        /// <summary>"1.10.0.0/1.12.0.0" becomes "1.10 / 1.12", the form the headset reports.</summary>
        public static string ParseManifest(string json)
        {
            string v = Field(json, "firmware_version");
            if (v == null) return null;
            var parts = v.Split('/');
            for (int i = 0; i < parts.Length; i++) parts[i] = Regex.Replace(parts[i].Trim(), @"^(\d+\.\d+)\.0\.0$", "$1");
            return string.Join(" / ", parts);
        }

        /// <summary>The release to offer, or null. Without GG on the PC, a release whose firmware was installed before is not offered again.</summary>
        public static Release NewRelease(string installed)
        {
            var r = CheckRelease(installed); Version now, seen;
            return r != null && installed == null && Version.TryParse(Options.FirmwareFrom, out seen) && Version.TryParse(r.Version, out now) && now <= seen ? null : r;
        }

        /// <summary>Asks for a release newer than <paramref name="installed"/>. Null means there is none.</summary>
        public static Release CheckRelease(string installed)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var rq = (HttpWebRequest)WebRequest.Create(Feed + Uri.EscapeDataString(installed ?? "100.0.0"));   // 100.0.0 yields the full installer
            rq.UserAgent = "Mozilla/5.0"; rq.Timeout = 20000;
            using (var rs = (HttpWebResponse)rq.GetResponse())
            {
                if (rs.StatusCode == HttpStatusCode.NoContent) return null;
                using (var sr = new StreamReader(rs.GetResponseStream())) return ParseRelease(sr.ReadToEnd());
            }
        }

        public static Release ParseRelease(string json)
        {
            var r = new Release { Version = Field(json, "version"), Url = Field(json, "installer_url"), Md5 = Field(json, "checksum") };
            if (r.Version == null || r.Url == null || r.Md5 == null) throw new InvalidDataException("The release feed sent an unexpected reply.");
            if (!IsOfficialUrl(r.Url)) throw new InvalidDataException("The release feed points to an unexpected address.");
            return r;
        }

        public static bool IsOfficialUrl(string url)
        {
            Uri u;
            return Uri.TryCreate(url, UriKind.Absolute, out u) && u.Scheme == "https" && u.IsDefaultPort && u.UserInfo == ""
                && (u.Host == "steelseries.com" || u.Host.EndsWith(".steelseries.com") || u.Host.EndsWith(".steelseriescdn.com"));
        }

        static string Field(string json, string name)
        {
            var m = Regex.Match(json, "\"" + name + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value.Replace("\\/", "/") : null;
        }

        /// <summary>Downloads a release and returns the file once checksum and publisher signature are both right.</summary>
        public static string Download(Release r, Action<int> progress)
        {
            string dir = GgPackage.DownloadFolder;
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "SteelSeriesGG-" + Regex.Replace(r.Version, @"[^\d.]", "") + ".exe");
            if (File.Exists(file) && Verify(file, r.Md5) == null) return file;   // already here from an earlier check
            // A copy the user downloaded is as good, if it is the same file. It is copied, because ours is deleted after use.
            string own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "SteelSeriesGG" + Regex.Replace(r.Version, @"[^\d.]", "") + "Setup.exe");
            if (File.Exists(own) && Verify(own, r.Md5) == null) { File.Copy(own, file, true); return file; }
            var rq = (HttpWebRequest)WebRequest.Create(r.Url);
            rq.UserAgent = "Mozilla/5.0"; rq.Timeout = 20000; rq.ReadWriteTimeout = 30000;
            using (var rs = rq.GetResponse())
            {
                if (!IsOfficialUrl(rs.ResponseUri.AbsoluteUri)) throw new InvalidDataException("The download was redirected to an unexpected address.");
                try { Receive(rs, file, progress); } catch { File.Delete(file); throw; }   // no half files
            }
            Accept(file, r.Md5);
            return file;
        }

        public static void Receive(WebResponse rs, string file, Action<int> progress)
        {
            using (var from = rs.GetResponseStream())
            using (var to = File.Create(file))
            {
                var buf = new byte[1 << 17]; long done = 0; int n, last = -1;
                while ((n = from.Read(buf, 0, buf.Length)) > 0)
                {
                    to.Write(buf, 0, n); done += n;
                    int pct = rs.ContentLength > 0 ? (int)(done * 100 / rs.ContentLength) : 0;
                    if (pct != last) { last = pct; progress(pct); }
                }
            }
        }

        /// <summary>Deletes the file and throws unless it is the genuine installer.</summary>
        public static void Accept(string file, string md5)
        {
            string problem = Verify(file, md5);
            if (problem != null) { File.Delete(file); throw new InvalidDataException(problem); }
        }
        /// <summary>Null if the file is the genuine installer, otherwise the reason it is not.</summary>
        public static string Verify(string file, string md5)
        {
            using (var h = MD5.Create()) using (var fs = File.OpenRead(file))
                if (!BitConverter.ToString(h.ComputeHash(fs)).Replace("-", "").Equals(md5, StringComparison.OrdinalIgnoreCase))
                    return "The checksum does not match.";
            return VerifySigner(file);
        }

        /// <summary>Null if SteelSeries signed the file, otherwise the reason it does not count.</summary>
        public static string VerifySigner(string file)
        {
            if (!File.Exists(file)) return "The file is missing.";
            if (!SignatureValid(file)) return "The digital signature is not valid.";
            string subject = X509Certificate.CreateFromSignedFile(file).Subject;
            // GG 126 is signed by GN Hearing A/S, part of the GN group that owns SteelSeries.
            if (!Regex.IsMatch(subject, @"(^|, )O=""?(SteelSeries ApS|GN Hearing A/S)""?(,|$)")) return "The file is signed by someone else.";
            return null;
        }

        internal static bool SignatureValid(string file)
        {
            var fi = new FileInfoW { Size = Marshal.SizeOf(typeof(FileInfoW)), Path = file };
            IntPtr p = Marshal.AllocHGlobal(fi.Size);
            Marshal.StructureToPtr(fi, p, false);
            try
            {
                var d = new TrustData { Size = Marshal.SizeOf(typeof(TrustData)), Ui = 2, Revocation = 0, Choice = 1, File = p, State = 1 };
                var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
                int result = WinVerifyTrust(new IntPtr(-1), ref action, ref d);
                d.State = 2; WinVerifyTrust(new IntPtr(-1), ref action, ref d);
                return result == 0;
            }
            finally { Marshal.DestroyStructure(p, typeof(FileInfoW)); Marshal.FreeHGlobal(p); }
        }

        // ---- drivers -----------------------------------------------------------------------------------

        /// <summary>The driver Windows uses for the headset's sound device (USB 1038:1294).</summary>
        public static DriverInfo AudioDriver()
        {
            using (var dev = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB\VID_1038&PID_1294&MI_00"))
            {
                if (dev == null) return null;
                DriverInfo best = null; DateTime bestDate = DateTime.MinValue;
                foreach (string inst in dev.GetSubKeyNames())
                    using (var k = dev.OpenSubKey(inst))
                    {
                        string cls = k == null ? null : k.GetValue("Driver") as string;
                        if (cls == null) continue;
                        using (var d = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + cls))
                        {
                            if (d == null) continue;
                            DateTime when; string date = d.GetValue("DriverDate") as string ?? "";
                            DateTime.TryParse(date, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out when);
                            if (best != null && when <= bestDate) continue;
                            bestDate = when;
                            best = new DriverInfo { Provider = d.GetValue("ProviderName") as string, Version = d.GetValue("DriverVersion") as string, Date = when.ToString("yyyy-MM-dd") };
                        }
                    }
                return best;
            }
        }

        /// <summary>Titles of headset drivers Windows Update has ready. Only searches; installs nothing.</summary>
        public static List<string> PendingDrivers()
        {
            var found = new List<string>();
            dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session", true));
            dynamic result = session.CreateUpdateSearcher().Search("IsInstalled=0 and Type='Driver'");
            foreach (dynamic u in result.Updates)
                if (IsHeadsetDriver((string)u.DriverHardwareID)) found.Add((string)u.Title);
            return found;
        }

        public static bool IsHeadsetDriver(string hardwareId)
        {
            return hardwareId != null && Regex.IsMatch(hardwareId, @"vid_1038&pid_129[0-7]", RegexOptions.IgnoreCase);
        }

        [StructLayout(LayoutKind.Sequential)] struct FileInfoW { public int Size; [MarshalAs(UnmanagedType.LPWStr)] public string Path; public IntPtr Handle, Subject; }
        [StructLayout(LayoutKind.Sequential)] struct TrustData { public int Size; public IntPtr Policy, Sip; public int Ui, Revocation, Choice; public IntPtr File; public int State; public IntPtr StateData, Url; public int Flags, Context; public IntPtr Settings; }
        [DllImport("wintrust.dll")] static extern int WinVerifyTrust(IntPtr w, ref Guid a, ref TrustData d);
    }
}
