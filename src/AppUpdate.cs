using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ArctisSlim
{
    /// <summary>A version of this app on its GitHub release page.</summary>
    public sealed class AppRelease { public Version Version; public string Url, Sha256; }

    /// <summary>Installs this app for the current user and replaces it with newer releases from GitHub.</summary>
    public static class AppUpdate
    {
        const string Repo = "ChrisEh/arctis-slim", FileName = "ArctisSlim.exe";
        const string Feed = "https://api.github.com/repos/" + Repo + "/releases/latest";

        public static string ExePath { get { return Assembly.GetEntryAssembly().Location; } }
        public static Version Current { get { return Assembly.GetEntryAssembly().GetName().Version; } }
        public static string Text(Version v) { return v.ToString(3); }

        // ---- look for a release ------------------------------------------------------------------------

        /// <summary>The newest release if it is newer than <paramref name="have"/>, otherwise null.</summary>
        public static AppRelease Check(Version have)
        {
            using (var rs = Get(Feed))
            using (var s = rs.GetResponseStream()) return Parse(s, have);
        }

        public static AppRelease Parse(Stream json, Version have)
        {
            var r = (Reply)new DataContractJsonSerializer(typeof(Reply)).ReadObject(json);
            var tag = Regex.Match(r.Tag ?? "", @"^v(\d{1,5}\.\d{1,5}\.\d{1,5})$");
            if (!tag.Success) throw new InvalidDataException("The release page sent an unexpected reply.");
            var version = new Version(tag.Groups[1].Value + ".0");
            if (r.Draft || r.Prerelease || version <= have) return null;
            foreach (var a in r.Assets ?? new Asset[0])
            {
                if (a.Name != FileName) continue;
                var sum = Regex.Match(a.Digest ?? "", "^sha256:([0-9a-fA-F]{64})$");
                if (!sum.Success) throw new InvalidDataException("The release has no checksum.");
                // The address is built here and not taken from the reply.
                return new AppRelease { Version = version, Sha256 = sum.Groups[1].Value, Url = "https://github.com/" + Repo + "/releases/download/" + r.Tag + "/" + FileName };
            }
            throw new InvalidDataException("The release has no " + FileName + ".");
        }

        static HttpWebResponse Get(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var rq = (HttpWebRequest)WebRequest.Create(url);
            rq.UserAgent = "ArctisSlim"; rq.Timeout = 20000; rq.ReadWriteTimeout = 30000;   // GitHub refuses requests without a user agent
            var rs = (HttpWebResponse)rq.GetResponse();
            if (IsGitHub(rs.ResponseUri)) return rs;
            rs.Close(); throw new InvalidDataException("GitHub redirected to an unexpected address.");
        }

        public static bool IsGitHub(Uri u)
        {
            return u.Scheme == "https" && u.IsDefaultPort && (u.Host == "github.com" || u.Host == "api.github.com" || u.Host.EndsWith(".githubusercontent.com"));
        }

        /// <summary>True once a newer version is in place and only waits for the next start.</summary>
        public static bool Ready { get; private set; }
        static readonly object Gate = new object();

        /// <summary>Downloads, checks and swaps in a release. False if another part of the app already did.</summary>
        public static bool Apply(AppRelease r, string exe, Action<int> progress, Action<string> start)
        {
            lock (Gate)
            {
                if (Ready) return false;
                Replace(exe, Download(r, exe, progress), start); return Ready = true;
            }
        }

        // ---- replace this file -------------------------------------------------------------------------

        /// <summary>Downloads next to <paramref name="exe"/> and returns the file once its checksum and version are right.</summary>
        public static string Download(AppRelease r, string exe, Action<int> progress)
        {
            string file = exe + ".new";
            using (var rs = Get(r.Url)) try { Updates.Receive(rs, file, progress); } catch { File.Delete(file); throw; }
            Accept(file, r);
            return file;
        }

        /// <summary>Deletes the file and throws unless it is exactly the released one.</summary>
        public static void Accept(string file, AppRelease r)
        {
            string problem = null;
            using (var h = SHA256.Create()) using (var fs = File.OpenRead(file))
                if (!BitConverter.ToString(h.ComputeHash(fs)).Replace("-", "").Equals(r.Sha256, StringComparison.OrdinalIgnoreCase)) problem = "The checksum does not match.";
            // A release built with the wrong version number would otherwise be offered again and again.
            if (problem == null && FileVersion(file) != r.Version) problem = "The file is not version " + Text(r.Version) + ".";
            if (problem != null) { File.Delete(file); throw new InvalidDataException(problem); }
        }

        internal static Version FileVersion(string file) { try { return AssemblyName.GetAssemblyName(file).Version; } catch (BadImageFormatException) { return null; } }

        /// <summary>Puts <paramref name="fresh"/> in place of <paramref name="exe"/> and starts it. If that fails, the old file is back.</summary>
        public static void Replace(string exe, string fresh, Action<string> start)
        {
            string old = exe + ".old";
            File.Delete(old);
            File.Move(exe, old);   // Windows lets a running program be renamed, but not overwritten
            try { File.Move(fresh, exe); start(exe); }
            catch { Undo(exe); throw; }
        }

        /// <summary>Puts the previous version back.</summary>
        public static void Undo(string exe) { File.Delete(exe); File.Move(exe + ".old", exe); Ready = false; }

        public static void Start(string exe, bool hidden) { using (Process.Start(new ProcessStartInfo(exe, "--updated" + (hidden ? " --background" : "")) { UseShellExecute = false })) { } }

        /// <summary>Removes what an update left behind. The previous version may need a moment to exit.</summary>
        public static void CleanUp(string exe)
        {
            try { File.Delete(exe + ".new"); } catch (UnauthorizedAccessException) { } catch (IOException) { }   // from a download that was interrupted
            for (int i = 0; i < 20 && File.Exists(exe + ".old"); i++)
                try { File.Delete(exe + ".old"); } catch (UnauthorizedAccessException) { Thread.Sleep(100); } catch (IOException) { Thread.Sleep(100); }
        }

        // ---- install -----------------------------------------------------------------------------------

        public static string InstallFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Arctis Slim"); } }
        public static bool Installed { get { return string.Equals(Path.GetDirectoryName(ExePath), InstallFolder, StringComparison.OrdinalIgnoreCase); } }

        /// <summary>Copies the program to the folder, adds a shortcut in each of the others and returns the installed file.</summary>
        public static string Install(string from, string folder, params string[] shortcutFolders)
        {
            string to = Path.Combine(folder, FileName);
            Directory.CreateDirectory(folder);
            if (!File.Exists(to) || !(FileVersion(to) > FileVersion(from))) File.WriteAllBytes(to, File.ReadAllBytes(from));   // never replaces a newer one
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            foreach (string f in shortcutFolders)
            {
                dynamic s = shell.CreateShortcut(Path.Combine(f, Setup.Shortcut));
                s.TargetPath = to; s.WorkingDirectory = folder; s.IconLocation = to + ",0"; s.Description = "Arctis Pro Wireless settings"; s.Save();
            }
            return to;
        }

#pragma warning disable 649   // filled by the JSON reader
        [DataContract] sealed class Reply
        {
            [DataMember(Name = "tag_name")] public string Tag;
            [DataMember(Name = "draft")] public bool Draft;
            [DataMember(Name = "prerelease")] public bool Prerelease;
            [DataMember(Name = "assets")] public Asset[] Assets;
        }
        [DataContract] sealed class Asset { [DataMember(Name = "name")] public string Name; [DataMember(Name = "digest")] public string Digest; }
#pragma warning restore 649
    }
}
