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
    /// In the background the headset is not polled and no window exists.
    /// </summary>
    sealed class Shell : ApplicationContext
    {
        sealed class Notice { public string Key, Title, Text; public Action Do; }

        readonly Control ui = new Control();
        readonly Timer timer = new Timer { Interval = 5 * 60000 };
        readonly List<Notice> notices = new List<Notice>(); readonly Queue<Notice> balloons = new Queue<Notice>();
        NotifyIcon tray; MainForm window; Notice shown;
        DateTime due = DateTime.UtcNow.AddMinutes(4);   // leaves the start of Windows alone
        bool checking, relaunch, leaving;

        public Shell(bool hidden, WaitHandle showRequest)
        {
            IntPtr force = ui.Handle;   // work from other threads is passed through this handle
            ThreadPool.RegisterWaitForSingleObject(showRequest, delegate { OnUi(ShowWindow); }, null, Timeout.Infinite, false);
            timer.Tick += delegate { if (DateTime.UtcNow >= due && !Moment.Busy) Check(false); };
            Options.Migrate(); Options.RefreshStart(); GgPackage.Tidy(); ApplyBackground();
            if (!hidden) ShowWindow();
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
            Options.Background = on; ApplyBackground();
            if (on) Balloon(new Notice { Key = "hello", Title = "Arctis Slim keeps running", Text = "It stays here when you close the window. Right-click the icon for updates or to quit.", Do = ShowWindow });
        }

        void ApplyBackground()
        {
            bool on = Options.Background; timer.Enabled = on;
            if (on == (tray != null)) return;
            if (!on) { tray.Visible = false; tray.Dispose(); tray = null; return; }
            tray = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(AppUpdate.ExePath), Text = "Arctis Slim", ContextMenuStrip = new ContextMenuStrip(), Visible = true };
            tray.MouseClick += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowWindow(); };
            tray.ContextMenuStrip.Opening += delegate { FillMenu(); }; FillMenu();
            tray.BalloonTipClicked += delegate { var n = shown; shown = null; if (n != null) Do(n); NextBalloon(); };
            tray.BalloonTipClosed += delegate { shown = null; NextBalloon(); };
        }

        void FillMenu()
        {
            var m = tray.ContextMenuStrip.Items; m.Clear();
            m.Add("Open Arctis Slim", null, delegate { ShowWindow(); });
            var names = Profiles.Names();
            if (names.Length > 0)
            {
                var sub = new ToolStripMenuItem("Profile"); string on = Profiles.Active; m.Add(sub);
                foreach (string x in names) { string n = x; sub.DropDownItems.Add(new ToolStripMenuItem(n.Replace("&", "&&"), null, delegate { UseProfile(n); }) { Checked = n == on }); }
            }
            foreach (var x in notices) { var n = x; m.Add(n.Title + "…", null, delegate { Do(n); }); }
            m.Add(checking ? "Checking for updates…" : "Check for updates now", null, delegate { Check(true); }).Enabled = !checking;
            m.Add(new ToolStripSeparator()); m.Add("Quit", null, delegate { Exit(); });
        }

        void UseProfile(string name)
        {
            if (window != null) { ShowWindow(); window.UseProfile(name); return; }
            new Thread(delegate()
            {
                string problem; try { problem = Profiles.Apply(name); } catch (Exception e) { problem = e.Message; }
                if (problem != null) OnUi(delegate { Balloon(new Notice { Title = "Profile \"" + name + "\"", Text = problem, Do = ShowWindow }); });
            }) { IsBackground = true }.Start();
        }

        void Do(Notice n) { try { n.Do(); } catch (Exception e) { Balloon(new Notice { Title = "That did not work", Text = e.Message, Do = ShowWindow }); } }

        void Balloon(Notice n) { balloons.Enqueue(n); if (shown == null) NextBalloon(); }
        void NextBalloon()
        {
            if (tray == null || balloons.Count == 0) return;
            shown = balloons.Dequeue(); tray.ShowBalloonTip(10000, shown.Title, shown.Text, ToolTipIcon.None);
        }

        /// <summary>Ends the program, background mode included.</summary>
        public void Exit() { leaving = true; if (window != null) window.Close(); Quit(); }
        void Quit() { GgPackage.Tidy(); timer.Stop(); if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; } ExitThread(); }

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
                    checking = false; due = DateTime.UtcNow.AddHours(problem == null ? 24 : 1);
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
                found.Add(new Notice { Key = "gg" + r.Version, Title = "Install GG " + r.Version, Text = "The package with the headset firmware is downloaded and verified. Click to install it.", Do = delegate { GgPackage.Install(file, delegate { OnUi(delegate { Check(true); }); }); } });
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
                    if (GgPackage.Ours) found.Add(new Notice { Key = "remove" + gg, Title = "Remove GG", Text = "The firmware is up to date. GG was only added for it. Click to remove it.", Do = delegate { new Thread(delegate() { try { GgPackage.Remove(); } catch (Exception e) { OnUi(delegate { Balloon(new Notice { Title = "GG was not removed", Text = e.Message, Do = ShowWindow }); }); } OnUi(delegate { Check(true); }); }) { IsBackground = true }.Start(); } });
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
