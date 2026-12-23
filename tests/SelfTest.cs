using System;
using System.IO;
using ArctisSlim;

// SelfTest.exe                         checks that need no headset and no network
// SelfTest.exe verify <file> <md5>     runs the installer check on a real file
// SelfTest.exe feed <gg version>       asks the real release feed
// SelfTest.exe receive <file> <md5>    streams a local file through the download and acceptance code
// SelfTest.exe dts                     shows the current DTS values, changes nothing
// SelfTest.exe dts-sound               measures what DTS does to the sound (quiet tones), then restores the settings
// SelfTest.exe mic                     runs the live preview for 3 seconds
// SelfTest.exe drivers                 real driver lookup and Windows Update search
static class SelfTest
{
    static int failed;
    static void Is(string what, object want, object got) { bool ok = Equals(want, got); if (!ok) failed++; Console.WriteLine((ok ? "ok    " : "FAIL  ") + what + (ok ? "" : ": wanted " + want + ", got " + got)); }
    static bool Throws(Action a) { try { a(); return false; } catch (Exception) { return true; } }

    static int Main(string[] a)
    {
        if (a.Length > 0) return Live(a);
        Is("manifest, one version", "1.17", Updates.ParseManifest("{ \"firmware_version\": \"1.17.0.0\" }"));
        Is("manifest, two versions", "1.10 / 1.12", Updates.ParseManifest("{ \"firmware_version\": \"1.10.0.0/1.12.0.0\" }"));
        Is("manifest, keeps unusual versions", "1.17.2.0", Updates.ParseManifest("{\"firmware_version\":\"1.17.2.0\"}"));
        Is("manifest, missing", null, Updates.ParseManifest("{}"));
        Is("official url", true, Updates.IsOfficialUrl("https://engine.steelseriescdn.com/x.exe"));
        foreach (var u in new[] { "http://engine.steelseriescdn.com/x.exe", "https://steelseriescdn.com.evil.test/x.exe", "https://evilsteelseries.com/x.exe", "https://a@evil.test/x.exe", "https://engine.steelseriescdn.com:444/x.exe", "x.exe" })
            Is("rejects " + u, false, Updates.IsOfficialUrl(u));
        var r = Updates.ParseRelease("{\"version\":\"126.0.0\",\"installer_url\":\"https:\\/\\/engine.steelseriescdn.com\\/a.exe\",\"checksum\":\"AB\"}");
        Is("release url", "https://engine.steelseriescdn.com/a.exe", r.Url);
        Is("release, incomplete reply", true, Throws(delegate { Updates.ParseRelease("{\"version\":\"1\"}"); }));
        Is("release, foreign url", true, Throws(delegate { Updates.ParseRelease("{\"version\":\"1\",\"installer_url\":\"https://evil.test/a.exe\",\"checksum\":\"AB\"}"); }));
        Is("driver match", true, Updates.IsHeadsetDriver(@"USB\VID_1038&PID_1294&MI_00"));
        Is("driver, other device", false, Updates.IsHeadsetDriver(@"usb\vid_18d1&pid_4ee7"));
        Is("sidetone 9 accepted", true, Setting.Sidetone.Accepts(9)); Is("sidetone 10 refused", false, Setting.Sidetone.Accepts(10));
        Is("auto-off 90 min accepted", true, Setting.AutoOff.Accepts(9)); Is("auto-off 40 min refused", false, Setting.AutoOff.Accepts(4));
        Is("timeout 90 s accepted", true, Setting.Timeout.Accepts(9)); Is("timeout 100 s refused", false, Setting.Timeout.Accepts(10)); Is("timeout 0 refused", false, Setting.Timeout.Accepts(0));
        Is("out of range write throws", true, Throws(delegate { Headset.Write(Setting.Sidetone, 99); }));
        AppTests(); MixerTests(); CleanupTests(); ProfileTests(); GgConfigTests();
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED"); return failed;
    }

    static void GameTests()
    {
        Is("games: none at first", false, Games.Any); Games.Assign("CS2.exe", "Voice"); Games.Assign("a b.exe", "Voice");
        Is("games: found in any spelling", "Voice", Games.ProfileFor("cs2.EXE")); Is("games: unknown program", null, Games.ProfileFor("notepad.exe")); Is("games: by profile", "a b.exe, cs2.exe", string.Join(", ", Games.Of("voice")));
        Profiles.Rename("Voice", "Loud"); Is("games: follow a renamed profile", "Loud", Games.ProfileFor("cs2.exe")); Profiles.Rename("Loud", "VOICE"); Profiles.Rename("VOICE", "Voice"); Is("games: follow a new spelling", "Voice", Games.ProfileFor("cs2.exe"));
        Games.Assign("a b.exe", null); Is("games: removed", "cs2.exe", string.Join(", ", Games.Of("Voice")));
        Profiles.Save("Temp", Profiles.Load("Voice")); Games.Assign("t.exe", "Temp"); Profiles.Delete("Temp"); Is("games: go with a deleted profile", null, Games.ProfileFor("t.exe")); Games.Assign("cs2.exe", null);

        string on = "Default", log = "", kept = "";
        var f = new GameFollower(delegate(string p) { return p == "a.exe" ? "A" : p == "b.exe" ? "B" : null; }, delegate { return on; }, delegate(string p, bool store) { on = p; log += p + (store ? "! " : " "); });
        f.Remember = delegate(string b, string p) { kept = b + ">" + p; };
        Is("follow: other programs do nothing", "False ", f.Front(1, "x.exe") + " " + log);
        Is("follow: game switches", "True A ", f.Front(2, "a.exe") + " " + log); Is("follow: return is remembered", "Default>A", kept);
        f.Front(1, "x.exe"); f.Front(2, "a.exe"); Is("follow: leaving for a moment changes nothing", "A ", log);
        f.Ended(1); Is("follow: another program ends", "A ", log); f.Ended(2); Is("follow: back after the game", "A Default! ", log); Is("follow: nothing left to remember", ">", kept);
        log = ""; f.Front(3, "a.exe"); on = "Mine"; f.Ended(3); Is("follow: own choice stays", "A Mine", log + on);
        log = ""; on = "Default"; f.Front(4, "a.exe"); f.Front(5, "b.exe"); f.Ended(4); Is("follow: second game keeps its profile", "A B ", log); f.Ended(5); Is("follow: back to the first profile", "A B Default! ", log);
        log = ""; on = "A"; f.Front(6, "a.exe"); f.Ended(6); Is("follow: already active", "", log);

        var w = new BatteryWarning(); Func<bool, int, int, string> next = delegate(bool headset, int bars, int spare) { return w.Next(new Status { StationFound = true, HeadsetOn = headset, Battery = bars, SpareInCharger = spare > 0, Spare = spare }); };
        Is("battery: no warning at two bars", null, next(true, 2, 4)); Is("battery: warning at one", "One of four bars is left. The spare battery is full.", next(true, 1, 4)); Is("battery: only once", null, next(true, 1, 4));
        Is("battery: again when empty", "It is almost empty. The spare battery has 2 of 4 bars.", next(true, 0, 2)); Is("battery: headset off", null, next(false, 0, 2)); next(true, 4, 1); Is("battery: again after a swap", "One of four bars is left. There is no battery in the charger.", next(true, 1, 0));
        Is("battery: unknown level", null, new BatteryWarning().Next(new Status { HeadsetOn = true })); Is("battery: line", "Battery 3 of 4, spare 4 of 4", BatteryWarning.Line(new Status { StationFound = true, HeadsetOn = true, Battery = 3, SpareInCharger = true, Spare = 4 }));

        // The real package cannot be part of the tests, so these cover what guards it.
        string dir = Path.Combine(Path.GetTempPath(), "slimdts" + Guid.NewGuid().ToString("N")), zip = Path.Combine(dir, "a.zip"), to = Path.Combine(dir, "to"); Directory.CreateDirectory(dir); DtsDriver.Folder = Path.Combine(dir, "kept");
        Action<string[]> pack = delegate(string[] files) { File.Delete(zip); using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create)) foreach (string entry in files) using (var o = new StreamWriter(z.CreateEntry(entry).Open())) o.Write("x"); };
        pack(new[] { "amd64/ssdtshpx_setup.exe", "amd64/UWP/a.inf", "x86/b.inf", "c.txt" }); DtsDriver.Unpack(zip, to);
        Is("dts: only the 64-bit part is unpacked", @"amd64\ssdtshpx_setup.exe, amd64\UWP\a.inf", string.Join(", ", Array.ConvertAll(Directory.GetFiles(to, "*", SearchOption.AllDirectories), delegate(string path) { return path.Substring(to.Length + 1); })));
        pack(new[] { "amd64/../../out.txt" }); Is("dts: no file outside the folder", "True False", Throws(delegate { DtsDriver.Unpack(zip, to); }) + " " + File.Exists(Path.Combine(dir, "out.txt")));
        Is("dts: another package is refused", false, DtsDriver.Genuine(zip)); Is("dts: nothing kept", false, DtsDriver.Kept); Is("dts: nothing to install", true, Throws(delegate { DtsDriver.Install(); }));
        Directory.CreateDirectory(Path.Combine(DtsDriver.Folder, "amd64")); File.WriteAllText(Path.Combine(DtsDriver.Folder, @"amd64\ssdtshpx_setup.exe"), "x"); File.WriteAllText(Path.Combine(DtsDriver.Folder, "version.txt"), "1.0"); Is("dts: another version is not used", false, DtsDriver.Kept);
        Is("dts: setup, then the sound service", "/d /c \"\"" + Path.Combine(DtsDriver.Folder, @"amd64\ssdtshpx_setup.exe") + "\" -p & net stop audiosrv /y & net start audiosrv\"", DtsDriver.Arguments);
        string dll = Path.Combine(dir, "d.dll"); File.WriteAllText(dll, "x"); bool sound = System.Diagnostics.Process.GetProcessesByName("audiodg").Length > 0; Is("dts: a newer driver is not loaded yet", sound, DtsDriver.Unloaded(dll));
        File.SetCreationTime(dll, DateTime.Now.AddYears(-1)); Is("dts: an older driver is", false, DtsDriver.Unloaded(dll)); Is("dts: a missing driver is no reason to restart", false, DtsDriver.Unloaded(dll + "x"));
        File.WriteAllText(Path.Combine(DtsDriver.Folder, "version.txt"), "2.4.0.0"); Is("dts: an unsigned setup program is never started", "True True", DtsDriver.Kept + " " + Throws(delegate { DtsDriver.Install(); })); Directory.Delete(dir, true);

        // The entry under "Installed apps", with a copy of this program.
        string key = Setup.Key; Setup.Key = Options.Root + "Uninstall"; Directory.CreateDirectory(dir); string exe = Path.Combine(dir, "ArctisSlim.exe"); File.Copy(System.Reflection.Assembly.GetEntryAssembly().Location, exe); Setup.Register(exe);
        using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Setup.Key)) Is("setup: entry", "Arctis Slim " + AppUpdate.Text(AppUpdate.Current) + " \"" + exe + "\" --uninstall", k.GetValue("DisplayName") + " " + k.GetValue("DisplayVersion") + " " + k.GetValue("UninstallString"));
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Setup.Key); Setup.Key = key; Setup.DeleteSelf(exe); for (int i = 0; i < 60 && Directory.Exists(dir); i++) System.Threading.Thread.Sleep(100); Is("setup: file and folder delete themselves", false, Directory.Exists(dir));
    }
    static void ProfileTests()
    {
        string root = Options.Root; Options.Root = @"Software\ArctisSlimSelfTest";
        try
        {
            var v = Profiles.Parse("sidetone=5 dts=1 bass=25 timeout=9");
            Is("profile: text survives a round trip", "sidetone=5 timeout=9 dts=1 bass=25", Profiles.Write(v));
            Is("profile: damaged entries are left out", "limiter=1", Profiles.Write(Profiles.Parse("sidetone=99 limiter=1 x=2 eq bass= autooff=4 =")));
            Is("profile: volumes are not part of it", 0, Profiles.Parse("gamevolume=100 chatvolume=100").Count);
            Is("profile: none at first", 0, Profiles.Names().Length); Is("profile: none active", null, Profiles.Active);
            Profiles.Save(@"Game \ night & more", v); Profiles.Active = @"Game \ night & more";
            Is("profile: odd name is kept", @"Game \ night & more", Profiles.Active);
            Profiles.Active = @"GAME \ night & more"; Is("profile: active in its own spelling", @"Game \ night & more", Profiles.Active);
            Is("profile: name taken, other case", true, Profiles.Problem(@"GAME \ night & more", null) != null);
            Is("profile: own name is fine", null, Profiles.Problem(@"GAME \ night & more", @"Game \ night & more"));
            Is("profile: empty name refused", true, Profiles.Problem("", null) != null && Profiles.Problem(" a", null) != null);
            Is("profile: long name refused", true, Profiles.Problem(new string('x', 41), null) != null);
            Is("profile: free name", @"Game \ night & more 2", Profiles.Unique(@"Game \ night & more"));
            Profiles.Save("Late 2", v); Is("profile: counts on", "Late 3", Profiles.Unique("Late 2")); Is("profile: free name with a number stays", "Late 4", Profiles.Unique("Late 4")); Profiles.Delete("Late 2");
            Profiles.Rename(@"Game \ night & more", @"GAME \ night & more"); Is("profile: new spelling", @"GAME \ night & more", string.Join("|", Profiles.Names()));
            Profiles.Rename(@"GAME \ night & more", "Voice"); Is("profile: renamed and still active", "Voice", Profiles.Active);
            Is("profile: values follow the name", "sidetone=5 timeout=9 dts=1 bass=25", Profiles.Write(Profiles.Load("Voice")));
            Profiles.Keep(Setting.Sidetone, 8); Profiles.Keep(Setting.Limiter, 1); Is("profile: a change is saved by itself", "sidetone=8 limiter=1 timeout=9 dts=1 bass=25", Profiles.Write(Profiles.Load("Voice")));
            Profiles.Save("Other", v); Profiles.Keep(Setting.Sidetone, 3); Is("profile: only the active one is changed", "sidetone=5 timeout=9 dts=1 bass=25", Profiles.Write(Profiles.Load("Other"))); Profiles.Delete("Other");
            Profiles.Keep(VolumeSetting.Game, 40); Is("profile: a volume is not saved", false, Profiles.Write(Profiles.Load("Voice")).Contains("volume"));
            Options.Migrate(); Is("switches: all off for a new user", "False False False", Options.AutoApp + " " + Options.AutoFirmware + " " + Options.AutoDriver);
            Is("switches: no battery warning at first", false, Options.BatteryWarning); Options.BatteryWarning = true; Is("switches: battery warning can be switched on", true, Options.BatteryWarning);
            Options.AutoApp = true; Options.Migrate(); Is("switches: independent of each other", "True False False", Options.AutoApp + " " + Options.AutoFirmware + " " + Options.AutoDriver);
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Options.Root)) { k.DeleteValue("AutoFirmware"); k.DeleteValue("AutoDriver"); k.SetValue("Background", 1); }
            Options.Migrate(); Is("switches: the old single switch is taken over", "True True True", Options.AutoApp + " " + Options.AutoFirmware + " " + Options.AutoDriver);
            GameTests();
            Profiles.Delete("Voice"); Is("profile: deleted", 0, Profiles.Names().Length); Is("profile: deleted is not active", null, Profiles.Active);
            Is("profile: applying a missing one is refused", true, Profiles.Apply("Voice") != null);
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Options.Root, false); Options.Root = root; }
    }

    static void GgConfigTests()
    {
        string json = "{\"sidetone\":{\"value\":7},\"volume_limiter\":{\"value\":1},\"off_time\":{\"value\":3},\"display_timeout\":{\"value\":9},\"screensaver_mode\":{\"value\":2},\"equalizer\":{\"preset\":4,\"band_100\":6},"
            + "\"mute_mic_brightness\":{\"value\":10},\"oled_brightness\":{\"value\":8},\"bt_startup_mode\":{\"value\":1},\"bt_gamemute_pref\":{\"value\":0},\"dts_hpx_v2_surround\":{\"state\":1},\"dts_hpx_v2_room_model\":{\"room\":2},"
            + "\"dts_hpx_v2_stereo\":{\"mode\":1},\"dts_hpx_v2_bass_enhancement\":{\"enabled\":1,\"level\":50},\"dts_hpx_v2_dialogue_enhancement\":{\"enabled\":0,\"level\":25}}";
        var c = GgConfigs.Parse("A", json);
        Is("GG import: all settings", "sidetone=7 limiter=1 autooff=3 eq=4 mutelight=10 brightness=8 timeout=9 idlemode=2 btautostart=1 btmutegame=0 dts=1 surround=2 stereo=1 bass=50 dialogue=0", Profiles.Write(c.Values));
        Is("GG import: flat curve is not mentioned", false, c.OwnCurve); Is("GG import: own curve is mentioned", true, GgConfigs.Parse("A", "{\"equalizer\":{\"preset\":6,\"band_100\":9}}").OwnCurve);
        Is("GG import: odd values are left out", "limiter=0", Profiles.Write(GgConfigs.Parse("A", "{\"sidetone\":{\"value\":70},\"volume_limiter\":{\"value\":0},\"off_time\":{\"value\":5},\"surround\":7}").Values));
        Is("GG import: missing database is an error", true, Throws(delegate { GgConfigs.Read(@"C:\does\not\exist.db"); }));
        if (!File.Exists(GgConfigs.Database)) { Console.WriteLine("skip  GG import: no GG database on this PC"); return; }
        var before = new FileInfo(GgConfigs.Database); var w = System.Diagnostics.Stopwatch.StartNew(); var all = GgConfigs.Read(GgConfigs.Database); w.Stop();
        var after = new FileInfo(GgConfigs.Database);
        Is("GG import: real database is unchanged", before.Length + " " + before.LastWriteTimeUtc.Ticks, after.Length + " " + after.LastWriteTimeUtc.Ticks);
        Console.WriteLine("info  GG import: " + all.Count + " configuration(s) in " + w.ElapsedMilliseconds + " ms"); foreach (var x in all) Console.WriteLine("info  " + x.Name + ": " + Profiles.Write(x.Values));
    }

    static AppRelease App(string json, string have) { return AppUpdate.Parse(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)), new Version(have)); }

    static void AppTests()
    {
        string sum = new string('a', 64), asset = "\"assets\":[{\"name\":\"notes.txt\"},{\"name\":\"ArctisSlim.exe\",\"digest\":\"sha256:" + sum + "\",\"browser_download_url\":\"https://evil.test/x.exe\"}]";
        var r = App("{\"tag_name\":\"v1.10.0\",\"body\":\"\\\"tag_name\\\":\\\"v9.9.9\\\"\"," + asset + "}", "1.9.0.0");
        Is("app: 1.10.0 is newer than 1.9.0", "1.10.0", r == null ? null : AppUpdate.Text(r.Version));
        Is("app: address does not come from the reply", "https://github.com/ChrisEh/arctis-slim/releases/download/v1.10.0/ArctisSlim.exe", r.Url);
        Is("app: same version is no update", null, App("{\"tag_name\":\"v1.10.0\"," + asset + "}", "1.10.0.0"));
        Is("app: older version is no update", null, App("{\"tag_name\":\"v1.9.0\"," + asset + "}", "1.10.0.0"));
        Is("app: prerelease is no update", null, App("{\"tag_name\":\"v2.0.0\",\"prerelease\":true," + asset + "}", "1.0.0.0"));
        Is("app: odd tag refused", true, Throws(delegate { App("{\"tag_name\":\"v2.0.0/../../x\"," + asset + "}", "1.0.0.0"); }));
        Is("app: missing checksum refused", true, Throws(delegate { App("{\"tag_name\":\"v2.0.0\",\"assets\":[{\"name\":\"ArctisSlim.exe\"}]}", "1.0.0.0"); }));
        Is("app: missing file refused", true, Throws(delegate { App("{\"tag_name\":\"v2.0.0\",\"assets\":[]}", "1.0.0.0"); }));
        Is("app: GitHub download host", true, AppUpdate.IsGitHub(new Uri("https://release-assets.githubusercontent.com/x")));
        foreach (var u in new[] { "http://github.com/x", "https://github.com.evil.test/x", "https://evilgithubusercontent.com/x", "https://github.com:444/x" }) Is("app: rejects " + u, false, AppUpdate.IsGitHub(new Uri(u)));

        string dir = Path.Combine(Path.GetTempPath(), "ArctisSlim-test-" + Guid.NewGuid().ToString("N")), exe = Path.Combine(dir, "a.exe"), fresh = exe + ".new", self = AppUpdate.ExePath;
        Directory.CreateDirectory(dir);
        try
        {
            string hash; using (var h = System.Security.Cryptography.SHA256.Create()) hash = BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(self))).Replace("-", "");
            File.Copy(self, fresh); AppUpdate.Accept(fresh, new AppRelease { Version = AppUpdate.Current, Sha256 = hash }); Is("app: right file accepted", true, File.Exists(fresh));
            Is("app: wrong version refused", true, Throws(delegate { AppUpdate.Accept(fresh, new AppRelease { Version = new Version("9.0.0.0"), Sha256 = hash }); })); Is("app: ... and deleted", false, File.Exists(fresh));
            File.Copy(self, fresh); using (var f = File.OpenWrite(fresh)) { f.Position = 2000; f.WriteByte(0x5A); }
            Is("app: changed file refused", true, Throws(delegate { AppUpdate.Accept(fresh, new AppRelease { Version = AppUpdate.Current, Sha256 = hash }); })); Is("app: ... and deleted", false, File.Exists(fresh));

            File.WriteAllText(exe, "old"); File.WriteAllText(fresh, "new"); string started = null;
            AppUpdate.Replace(exe, fresh, delegate(string p) { started = File.ReadAllText(p); });
            Is("app: replaced and started", "new", started); AppUpdate.CleanUp(exe); Is("app: old file removed", 1, Directory.GetFiles(dir).Length);
            File.WriteAllText(fresh, "newer"); Is("app: failed start is reported", true, Throws(delegate { AppUpdate.Replace(exe, fresh, delegate { throw new Exception("blocked"); }); }));
            Is("app: ... and the old version is back", "new", File.ReadAllText(exe));
            Is("app: missing download is reported", true, Throws(delegate { AppUpdate.Replace(exe, fresh, delegate { }); })); Is("app: ... and the old version is back", "new", File.ReadAllText(exe));

            string to = AppUpdate.Install(self, Path.Combine(dir, "in"), dir); Is("app: installed copy is identical", new FileInfo(self).Length, new FileInfo(to).Length);
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); Is("app: shortcut target", to.ToLowerInvariant(), ((string)shell.CreateShortcut(Path.Combine(dir, "Arctis Slim.lnk")).TargetPath).ToLowerInvariant());
        }
        finally { Directory.Delete(dir, true); }
    }

    static void CleanupTests()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ArctisSlim-test-" + Guid.NewGuid().ToString("N")), gg = Path.Combine(dir, "GG"), dl = Path.Combine(dir, "dl");
        Directory.CreateDirectory(gg);
        try
        {
            long stamp = Directory.GetCreationTimeUtc(gg).Ticks;
            Is("cleanup: GG that was there before stays", false, GgPackage.IsOurs(0, true, gg));
            Is("cleanup: the GG we added is ours", true, GgPackage.IsOurs(stamp, true, gg));
            Is("cleanup: not installed is not ours", false, GgPackage.IsOurs(stamp, false, gg));
            Directory.SetCreationTimeUtc(gg, DateTime.UtcNow.AddHours(1)); Is("cleanup: a GG installed again later is not ours", false, GgPackage.IsOurs(stamp, true, gg));
            Directory.Delete(gg); Is("cleanup: missing folder is not ours", false, GgPackage.IsOurs(stamp, true, gg));
            Is("cleanup: on this PC GG is not ours", false, GgPackage.Ours); Is("cleanup: ... so removal refuses", false, GgPackage.Remove(delegate { }));

            Directory.CreateDirectory(dl); foreach (var f in new[] { "SteelSeriesGG-125.0.0.exe", "SteelSeriesGG-127.0.0.exe", "other.exe" }) File.WriteAllText(Path.Combine(dl, f), "x");
            GgPackage.DeleteDownloads(dl, new Version("126.0.0")); Is("cleanup: old package deleted, waiting one kept", "127 True, 125 False, other True", "127 " + File.Exists(Path.Combine(dl, "SteelSeriesGG-127.0.0.exe")) + ", 125 " + File.Exists(Path.Combine(dl, "SteelSeriesGG-125.0.0.exe")) + ", other " + File.Exists(Path.Combine(dl, "other.exe")));
            GgPackage.DeleteDownloads(dl, null); Is("cleanup: only our own files are deleted", "other.exe", string.Join(" ", Array.ConvertAll(Directory.GetFiles(dl), Path.GetFileName)));
            File.Delete(Path.Combine(dl, "other.exe")); GgPackage.DeleteDownloads(dl, null); Is("cleanup: empty folder is removed", false, Directory.Exists(dl));
        }
        finally { Directory.Delete(dir, true); }
        Is("cleanup: unsigned file is refused", false, Updates.VerifySigner(AppUpdate.ExePath) == null);
        string un = Path.Combine(Updates.GGFolder, "uninst.exe"); if (File.Exists(un)) Is("cleanup: real GG uninstaller is recognized", null, Updates.VerifySigner(un));
    }

    static string Mix(int balance, int game, int chat) { Balance.Apply(balance, ref game, ref chat); return game + "/" + chat; }

    static void MixerTests()
    {
        Is("mixer: equal volumes are balanced", 50, Balance.From(40, 40)); Is("mixer: both silent is balanced", 50, Balance.From(0, 0));
        Is("mixer: chat only", 100, Balance.From(0, 80)); Is("mixer: game only", 0, Balance.From(80, 0));
        Is("mixer: to the middle", "80/80", Mix(50, 20, 80)); Is("mixer: all the way to game", "80/0", Mix(0, 80, 80)); Is("mixer: half way to chat", "40/80", Mix(75, 80, 80));
        int worst = 0, over = 0;
        for (int top = 50; top <= 100; top++) for (int b = 0; b <= 100; b++) { int g = top, c = top; Balance.Apply(b, ref g, ref c); worst = Math.Max(worst, Math.Abs(Balance.From(g, c) - b)); if (Math.Max(g, c) != top || Math.Min(g, c) < 0) over++; }
        Is("mixer: the slider stays where it was put", true, worst <= 1); Is("mixer: never louder than before", 0, over);
        Is("volume 101 refused", true, Throws(delegate { VolumeSetting.Game.Write(101); }));
        Is("spare with 2 bars is charging", true, new Status { SpareInCharger = true, Spare = 2 }.SpareCharging); Is("full spare is not", false, new Status { SpareInCharger = true, Spare = 4 }.SpareCharging); Is("empty slot is not", false, new Status().SpareCharging);
    }

    static int Live(string[] a)
    {
        if (a[0] == "verify") { string p = Updates.Verify(a[1], a[2]); Console.WriteLine(p ?? "GENUINE"); return p == null ? 0 : 1; }
        if (a[0] == "dts-sound") return DtsSound();
        if (a[0] == "mic")
        {
            string end = "still running"; float top = 0; var m = new MicPreview(); m.Ended += delegate(string e) { end = e ?? "stopped normally"; };
            m.Start(SoundDevices.Microphone(), SoundDevices.ChatOutput());
            for (int i = 0; i < 30; i++) { System.Threading.Thread.Sleep(100); top = Math.Max(top, m.Level); }
            int n = m.BuffersPlayed; m.Dispose(); System.Threading.Thread.Sleep(100);
            Console.WriteLine(n + " buffers of 10 ms played in 3 s, highest level " + (20 * Math.Log10(Math.Max(top, 1e-5))).ToString("0") + " dB, " + end); return n > 250 ? 0 : 1;
        }
        if (a[0] == "dts") { Console.WriteLine("game " + SoundDevices.GameOutput() + "\nchat " + SoundDevices.ChatOutput() + "\nmic  " + SoundDevices.Microphone() + "\ninstalled " + Dts.Installed); if (Dts.Installed) foreach (var x in Dts.Read()) Console.WriteLine(x.Key.Key + "=" + x.Value); return 0; }
        if (a[0] == "drivers")
        {
            var d = Updates.AudioDriver(); Console.WriteLine(d == null ? "no driver" : d.Provider + " " + d.Version + " " + d.Date);
            var l = Updates.PendingDrivers(); Console.WriteLine("pending headset drivers: " + l.Count); return 0;
        }
        if (a[0] == "receive")
        {
            string to = Path.Combine(Path.GetTempPath(), "ArctisSlim-test-" + System.Diagnostics.Process.GetCurrentProcess().Id + ".bin"); int calls = 0, end = 0;
            try
            {
                using (var rs = System.Net.WebRequest.Create(new Uri(a[1])).GetResponse()) Updates.Receive(rs, to, delegate(int p) { calls++; end = p; });
                Console.WriteLine("received " + new FileInfo(to).Length + " bytes, " + calls + " progress steps, last " + end + " %");
                try { Updates.Accept(to, a[2]); Console.WriteLine("ACCEPTED"); return 0; }
                catch (InvalidDataException e) { Console.WriteLine("REFUSED: " + e.Message + " File removed: " + !File.Exists(to)); return 1; }
            }
            finally { File.Delete(to); }
        }
        var r = Updates.CheckRelease(a[1] == "none" ? null : a[1]);
        Console.WriteLine(r == null ? "no newer release" : r.Version + " " + r.Url);
        return 0;
    }

    static void Measure(string what, double hz, bool both)
    {
        System.Threading.Thread.Sleep(400); var r = Loopback.Tone(SoundDevices.GameOutput(), hz, both, 0.02, 1800);
        Console.WriteLine("{0,-34} {1,5} Hz  left {2,7} dB  right {3,7} dB", what, hz, r[0], r[1]);
    }

    static int DtsSound()
    {
        var old = Dts.Read();
        try
        {
            DtsSetting.Power.Write(0); Measure("off", 1000, false); Measure("off", 60, true);
            DtsSetting.Bass.Write(0); DtsSetting.Dialogue.Write(0); DtsSetting.Stereo.Write(3); DtsSetting.Power.Write(1); Measure("on, stereo default", 1000, false); Measure("on, bass 0", 60, true);
            DtsSetting.Stereo.Write(1); Measure("on, stereo small room", 1000, false);
            DtsSetting.Stereo.Write(2); Measure("on, stereo large room", 1000, false);
            DtsSetting.Stereo.Write(3); DtsSetting.Bass.Write(80); Measure("on, bass 80", 60, true);
        }
        finally { foreach (var x in old) if (x.Key != DtsSetting.Power) x.Key.Write(x.Value); DtsSetting.Power.Write(old[DtsSetting.Power]); }
        bool same = true; foreach (var x in Dts.Read()) same &= old[x.Key] == x.Value; Console.WriteLine("settings restored: " + same); return same ? 0 : 1;
    }
}