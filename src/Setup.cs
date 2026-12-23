using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace ArctisSlim
{
    /// <summary>The entry of this app under "Installed apps" in the Windows settings, and what happens when someone clicks Uninstall there.</summary>
    public static class Setup
    {
        internal static string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Arctis Slim";   // the tests use another place
        internal const string Shortcut = "Arctis Slim.lnk";

        /// <summary>Writes the entry for an installed copy. Runs at every start, so an update changes the version shown.</summary>
        public static void Register(string exe)
        {
            var want = new Dictionary<string, object> {
                { "DisplayName", "Arctis Slim" }, { "DisplayVersion", AppUpdate.Text(AppUpdate.FileVersion(exe)) }, { "DisplayIcon", exe }, { "Publisher", "ChrisEh" }, { "InstallLocation", Path.GetDirectoryName(exe) },
                { "UninstallString", "\"" + exe + "\" --uninstall" }, { "URLInfoAbout", "https://github.com/ChrisEh/arctis-slim" }, { "EstimatedSize", (int)(new FileInfo(exe).Length / 1024) }, { "NoModify", 1 }, { "NoRepair", 1 } };
            using (var k = Registry.CurrentUser.CreateSubKey(Key)) foreach (var x in want) if (!Equals(k.GetValue(x.Key), x.Value)) k.SetValue(x.Key, x.Value);
        }

        /// <summary>Removes everything but the program file, which is still running: shortcuts to it, settings, start entry, downloads.</summary>
        public static void Clear(string exe, params string[] shortcutFolders)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            foreach (string f in shortcutFolders)
            {
                string link = Path.Combine(f, Shortcut); if (!File.Exists(link)) continue;
                if (string.Equals((string)shell.CreateShortcut(link).TargetPath, exe, StringComparison.OrdinalIgnoreCase)) File.Delete(link);   // not one that leads to another copy
            }
            Options.Background = false; Registry.CurrentUser.DeleteSubKeyTree(Options.Root, false); Registry.CurrentUser.DeleteSubKeyTree(Key, false);
            GgPackage.DeleteDownloads(GgPackage.DownloadFolder, null);
            if (Directory.Exists(DtsDriver.Folder)) Directory.Delete(DtsDriver.Folder, true);
            string data = Path.GetDirectoryName(DtsDriver.Folder); if (Directory.Exists(data) && Directory.GetFileSystemEntries(data).Length == 0) Directory.Delete(data);
        }

        /// <summary>Deletes the program file as soon as this process has ended, then its folder if nothing else is in it.</summary>
        public static void DeleteSelf(string exe)
        {
            var p = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /q /c \"for /l %i in (1,1,20) do if exist \"%SLIM_EXE%\" (ping -n 2 127.0.0.1 >nul & del /f /q \"%SLIM_EXE%\" 2>nul) & rmdir \"%SLIM_DIR%\" 2>nul\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory };
            p.EnvironmentVariables["SLIM_EXE"] = exe; p.EnvironmentVariables["SLIM_DIR"] = Path.GetDirectoryName(exe);
            using (Process.Start(p)) { }
        }
    }
}
