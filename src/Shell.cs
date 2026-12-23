using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace ArctisSlim
{
    /// <summary>
    /// Owns the window and, if switched on, the background mode: a tray icon and one update check a day.
    /// In the background no window exists. If the battery warning is on, the battery is read every five minutes. Windows reports when a game comes to the front.
    /// </summary>
    sealed class Shell : ApplicationContext
    {
        sealed class Notice { public string Key, Title, Text; public Action Do; }

        readonly Control ui = new Control();
        readonly Timer timer = new Timer { Interval = 5 * 60000 };
        readonly List<Notice> notices = new List<Notice>(); readonly Queue<Notice> balloons = new Queue<Notice>();
        NotifyIcon tray; MainForm window; Notice shown;
        DateTime due = DateTime.UtcNow.AddMinutes(4);   // the window checks by itself, and a version that was just installed should not look again at once
        int early = 3;   // right after the start the network may not be ready yet, so the first failures are repeated soon
        bool checking, relaunch, leaving, reading; DateTime shownAt, readAt;
        Status battery = new Status(); BatteryWarning warning = new BatteryWarning();
        readonly GameFollower games; GameWatch watch; string target; bool targetStore, switching;

        public Shell(bool hidden, bool updated, WaitHandle showRequest, WaitHandle quitRequest)
        {
            IntPtr force = ui.Handle;   // work from other threads is passed through this handle
            ThreadPool.RegisterWaitForSingleObject(showRequest, delegate { OnUi(ShowWindow); }, null, Timeout.Infinite, false);
            ThreadPool.RegisterWaitForSingleObject(quitRequest, delegate { OnUi(Exit); }, null, Timeout.Infinite, true);
            games = new GameFollower(Games.ProfileFor, delegate { return target ?? Profiles.Active; }, Switch);
            // The last session ended in the middle of a game: go back first. If the game still runs, it switches again when it comes to the front.
            var left = Options.GameReturn; Options.GameReturn = null; if (left != null && Games.Same(Profiles.Active, left[1]) && !Games.Same(left[0], left[1])) Switch(left[0], true);
            games.Remember = delegate(string before, string playing) { Options.GameReturn = before == null || playing == null ? null : new[] { before, playing }; };
            timer.Tick += delegate { if (Options.BatteryWarning) ReadBattery(); if (DateTime.UtcNow >= due && !Moment.Busy) Check(false); };
            Options.Migrate(); Options.RefreshStart(); GgPackage.Tidy(); ApplyBackground(); FollowGames();
            if (AppUpdate.Installed) Setup.Register(AppUpdate.ExePath);
            if (!hidden) ShowWindow();
            else if (!updated) { due = DateTime.UtcNow; if (!Moment.Busy) Check(false); }   // started with Windows: no waiting
        }

        void OnUi(Action a) { try { if (!ui.IsDisposed) ui.BeginInvoke(a); } catch (InvalidOperationException) { } }

        // ---- window and tray ---------------------------------------------------------------------------

        public void ShowWindow()
        {
            if (window == null)
            {
                window = new MainForm(this);
                window.FormClosed += delegate
                {
                    window = null;
                    if (leaving) return;
                    if (!Options.Background) Quit(); else if (relaunch) Relaunch(); else GC.Collect();
                };
                window.Show();
            }
            if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
            window.Activate();
        }

        public void SetBackground(bool on)
        {
            Options.Background = on; if (on) Options.AllowStart(); ApplyBackground();
            if (on) Balloon(new Notice { Key = "hello", Title = "Arctis Slim keeps running", Text = "It stays here when you close the window and starts with Windows. Right-click the icon for profiles, updates or to quit.", Do = ShowWindow });
        }

        void ApplyBackground()
        {
            bool on = Options.Background; timer.Enabled = on;
            if (on == (tray != null)) return;
            if (!on) { tray.Visible = false; tray.Dispose(); tray = null; return; }
            tray = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(AppUpdate.ExePath), Text = "Arctis Slim", ContextMenuStrip = new ContextMenuStrip(), Visible = true };
            tray.MouseMove += delegate { if ((DateTime.UtcNow - readAt).TotalSeconds > 30) ReadBattery(); };
            tray.MouseClick += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowWindow(); };
            tray.ContextMenuStrip.Opening += delegate { FillMenu(); }; FillMenu();
            tray.BalloonTipClicked += delegate { var n = shown; shown = null; if (n != null) Do(n); NextBalloon(); };
            tray.BalloonTipClosed += delegate { shown = null; NextBalloon(); };
            ReadBattery();
        }

        // ---- battery -----------------------------------------------------------------------------------

        void ReadBattery()
        {
            if (reading || tray == null) return; reading = true; readAt = DateTime.UtcNow;
            new Thread(delegate()
            {
                Status s; try { s = Headset.ReadBattery(); } catch (Exception) { s = null; }   // unplugged at this very moment
                OnUi(delegate { reading = false; if (s != null) ShowBattery(s); });
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
        }

        void ShowBattery(Status s)
        {
            battery = s; if (tray == null) return;
            tray.Text = "Arctis Slim\n" + BatteryWarning.Line(s);
            string text = Options.BatteryWarning ? warning.Next(s) : null; if (text == null) return;
            if (Moment.Busy) System.Media.SystemSounds.Exclamation.Play();   // Windows holds messages back during a full-screen game, but not sounds
            Balloon(new Notice { Key = "battery", Title = "The headset battery is low", Text = text, Do = ShowWindow });
        }

        /// <summary>Switches the warning on or off, from the window or from the icon's menu.</summary>
        public void SetBatteryWarning(bool on)
        {
            Options.BatteryWarning = on; warning = new BatteryWarning(); if (on) ReadBattery();
            if (window != null) window.ShowBatteryWarning();
        }

        // ---- games -------------------------------------------------------------------------------------

        /// <summary>Starts or stops watching for games, depending on whether any has a profile.</summary>
        public void FollowGames()
        {
            bool any = Games.Any; if (any == (watch != null)) return;
            if (any) watch = new GameWatch(games, OnUi); else { watch.Dispose(); watch = null; }
        }

        // One switch at a time. If another profile is wanted meanwhile, it follows.
        void Switch(string name, bool store)
        {
            target = name; targetStore = store; if (!switching) SwitchNext();
        }
        void SwitchNext()
        {
            string name = target; bool store = targetStore; switching = true;
            new Thread(delegate()
            {
                string problem; try { problem = Profiles.Apply(name, store); } catch (Exception e) { problem = e.Message; }
                OnUi(delegate
                {
                    if (target != name) { SwitchNext(); return; }
                    target = null; switching = false; if (window != null) window.Reload(true);
                    if (problem != null) Balloon(new Notice { Title = "Profile \"" + name + "\"", Text = problem, Do = ShowWindow });
                });
            }) { IsBackground = true }.Start();
        }

        void FillMenu()
        {
            var m = tray.ContextMenuStrip.Items; m.Clear();
            m.Add("Open Arctis Slim", null, delegate { ShowWindow(); });
            m.Add(BatteryWarning.Line(battery)).Enabled = false;
            var names = Profiles.Names();
            if (names.Length > 0)
            {
                var sub = new ToolStripMenuItem("Profile"); string on = Profiles.Active; m.Add(sub);
                foreach (string x in names) { string n = x; sub.DropDownItems.Add(new ToolStripMenuItem(n.Replace("&", "&&"), null, delegate { Switch(n, true); }) { Checked = n == on }); }
            }
            foreach (var x in notices) { var n = x; m.Add(n.Title + "…", null, delegate { Do(n); }); }
            m.Add(checking ? "Checking for updates…" : "Check for updates now", null, delegate { Check(true); }).Enabled = !checking;
            m.Add(new ToolStripMenuItem("Warn when the battery is low", null, delegate { SetBatteryWarning(!Options.BatteryWarning); }) { Checked = Options.BatteryWarning });
            m.Add(new ToolStripSeparator()); m.Add("Quit", null, delegate { Exit(); });
        }

        void Do(Notice n) { try { n.Do(); } catch (Exception e) { Balloon(new Notice { Title = "That did not work", Text = e.Message, Do = ShowWindow }); } }

        void Balloon(Notice n) { balloons.Enqueue(n); if (shown == null || (DateTime.UtcNow - shownAt).TotalMinutes > 1) NextBalloon(); }   // Windows does not always report that one has closed
        void NextBalloon()
        {
            if (tray == null || balloons.Count == 0) return;
            shown = balloons.Dequeue(); shownAt = DateTime.UtcNow; tray.ShowBalloonTip(10000, shown.Title, shown.Text, ToolTipIcon.None);
        }

        /// <summary>Ends the program, background mode included.</summary>
        public void Exit() { leaving = true; if (window != null) window.Close(); if (window != null) { leaving = false; ShowWindow(); return; } Quit(); }   // the window stays while something is being installed
        void Quit() { GgPackage.Tidy(); timer.Stop(); if (watch != null) { watch.Dispose(); watch = null; } if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; } ExitThread(); }

        // ---- update of this app ------------------------------------------------------------------------

        /// <summary>Called once a new version is in place. It takes over as soon as no window is open.</summary>
        public void Swapped() { relaunch = true; if (window == null) Relaunch(); }

        void Relaunch()
        {
            relaunch = false;
            try { AppUpdate.Start(AppUpdate.ExePath, true); Quit(); }
            catch (Exception e) { AppUpdate.Undo(AppUpdate.ExePath); Balloon(new Notice { Title = "The update could not start", Text = "The old version stays in use. " + e.Message, Do = ShowWindow }); }
        }

        // ---- the daily check ---------------------------------------------------------------------------

        void Check(bool manual)
        {
            if (checking) return;
            checking = true;
            new Thread(delegate()
            {
                var found = new List<Notice>(); string problem = null; bool swapped = false;
                foreach (var step in new Action[] { delegate { swapped = CheckApp(found); }, delegate { CheckFirmware(found); }, delegate { if (manual || Options.AutoDriver) CheckDrivers(found); } })
                {
                    if (swapped) break;   // the new version does the rest
                    try { step(); } catch (Exception e) { problem = e.Message; }
                }
                OnUi(delegate
                {
                    checking = false; due = problem == null ? DateTime.UtcNow.AddHours(24) : early-- > 0 ? DateTime.UtcNow : DateTime.UtcNow.AddHours(1);
                    if (swapped) { Swapped(); return; }
                    foreach (var n in found) if (manual || !notices.Exists(delegate(Notice x) { return x.Key == n.Key; })) Balloon(n);
                    notices.Clear(); notices.AddRange(found);
                    if (manual && problem != null) Balloon(new Notice { Title = "The check is incomplete", Text = problem, Do = ShowWindow });
                    else if (manual && found.Count == 0) Balloon(new Notice { Title = "Everything is up to date", Text = "App, headset firmware and drivers", Do = ShowWindow });
                });
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
        }

        bool CheckApp(List<Notice> found)
        {
            if (AppUpdate.Ready) return false;
            var r = AppUpdate.Check(AppUpdate.Current); if (r == null) return false;
            if (Options.AutoApp) return AppUpdate.Apply(r, AppUpdate.ExePath, delegate { }, delegate { });
            found.Add(new Notice { Key = "app" + r.Version, Title = "Arctis Slim " + AppUpdate.Text(r.Version) + " is available", Text = "Click to open the app and update it.", Do = ShowWindow });
            return false;
        }

        void CheckFirmware(List<Notice> found)
        {
            string gg = Updates.InstalledGG();
            if (gg == null && Options.FirmwareFrom == null && !Options.AutoFirmware) return;   // firmware only comes with GG, and nobody asked to install that
            var r = Updates.NewRelease(gg);
            if (r != null && Options.AutoFirmware && !Moment.Metered)
            {
                string file = Updates.Download(r, delegate { });
                found.Add(new Notice { Key = "gg" + r.Version, Title = "Install GG " + r.Version, Text = "The package with the headset firmware is downloaded and verified. Click to install it.", Do = delegate { ShowWindow(); window.InstallGG(file); } });
            }
            else if (r != null)
                found.Add(new Notice { Key = "gg" + r.Version, Title = "GG " + r.Version + " is available", Text = "Headset firmware ships inside it. Click to open the app and download it.", Do = ShowWindow });
            else if (gg != null)
            {
                var have = Updates.BundledFirmware(); var s = Headset.ReadStatus(true);
                if (have == null || s.StationFirmware == null || s.HeadsetFirmware == null) return;
                if (have[0] == s.StationFirmware && have[1] == s.HeadsetFirmware)
                {
                    Options.FirmwareFrom = gg;
                    if (GgPackage.Ours) found.Add(new Notice { Key = "remove" + gg, Title = "Remove GG", Text = "The firmware is up to date. GG was only added for it. Click to remove it.", Do = delegate { ShowWindow(); window.RemoveGG(); } });
                }
                else
                    found.Add(new Notice { Key = "fw" + have[0] + have[1], Title = "Install headset firmware", Text = "Station " + have[0] + ", headset " + have[1] + ". Click to open GG, which installs it.", Do = delegate { Process.Start(new ProcessStartInfo(Path.Combine(Updates.GGFolder, "SteelSeriesGG.exe")) { UseShellExecute = true }); } });
            }
        }

        void CheckDrivers(List<Notice> found)
        {
            foreach (string d in Updates.PendingDrivers())
                found.Add(new Notice { Key = d, Title = "Install headset driver", Text = d + ". Click to open Windows Update.", Do = delegate { Process.Start("ms-settings:windowsupdate-optionalupdates"); } });
        }
    }
}
