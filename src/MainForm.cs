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
    sealed class MainForm : Form
    {
        readonly Dictionary<Adjustable, Input> inputs = new Dictionary<Adjustable, Input>();
        readonly Dictionary<Adjustable, int> pending = new Dictionary<Adjustable, int>();   // newest unsent value per setting; also the lock
        readonly Timer poll = new Timer { Interval = 15000 }, meterTimer = new Timer { Interval = 50 };
        MicPreview mic; Toggle listen; Meter meter; Label micNote, dtsNote;
        Label state, footer, firmware, firmwareNote, driver, driverNote;
        Label app; FlatButton appButton;
        FlatButton firmwareButton, driverButton;
        Action firmwareAction, driverAction, appAction;
        Status last = new Status();
        bool sending, reading, unsaved, haveFirmware;

        static int S(int v) { return Theme.S(v); }

        public MainForm()
        {
            using (var g = CreateGraphics()) Theme.Scale = g.DpiX / 96f;
            Text = "Arctis Slim"; Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            BackColor = Theme.Back; ForeColor = Theme.Text; Font = Theme.Body; AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(S(1098), S(560)); DoubleBuffered = true;
            Build();
            // Nothing runs unless the window is in front: no polling behind a game.
            Activated += delegate { Reload(); poll.Start(); };
            Deactivate += delegate { poll.Stop(); };
            poll.Tick += delegate { Reload(); };
            Resize += delegate { if (WindowState == FormWindowState.Minimized) StopListening(); };
            Shown += delegate { CheckApp(true); };
            meterTimer.Tick += delegate { if (mic != null) meter.Show(mic.Level); };
        }

        // ---- layout ------------------------------------------------------------------------------------

        void Build()
        {
            Controls.Add(MakeLabel("Arctis Pro Wireless", Theme.Title, Theme.Text, 20, 14, 420, 30));
            state = MakeLabel("Looking for the base station…", Theme.Body, Theme.Muted, 21, 46, 700, 20); Controls.Add(state);

            app = MakeLabel("", Theme.Small, Theme.Muted, 736, 27, 236, 36); app.TextAlign = ContentAlignment.TopRight;
            appButton = MakeButton("Check", 986, 20); appButton.Click += delegate { appAction(); };
            Controls.AddRange(new Control[] { app, appButton });

            var c = AddCard("Headset", 20, 80, 342, 200); int y = 42;
            AddWide(c, ref y, "Auto-off: switch headset off after (minutes)", Setting.AutoOff, new Segments(new[] { "Never", "10", "20", "30", "60", "90" }, new[] { 0, 1, 2, 3, 6, 9 }));
            AddWide(c, ref y, "Equalizer", Setting.Equalizer, new Picker(new[] { "Balanced", "Immersion", "Performance", "Entertainment", "Music", "Voice", "Profile 1 (custom)" }));
            AddToggle(c, ref y, "Volume limiter", Setting.Limiter);

            c = AddCard("Microphone", 20, 292, 342, 216); y = 42;
            AddSlider(c, ref y, "Sidetone", Setting.Sidetone, 1, delegate(int v) { return v == 0 ? "Off" : v + " / 9"; });
            AddSlider(c, ref y, "Mute light", Setting.MuteLight, 1, Tenths);
            c.Controls.Add(MakeLabel("Live preview: hear your microphone", Theme.Small, Theme.Text, 16, y + 4, 260, 18));
            listen = new Toggle { Location = new Point(S(288), S(y)), Value = 0, AccessibleName = "Live microphone preview" }; listen.Changed += delegate(int v) { if (v == 1) StartListening(); else StopListening(); };
            meter = new Meter { Location = new Point(S(16), S(y + 32)), Size = new Size(S(310), S(6)) };
            micNote = MakeLabel("", Theme.Small, Theme.Muted, 16, y + 42, 310, 18);
            c.Controls.AddRange(new Control[] { listen, meter, micNote });

            c = AddCard("DTS Headphone:X (Game output)", 378, 80, 342, 300); y = 42;
            dtsNote = MakeLabel("", Theme.Small, Theme.Muted, 16, y + 34, 310, 34); dtsNote.Visible = false; c.Controls.Add(dtsNote);
            AddToggle(c, ref y, "7.1 surround and sound effects", DtsSetting.Power);
            AddWide(c, ref y, "Surround profile", DtsSetting.Surround, new Segments(new[] { "Game", "Cinema", "Studio" }, new[] { 1, 2, 0 }));
            AddWide(c, ref y, "Stereo profile", DtsSetting.Stereo, new Segments(new[] { "Default", "Small room", "Large room" }, new[] { 3, 1, 2 }));
            AddSlider(c, ref y, "Bass enhancement", DtsSetting.Bass, 5, delegate(int v) { return v == 0 ? "Off" : v * 100 / 80 + " %"; });
            AddSlider(c, ref y, "Dialogue enhancement", DtsSetting.Dialogue, 5, delegate(int v) { return v == 0 ? "Off" : v * 100 / 75 + " %"; });

            c = AddCard("Bluetooth", 378, 392, 342, 116); y = 42;
            AddToggle(c, ref y, "Turn on with the headset", Setting.BtAutoStart);
            AddToggle(c, ref y, "Mute game audio during calls", Setting.BtMuteGame);

            c = AddCard("Base station", 736, 80, 342, 206); y = 42;
            AddSlider(c, ref y, "Screen brightness", Setting.Brightness, 1, Tenths);
            AddSlider(c, ref y, "Screen idle after", Setting.Timeout, 3, delegate(int v) { return v < 6 ? v * 10 + " s" : (v / 6) + " min" + (v % 6 == 0 ? "" : " " + v % 6 * 10 + " s"); });
            AddWide(c, ref y, "When idle", Setting.IdleMode, new Segments(new[] { "Dim", "Screen off", "Screensaver" }, new[] { 0, 1, 2 }));

            c = AddCard("Updates", 736, 298, 342, 210);
            firmware = MakeLabel("Firmware", Theme.Small, Theme.Text, 16, 42, 206, 32); firmwareNote = MakeLabel("", Theme.Small, Theme.Muted, 16, 76, 310, 34);
            driver = MakeLabel("Audio driver", Theme.Small, Theme.Text, 16, 122, 206, 32); driverNote = MakeLabel("", Theme.Small, Theme.Muted, 16, 156, 310, 34);
            firmwareButton = MakeButton("Check", 234, 42); driverButton = MakeButton("Check", 234, 122);
            firmwareAction = CheckFirmware; driverAction = CheckDrivers;
            firmwareButton.Click += delegate { firmwareAction(); }; driverButton.Click += delegate { driverAction(); };
            c.Controls.AddRange(new Control[] { firmware, firmwareNote, driver, driverNote, firmwareButton, driverButton });
            var d = Updates.AudioDriver();
            driver.Text = d == null ? "Audio driver not found" : "Audio driver: " + d.Provider + "\n" + d.Version + " (" + d.Date + ")";

            footer = MakeLabel("", Theme.Small, Theme.Muted, 21, 520, 700, 32); Controls.Add(footer);
        }

        static string Tenths(int v) { return v == 0 ? "Off" : v * 10 + " %"; }

        static Label MakeLabel(string text, Font f, Color c, int x, int y, int w, int h)
        {
            return new Label { Text = text, Font = f, ForeColor = c, BackColor = Color.Transparent, Location = new Point(S(x), S(y)), Size = new Size(S(w), S(h)), UseMnemonic = false };
        }
        static FlatButton MakeButton(string text, int x, int y) { return new FlatButton(text) { Location = new Point(S(x), S(y)), Size = new Size(S(92), S(28)) }; }
        Card AddCard(string title, int x, int y, int w, int h) { var c = new Card(title) { Location = new Point(S(x), S(y)), Size = new Size(S(w), S(h)) }; Controls.Add(c); return c; }

        void Bind(Control card, Adjustable s, Input i, string name)
        {
            i.AccessibleName = name; i.Enabled = false; inputs[s] = i; card.Controls.Add(i);
            i.Changed += delegate(int v) { Queue(s, v); };
        }
        void AddSlider(Control card, ref int y, string name, Adjustable s, int step, Func<int, string> show)
        {
            card.Controls.Add(MakeLabel(name, Theme.Small, Theme.Muted, 16, y, 200, 18));
            var val = MakeLabel("", Theme.Small, Theme.Text, 216, y, 110, 18); val.TextAlign = ContentAlignment.TopRight; card.Controls.Add(val);
            var sl = new Slider(s.Min, s.Max, step) { Location = new Point(S(12), S(y + 19)), Width = S(318) };
            sl.Paint += delegate { string t = sl.Value < 0 ? "" : show(sl.Value); if (val.Text != t) val.Text = t; };
            Bind(card, s, sl, name); y += 48;
        }
        void AddWide(Control card, ref int y, string name, Adjustable s, Input i)
        {
            card.Controls.Add(MakeLabel(name, Theme.Small, Theme.Muted, 16, y, 300, 18));
            i.Location = new Point(S(16), S(y + 20)); i.Width = S(310); Bind(card, s, i, name); y += 58;
        }
        void AddToggle(Control card, ref int y, string name, Adjustable s)
        {
            card.Controls.Add(MakeLabel(name, Theme.Small, Theme.Text, 16, y + 4, 260, 18));
            Bind(card, s, new Toggle { Location = new Point(S(288), S(y)) }, name); y += 32;
        }

        // ---- headset -----------------------------------------------------------------------------------

        void Background(ThreadStart work) { new Thread(work) { IsBackground = true }.Start(); }
        void OnUi(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (InvalidOperationException) { } }

        void Reload()
        {
            if (reading) return;
            reading = true; bool fw = !haveFirmware;
            Background(delegate
            {
                Status s; string error = null;
                try { s = Headset.ReadStatus(fw); } catch (Exception e) { s = new Status(); error = e.Message; }
                Dictionary<DtsSetting, int> d = null; string dtsError = null;
                try { d = Dts.Read(); } catch (Exception e) { dtsError = e.Message; }
                bool gg = Process.GetProcessesByName("SteelSeriesEngine").Length > 0;
                OnUi(delegate { reading = false; Show(s, gg, error); ShowDts(d, dtsError); });
            });
        }

        void Show(Status s, bool gg, string error)
        {
            if (s.StationFirmware == null) { s.StationFirmware = last.StationFirmware; s.RadioFirmware = last.RadioFirmware; s.HeadsetFirmware = last.HeadsetFirmware; }
            last = s; haveFirmware = s.StationFirmware != null && s.HeadsetFirmware != null;
            state.Text = error != null ? "Could not read the base station: " + error
                : !s.StationFound ? "Base station not found. Check its USB cable."
                : (s.HeadsetOn ? "Headset on" + (s.Battery < 0 ? "" : "  ·  battery " + s.Battery + " of 4 bars") : "Headset off")
                    + "  ·  " + (s.SpareInCharger ? "spare battery in charger" : "charger slot empty");
            state.ForeColor = s.StationFound ? Theme.Muted : Theme.Accent;
            lock (pending)
                foreach (var x in Setting.All)
                {
                    inputs[x].Enabled = s.Settings != null;
                    if (!sending && !pending.ContainsKey(x)) inputs[x].Value = s.Get(x);
                }
            if (s.StationFirmware != null) firmware.Text = "Station firmware " + s.StationFirmware + "\nHeadset firmware " + (s.HeadsetFirmware ?? "unknown (headset off?)");
            footer.Text = gg ? "SteelSeries GG is running and can overwrite these settings. Quit it and turn off its autostart to use only this app." : "Settings are stored in the base station, DTS settings in Windows. You can close this window.";
        }

        void ShowDts(Dictionary<DtsSetting, int> d, string error)
        {
            dtsNote.Visible = d == null;
            if (d == null) dtsNote.Text = error != null ? "DTS did not answer: " + error : !Dts.Installed ? "The DTS driver is not installed. It comes with SteelSeries GG." : "The headset's Game output was not found.";
            lock (pending)
                foreach (var x in DtsSetting.All)
                {
                    if (d == null || !sending && !pending.ContainsKey(x)) inputs[x].Value = d == null ? -1 : d[x];
                    if (d == null) inputs[x].Enabled = false;
                }
            if (d != null) DtsEnabled();
            foreach (Control c in dtsNote.Parent.Controls) if (c.Top > S(70) && c != dtsNote) c.Visible = d != null;
        }

        // The profiles only matter while DTS is on, as in GG.
        void DtsEnabled() { foreach (var x in DtsSetting.All) inputs[x].Enabled = x == DtsSetting.Power || inputs[DtsSetting.Power].Value == 1; }

        void StartListening()
        {
            StopListening(); listen.Value = 1; micNote.Text = "Stops when you minimize or close the window.";
            var m = new MicPreview(); mic = m;
            m.Ended += delegate(string problem) { if (problem != null) OnUi(delegate { if (mic == m) { StopListening(); micNote.Text = problem; } }); };
            m.Start(SoundDevices.Microphone(), SoundDevices.ChatOutput()); meterTimer.Start();
        }

        void StopListening()
        {
            meterTimer.Stop(); if (mic != null) { mic.Dispose(); mic = null; }
            listen.Value = 0; meter.Show(0); micNote.Text = "";
        }

        void Queue(Adjustable s, int value)
        {
            if (s == DtsSetting.Power) DtsEnabled();
            lock (pending) { pending[s] = value; if (sending) return; sending = true; }
            Background(SendPending);
        }

        bool HasPending() { lock (pending) return pending.Count > 0; }

        void SendPending()
        {
            string problem = null;
            while (true)
            {
                Adjustable s = null; int v = 0;
                lock (pending)
                {
                    foreach (var p in pending) { s = p.Key; v = p.Value; break; }
                    if (s != null) pending.Remove(s);
                }
                try
                {
                    if (s != null)
                    {
                        bool station = s is Setting; if (station) unsaved = true;
                        if (s.Write(v) != v) problem = (station ? "The base station" : "DTS") + " did not confirm the last change.";
                        continue;
                    }
                    // Wait for a pause before saving, so dragging a slider causes one save and not ten.
                    for (int i = 0; i < 6 && !HasPending(); i++) Thread.Sleep(100);
                    if (HasPending()) continue;
                    if (unsaved) { if (Headset.Save()) unsaved = false; else problem = "The change could not be saved in the base station."; }
                }
                catch (Exception e) { problem = "The last change failed: " + e.Message; }
                lock (pending) { if (pending.Count > 0) continue; sending = false; break; }
            }
            OnUi(delegate { if (problem != null) { footer.Text = problem; Reload(); } });
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e); StopListening();
            // Finish a change made right before closing, for at most two seconds.
            for (int i = 0; i < 40; i++) { lock (pending) if (!sending) break; Thread.Sleep(50); }
        }

        // ---- this app ----------------------------------------------------------------------------------

        void OfferApp(string text, string button, Action next) { app.Text = text; appButton.Text = button; appAction = next; appButton.Enabled = true; }
        void BusyApp(string text) { app.Text = text; appButton.Enabled = false; }

        // Runs once when the window opens. Being offline is no reason to bother anyone, so only a click reports errors.
        void CheckApp(bool quiet)
        {
            string me = "Arctis Slim " + AppUpdate.Text(AppUpdate.Current); BusyApp(me);
            Background(delegate
            {
                AppRelease r = null; string problem = null;
                try { r = AppUpdate.Check(AppUpdate.Current); } catch (Exception e) { problem = e.Message; }
                OnUi(delegate
                {
                    if (r != null) OfferApp("Version " + AppUpdate.Text(r.Version) + " is available\n(you have " + AppUpdate.Text(AppUpdate.Current) + ")", "Update", delegate { UpdateApp(r); });
                    else if (!AppUpdate.Installed) OfferApp(me + "\nis not installed yet", "Install", InstallApp);
                    else OfferApp(quiet ? me : problem != null ? "Check failed: " + problem : me + "\nis the newest version", "Check", delegate { CheckApp(false); });
                });
            });
        }

        void UpdateApp(AppRelease r)
        {
            BusyApp("Downloading…");
            Background(delegate
            {
                try
                {
                    string exe = AppUpdate.ExePath, file = AppUpdate.Download(r, exe, delegate(int p) { OnUi(delegate { app.Text = "Downloading… " + p + " %"; }); });
                    AppUpdate.Replace(exe, file, AppUpdate.Start); OnUi(Close);
                }
                catch (Exception e) { OnUi(delegate { OfferApp("Update failed: " + e.Message, "Try again", delegate { UpdateApp(r); }); }); }
            });
        }

        void InstallApp()
        {
            try
            {
                AppUpdate.Start(AppUpdate.Install(AppUpdate.ExePath, AppUpdate.InstallFolder,
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)));
                Close();
            }
            catch (Exception e) { OfferApp("Install failed: " + e.Message, "Try again", InstallApp); }
        }

        // ---- updates -----------------------------------------------------------------------------------

        void Busy(FlatButton b, Label note, string text) { b.Enabled = false; note.Text = text; }
        void Offer(FlatButton b, Label note, string text, string button, Action next, bool isFirmware)
        {
            note.Text = text; b.Text = button; b.Enabled = true;
            if (isFirmware) firmwareAction = next; else driverAction = next;
        }

        void CheckFirmware()
        {
            Busy(firmwareButton, firmwareNote, "Checking…");
            Background(delegate
            {
                try
                {
                    string gg = Updates.InstalledGG(); var have = Updates.BundledFirmware(); var r = Updates.CheckRelease(gg);
                    OnUi(delegate { ShowFirmware(gg, have, r); });
                }
                catch (Exception e) { OnUi(delegate { Offer(firmwareButton, firmwareNote, "Check failed: " + e.Message, "Try again", CheckFirmware, true); }); }
            });
        }

        void ShowFirmware(string gg, string[] have, Release r)
        {
            if (r != null)
                Offer(firmwareButton, firmwareNote, "GG " + r.Version + " is available" + (gg == null ? "." : " (you have " + gg + ").") + " Firmware ships inside it.", "Download", delegate { DownloadRelease(r); }, true);
            else if (have == null)
                Offer(firmwareButton, firmwareNote, "GG " + gg + " is the newest, but its firmware files were not found.", "Check", CheckFirmware, true);
            else if (last.StationFirmware == null || last.HeadsetFirmware == null)
                Offer(firmwareButton, firmwareNote, "Turn the headset on to compare versions.", "Check", CheckFirmware, true);
            else if (have[0] == last.StationFirmware && have[1] == last.HeadsetFirmware)
                Offer(firmwareButton, firmwareNote, "Up to date with GG " + gg + ", the newest release.", "Check", CheckFirmware, true);
            else
                Offer(firmwareButton, firmwareNote, "GG has station " + have[0] + ", headset " + have[1] + ". GG does the flashing.", "Open GG", OpenGG, true);
        }

        void DownloadRelease(Release r)
        {
            Busy(firmwareButton, firmwareNote, "Downloading…");
            Background(delegate
            {
                try
                {
                    string file = Updates.Download(r, delegate(int p) { OnUi(delegate { firmwareNote.Text = p < 100 ? "Downloading… " + p + " %" : "Checking the signature…"; }); });
                    OnUi(delegate { Offer(firmwareButton, firmwareNote, "Checksum and publisher signature are valid.", "Install GG", delegate { Launch(file); }, true); });
                }
                catch (Exception e) { OnUi(delegate { Offer(firmwareButton, firmwareNote, "Download failed: " + e.Message, "Try again", delegate { DownloadRelease(r); }, true); }); }
            });
        }

        void Launch(string file)
        {
            try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); Offer(firmwareButton, firmwareNote, "When the installer is done, check again.", "Check", CheckFirmware, true); }
            catch (Exception e) { firmwareNote.Text = "Could not start the installer: " + e.Message; }
        }
        void OpenGG() { Launch(Path.Combine(Updates.GGFolder, "SteelSeriesGG.exe")); firmwareNote.Text = "Follow the update prompt in GG. Keep both USB cables in."; }

        void CheckDrivers()
        {
            Busy(driverButton, driverNote, "Asking Windows Update…");
            Background(delegate
            {
                try
                {
                    var found = Updates.PendingDrivers();
                    OnUi(delegate
                    {
                        if (found.Count == 0) Offer(driverButton, driverNote, "Windows Update has no newer headset driver.", "Check", CheckDrivers, false);
                        else Offer(driverButton, driverNote, found[0], "Install", delegate { Process.Start("ms-settings:windowsupdate-optionalupdates"); driverAction = CheckDrivers; driverButton.Text = "Check"; }, false);
                    });
                }
                catch (Exception e) { OnUi(delegate { Offer(driverButton, driverNote, "Check failed: " + e.Message, "Try again", CheckDrivers, false); }); }
            });
        }
    }
}
