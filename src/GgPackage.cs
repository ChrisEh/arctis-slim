using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace ArctisSlim
{
    /// <summary>
    /// Runs a downloaded GG package and cleans up after it. GG itself is only removed if this app added it to a PC that had none.
    /// </summary>
    public static class GgPackage
    {
        /// <summary>Where <see cref="Updates.Download"/> puts packages. Nothing else is stored there.</summary>
        public static string DownloadFolder { get { return Path.Combine(Path.GetTempPath(), "ArctisSlim"); } }

        /// <summary>Deletes downloaded packages. With <paramref name="newerThan"/>, those above that version stay for a later installation.</summary>
        public static void DeleteDownloads(string folder, Version newerThan)
        {
            if (!Directory.Exists(folder)) return;
            foreach (string f in Directory.GetFiles(folder, "SteelSeriesGG-*.exe"))
            {
                var m = Regex.Match(Path.GetFileName(f), @"^SteelSeriesGG-(\d+(\.\d+){1,3})\.exe$"); Version v;
                if (newerThan != null && m.Success && Version.TryParse(m.Groups[1].Value, out v) && v > newerThan) continue;
                try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }   // still running: the next start gets it
            }
            if (Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
        }

        /// <summary>For the start and end of the app. A package that waits for its installation is kept if one would be downloaded again.</summary>
        public static void Tidy()
        {
            Version have; string gg = Updates.InstalledGG();
            try { DeleteDownloads(DownloadFolder, !Options.Background && !Options.AutoFirmware ? null : gg != null && Version.TryParse(gg, out have) ? have : new Version(0, 0)); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        /// <summary>
        /// Installs a package without a window and deletes its file. Windows asks for admin rights. GG's installer reports nothing while it is
        /// silent, so the progress is the size of the folder compared with what GG 126 takes per byte of its package.
        /// </summary>
        public static void Install(string file, Action<int> progress)
        {
            bool update = Updates.InstalledGG() != null || File.Exists(Path.Combine(Updates.GGFolder, "uninst.exe")), had = update && !Ours;
            double all = new FileInfo(file).Length * 2.99;
            using (var p = Start(file)) while (!p.WaitForExit(700)) progress(update ? -1 : (int)Math.Min(99, Size(Updates.GGFolder) * 100 / all));   // the old files would count as progress
            for (int i = 0; i < 20 && File.Exists(file); i++) try { File.Delete(file); } catch (IOException) { Thread.Sleep(250); } catch (UnauthorizedAccessException) { Thread.Sleep(250); }
            Tidy();
            if (Updates.InstalledGG() == null) throw new InvalidOperationException("GG's installer ended without installing it.");
            if (!had) Options.AddedGG = Stamp(Updates.GGFolder);
        }

        static Process Start(string exe)
        {
            string problem = Updates.VerifySigner(exe); if (problem != null) throw new InvalidDataException(problem);
            try { return Process.Start(new ProcessStartInfo(exe, "/S") { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden }); }
            catch (System.ComponentModel.Win32Exception e) { if (e.NativeErrorCode == 1223) throw new OperationCanceledException("Windows was not allowed to do it."); throw; }
        }

        static long Size(string folder)
        {
            long n = 0;
            try { foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories)) n += f.Length; } catch (IOException) { } catch (UnauthorizedAccessException) { }   // it changes while it is counted
            return n;
        }

        /// <summary>When the installation was made. A later one by someone else has a different value, even in the same folder.</summary>
        static long Stamp(string folder)
        {
            string f = Path.Combine(folder, "uninst.exe");
            return File.Exists(f) ? File.GetCreationTimeUtc(f).Ticks : Directory.Exists(folder) ? Directory.GetCreationTimeUtc(folder).Ticks : 0;
        }

        /// <summary>True only for the very installation this app added.</summary>
        public static bool IsOurs(long added, bool installed, string folder) { return added != 0 && installed && Stamp(folder) == added; }

        public static bool Ours
        {
            get
            {
                bool installed = Updates.InstalledGG() != null;
                if (IsOurs(Options.AddedGG, installed, Updates.GGFolder)) return true;
                if (Options.AddedGG != 0) Options.AddedGG = 0;   // gone or replaced: forget it, so a later GG is never touched
                return false;
            }
        }

        /// <summary>Removes the GG this app added, and never another one. Returns false if GG is still there afterwards.</summary>
        public static bool Remove(Action<int> progress) { return Ours && Uninstall(progress); }

        /// <summary>
        /// Removes any GG, for someone who asked for exactly that. No window opens; Windows asks for admin rights. DTS stays installed.
        /// </summary>
        public static bool Uninstall(Action<int> progress)
        {
            bool dts = Dts.Installed; string setup = DtsDriver.GgSetup, aside = setup + ".kept"; bool moved = false;
            if (dts)
            {
                try { DtsDriver.Fetch(delegate { }); } catch (Exception) { }   // only needed if the next step does not work
                // GG's uninstaller starts this program to remove DTS. It skips what it does not find.
                try { if (File.Exists(setup)) { File.Delete(aside); File.Move(setup, aside); } moved = File.Exists(aside); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            bool gone = false;
            try
            {
                double all = Math.Max(1, Size(Updates.GGFolder));
                using (var p = Start(Path.Combine(Updates.GGFolder, "uninst.exe"))) if (p != null) p.WaitForExit();
                // It continues in a temporary copy of itself, called Au_.exe or Un_A.exe, so the result counts and not its exit.
                for (int i = 0, quiet = 0; i < 600 && quiet < 4; i++)
                {
                    Thread.Sleep(500); progress((int)Math.Max(0, Math.Min(99, 100 - Size(Updates.GGFolder) * 100 / all))); quiet++;
                    foreach (var p in Process.GetProcesses()) using (p) if (Regex.IsMatch(p.ProcessName, "^([A-Z]u_|Un_[A-Z])$")) quiet = 0;
                }
                gone = Updates.InstalledGG() == null;
            }
            finally { if (moved) Back(setup, aside, gone); }
            if (!gone) return false;
            Options.AddedGG = 0;
            if (dts && !DtsDriver.Works && DtsDriver.Kept) try { DtsDriver.Install(); } catch (Exception) { }   // the DTS card offers to try again
            return true;
        }

        // GG still there: give it its program back. GG gone: remove the rest it could not delete.
        static void Back(string setup, string aside, bool gone)
        {
            try
            {
                if (!gone) { if (File.Exists(aside) && !File.Exists(setup)) File.Move(aside, setup); return; }
                if (File.Exists(aside)) File.Delete(aside);
                string d = Path.GetDirectoryName(setup), top = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SteelSeries");
                while (d.Length > top.Length && Directory.Exists(d) && Directory.GetFileSystemEntries(d).Length == 0) { Directory.Delete(d); d = Path.GetDirectoryName(d); }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}