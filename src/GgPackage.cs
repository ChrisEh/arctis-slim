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

        /// <summary>Starts the installer. When it is done, its file is deleted and <paramref name="done"/> is called on another thread.</summary>
        public static void Install(string file, Action done)
        {
            bool had = Updates.InstalledGG() != null || Directory.Exists(Updates.GGFolder);
            var p = Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
            if (p == null) return;
            new Thread(delegate()
            {
                using (p) p.WaitForExit();
                for (int i = 0; i < 20 && File.Exists(file); i++) try { File.Delete(file); } catch (IOException) { Thread.Sleep(250); } catch (UnauthorizedAccessException) { Thread.Sleep(250); }
                Tidy();
                if (!had && Updates.InstalledGG() != null) Options.AddedGG = Stamp(Updates.GGFolder);
                done();
            }) { IsBackground = true }.Start();
        }

        /// <summary>When the folder was created. A later installation by someone else has a different value.</summary>
        static long Stamp(string folder) { return Directory.Exists(folder) ? Directory.GetCreationTimeUtc(folder).Ticks : 0; }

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

        /// <summary>Removes the GG this app added. Windows asks for admin rights. Returns false if GG is still there afterwards.</summary>
        public static bool Remove()
        {
            if (!Ours) return false;
            RunUninstaller("/S");
            // The uninstaller continues in a copy of itself, so its result counts and not its exit.
            for (int i = 0; i < 180 && Updates.InstalledGG() != null; i++) Thread.Sleep(1000);
            if (Updates.InstalledGG() != null) return false;
            Options.AddedGG = 0; return true;
        }

        static void RunUninstaller(string arguments)
        {
            string exe = Path.Combine(Updates.GGFolder, "uninst.exe"), problem = Updates.VerifySigner(exe);
            if (problem != null) throw new InvalidDataException(problem);
            using (var p = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = true })) if (p != null) p.WaitForExit();
        }

        /// <summary>
        /// Opens the uninstaller of any GG, for someone who asked for exactly that. It runs visibly, so it can be cancelled there.
        /// Waits until it has ended and returns whether GG is gone.
        /// </summary>
        public static bool Uninstall()
        {
            try { RunUninstaller(""); }
            catch (System.ComponentModel.Win32Exception e) { if (e.NativeErrorCode == 1223) return false; throw; }   // admin rights declined
            // An NSIS uninstaller continues in a temporary copy of itself, called Au_.exe or Un_A.exe.
            for (int quiet = 0; quiet < 6; quiet++)
            {
                Thread.Sleep(500);
                foreach (var p in Process.GetProcesses()) using (p) if (Regex.IsMatch(p.ProcessName, "^([A-Z]u_|Un_[A-Z])$")) quiet = -1;
            }
            if (Updates.InstalledGG() != null) return false;
            Options.AddedGG = 0; return true;
        }
    }
}
