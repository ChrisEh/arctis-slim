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
    sealed class MainForm : Frameless
    {
        readonly Dictionary<Adjustable, Input> inputs = new Dictionary<Adjustable, Input>();
        readonly Dictionary<Adjustable, int> pending = new Dictionary<Adjustable, int>();   // newest unsent value per setting; also the lock
        readonly Timer poll = new Timer { Interval = 15000 }, meterTimer = new Timer { Interval = 50 }, volumeTimer = new Timer { Interval = 1000 };
        readonly Shell shell; readonly ToolTip tips = new ToolTip();
        Slider balance; Toggle autoApp, autoFirmware, autoDriver, background, batteryWarning; Label ggText; FlatButton ggButton;
        ProfileButton profile; ProfileView view; readonly List<Named> named = new List<Named>();
        bool started;   // the automatic checks for this window have run
        string news; DateTime newsUntil;
        MicPreview mic; Toggle listen; Meter meter; Label micNote, dtsNote; FlatButton dtsButton; bool dtsBusy, dtsBack, ggBusy; Progress dtsBar, firmwareBar, ggBar;
        Indicators state; Label footer, firmware, firmwareNote, driver, driverNote;
        Label app; FlatButton appButton;
        FlatButton firmwareButton, driverButton;
        Action firmwareAction, driverAction, appAction;
        Status last = new Status();
        bool sending, reading, unsaved, haveFirmware;

        static int S(int v) { return Theme.S(v); }

        public MainForm(Shell shell)
        {
            this.shell = shell;
            using (var g = CreateGraphics()) Theme.Scale = g.DpiX / 96f;
            Theme.Use(Options.ColorTheme);
            Text = "Arctis Slim"; Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            BackColor = Theme.Back; ForeColor = Theme.Text; Font = Theme.Body; AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            const int top = 18;   // room for the window buttons above the layout, which counts from 0
            Fit(S(1098), S(640 + top)); Header = S(72 + top); DoubleBuffered = true;
            Build();
            foreach (Control c in Controls) c.Top += S(top);
            Controls.Add(new WindowButton(false) { Bounds = new Rectangle(S(1010), 0, S(44), S(30)) }); Controls.Add(new WindowButton(true) { Bounds = new Rectangle(S(1054), 0, S(44), S(30)) });
            // Nothing runs unless the window is in front: no polling behind a game.
            Activated += delegate { Reload(true); ShowVolumes(); ShowGG(); poll.Start(); volumeTimer.Start(); };
            Deactivate += delegate { poll.Stop(); volumeTimer.Stop(); };
            volumeTimer.Tick += delegate { ShowVolumes(); };
            Disposed += delegate { poll.Dispose(); meterTimer.Dispose(); volumeTimer.Dispose(); tips.Dispose(); };
            poll.Tick += delegate { Reload(false); };   // DTS only changes elsewhere if GG runs, so once per activation is enough
            Resize += delegate { if (WindowState == FormWindowState.Minimized) StopListening(); };
            Shown += delegate { CheckApp(true); };
            meterTimer.Tick += delegate { if (mic != null) meter.Show(mic.Level); };
        }

        // ---- layout ------------------------------------------------------------------------------------

        void Build()
        {
            var name = MakeLabel("Arctis Pro Wireless", Theme.Title, Theme.Text, 20, 10, 236, 30); Controls.Add(name);
            state = new Indicators { Location = new Point(S(22), S(42)), Size = new Size(S(510), S(22)) }; state.Show(last, "Looking for the base station…"); Controls.Add(state);
            tips.SetToolTip(state, "Headset connection  ·  battery in the headset  ·  battery in the station's charger");

            var warn = MakeLabel("Low battery warning", Theme.Small, Theme.Text, 540, 45, 118, 18); Controls.Add(warn);
            batteryWarning = new Toggle { Location = new Point(S(662), S(39)), Value = Options.BatteryWarning ? 1 : 0, BackColor = Theme.Back, AccessibleName = "Low battery warning" }; Controls.Add(batteryWarning);
            batteryWarning.Changed += delegate(int v) { shell.SetBatteryWarning(v == 1); if (v == 1 && !Options.Background) Tell("The battery warning works in the background. Also switch on \"Start with Windows, run in the background\"."); };
            foreach (Control x in new Control[] { warn, batteryWarning }) tips.SetToolTip(x, "Tells you when one of four bars is left, and again when the battery is almost empty.\nNeeds \"Start with Windows, run in the background\".");

            profile = new ProfileButton { Location = new Point(S(262), S(10)), Width = S(280) }; profile.Changed += delegate(int v) { OpenProfiles(v == 1); }; Controls.Add(profile);
            tips.SetToolTip(profile, "Profiles hold the headset, microphone, base station, Bluetooth and DTS settings, but not the volumes");

            var colors = new Swatches { Location = new Point(S(576), S(12)), Value = Theme.Current };
            colors.Changed += delegate(int v) { Theme.Use(v); Options.ColorTheme = v; Invalidate(true); };
            Controls.Add(colors); tips.SetToolTip(colors, "Color theme: " + string.Join(", ", Theme.Names).ToLowerInvariant());

            app = MakeLabel("", Theme.Small, Theme.Muted, 736, 21, 236, 36); app.TextAlign = ContentAlignment.TopRight;
            appButton = MakeButton("Check", 982, 18); appButton.Click += delegate { appAction(); };
            Controls.AddRange(new Control[] { app, appButton }); Grip(name, state, warn, app);

            var c = AddCard("Headset", 20, 72, 342, 200); int y = 42;
            AddWide(c, ref y, "Auto-off: switch headset off after (minutes)", Setting.AutoOff, new Segments(new[] { "Never", "10", "20", "30", "60", "90" }, new[] { 0, 1, 2, 3, 6, 9 }));
            var off = named[named.Count - 1]; off.Name = "Auto-off"; off.Say = delegate(int v) { return v == 0 ? "Never" : v * 10 + " min"; };
            AddWide(c, ref y, "Equalizer", Setting.Equalizer, new Picker(new[] { "Balanced", "Immersion", "Performance", "Entertainment", "Music", "Voice", "Profile 1 (custom)" }));
            AddToggle(c, ref y, "Volume limiter", Setting.Limiter);

            c = AddCard("Mixer", 20, 284, 342, 196); y = 42;
            c.Controls.Add(MakeLabel("Game", Theme.Small, Theme.Muted, 16, y, 60, 18)); var right = MakeLabel("Chat", Theme.Small, Theme.Muted, 266, y, 60, 18); right.TextAlign = ContentAlignment.TopRight; c.Controls.Add(right);
            var middle = MakeLabel("", Theme.Small, Theme.Text, 86, y, 170, 18); middle.TextAlign = ContentAlignment.TopCenter; c.Controls.Add(middle);
            balance = new Slider(0, 100, 1) { Location = new Point(S(12), S(y + 16)), Width = S(318), FromMiddle = true, Enabled = false, AccessibleName = "Balance between game and chat" };
            balance.Paint += delegate { int v = balance.Value; string t = v < 0 ? "" : v == 50 ? "Balanced" : v < 50 ? "Game +" + (50 - v) * 2 + " %" : "Chat +" + (v - 50) * 2 + " %"; if (middle.Text != t) middle.Text = t; };
            balance.Changed += MoveBalance; c.Controls.Add(balance); y += 48;
            AddSlider(c, ref y, "Game volume", VolumeSetting.Game, 1, Percent);
            AddSlider(c, ref y, "Chat volume", VolumeSetting.Chat, 1, Percent);
            foreach (var x in VolumeSetting.All) inputs[x].Changed += delegate { FollowVolumes(); };

            c = AddCard("Microphone", 378, 384, 342, 224); y = 42;
            AddSlider(c, ref y, "Sidetone", Setting.Sidetone, 1, delegate(int v) { return v == 0 ? "Off" : v + " / 9"; });
            AddSlider(c, ref y, "Mute light", Setting.MuteLight, 1, Tenths);
            c.Controls.Add(MakeLabel("Live preview: hear your microphone", Theme.Small, Theme.Text, 16, y + 4, 260, 18));
            listen = new Toggle { Location = new Point(S(284), S(y - 4)), Value = 0, AccessibleName = "Live microphone preview" }; listen.Changed += delegate(int v) { if (v == 1) StartListening(); else StopListening(); };
            meter = new Meter { Location = new Point(S(16), S(y + 32)), Size = new Size(S(310), S(6)) };
            micNote = MakeLabel("", Theme.Small, Theme.Muted, 16, y + 42, 310, 18);
            c.Controls.AddRange(new Control[] { listen, meter, micNote });

            c = AddCard("DTS Headphone:X (Game output)", 378, 72, 342, 300); y = 42;
            dtsNote = MakeLabel("", Theme.Small, Theme.Muted, 16, y + 34, 310, 34); dtsNote.Visible = false; c.Controls.Add(dtsNote);
            dtsNote.Height = S(70); dtsButton = MakeButton("Get DTS", 12, 150); dtsButton.Width = S(140); dtsButton.Visible = false; dtsButton.Click += delegate { GetDts(); }; c.Controls.Add(dtsButton);
            dtsBar = new Progress { Location = new Point(S(16), S(156)), Size = new Size(S(310), S(5)) }; c.Controls.Add(dtsBar);
            AddToggle(c, ref y, "7.1 surround and sound effects", DtsSetting.Power);
            AddWide(c, ref y, "Surround profile", DtsSetting.Surround, new Segments(new[] { "Game", "Cinema", "Studio" }, new[] { 1, 2, 0 }));
            AddWide(c, ref y, "Stereo profile", DtsSetting.Stereo, new Segments(new[] { "Default", "Small room", "Large room" }, new[] { 3, 1, 2 }));
            AddSlider(c, ref y, "Bass enhancement", DtsSetting.Bass, 5, delegate(int v) { return v == 0 ? "Off" : v * 100 / 80 + " %"; });
            AddSlider(c, ref y, "Dialogue enhancement", DtsSetting.Dialogue, 5, delegate(int v) { return v == 0 ? "Off" : v * 100 / 75 + " %"; });

            c = AddCard("Bluetooth", 20, 492, 342, 116); y = 42;
            AddToggle(c, ref y, "Turn on with the headset", Setting.BtAutoStart);
            AddToggle(c, ref y, "Mute game audio during calls", Setting.BtMuteGame);

            c = AddCard("Base station", 736, 72, 342, 206); y = 42;
            AddSlider(c, ref y, "Screen brightness", Setting.Brightness, 1, Tenths);
            AddSlider(c, ref y, "Screen idle after", Setting.Timeout, 3, delegate(int v) { return v < 6 ? v * 10 + " s" : (v / 6) + " min" + (v % 6 == 0 ? "" : " " + v % 6 * 10 + " s"); });
            AddWide(c, ref y, "When idle", Setting.IdleMode, new Segments(new[] { "Dim", "Screen off", "Screensaver" }, new[] { 0, 1, 2 }));

            c = AddCard("Updates", 736, 290, 342, 318);
            firmware = MakeLabel("Firmware", Theme.Small, Theme.Text, 16, 42, 206, 32); firmwareNote = MakeLabel("", Theme.Small, Theme.Muted, 16, 76, 310, 34);
            driver = MakeLabel("Audio driver", Theme.Small, Theme.Text, 16, 122, 206, 32); driverNote = MakeLabel("", Theme.Small, Theme.Muted, 16, 156, 310, 34);
            firmwareButton = MakeButton("Check", 230, 38); driverButton = MakeButton("Check", 230, 118);
            firmwareBar = new Progress { Location = new Point(S(16), S(111)), Size = new Size(S(310), S(4)) }; ggBar = new Progress { Location = new Point(S(16), S(305)), Size = new Size(S(310), S(4)) }; c.Controls.Add(firmwareBar); c.Controls.Add(ggBar);
            firmwareAction = CheckFirmware; driverAction = CheckDrivers;
            firmwareButton.Click += delegate { firmwareAction(); }; driverButton.Click += delegate { driverAction(); };
            c.Controls.AddRange(new Control[] { firmware, firmwareNote, driver, driverNote, firmwareButton, driverButton });
            var d = Updates.AudioDriver();
            driver.Text = d == null ? "Audio driver not found" : "Audio driver: " + d.Provider + "\n" + d.Version + " (" + d.Date + ")";

            c.Controls.Add(MakeLabel("Update automatically", Theme.Small, Theme.Muted, 16, 194, 310, 18));
            autoApp = AddAuto(c, 16, "App", Options.AutoApp, "Installs new versions of this app without asking. They are used from the next start.\nOff: the app only tells you about them.");
            autoFirmware = AddAuto(c, 108, "Firmware", Options.AutoFirmware, "Looks for a newer firmware package and downloads it, about 440 MB, but not on metered connections.\nInstalling it always takes your click. Off: in the background, the app only tells you about it.");
            autoDriver = AddAuto(c, 229, "Driver", Options.AutoDriver, "Looks for headset drivers on Windows Update and tells you.\nWindows installs them after your click.");
            c.Controls.Add(MakeLabel("Start with Windows, run in the background", Theme.Small, Theme.Text, 16, 246, 260, 18));
            ggText = MakeLabel("", Theme.Small, Theme.Text, 16, 284, 206, 18);
            ggButton = MakeButton("Uninstall", 230, 275); ggButton.Quiet = true; ggButton.AccessibleName = "Uninstall SteelSeries GG"; ggButton.Click += delegate { UninstallGG(); };
            background = new Toggle { Location = new Point(S(284), S(240)), Value = Options.Background ? 1 : 0, AccessibleName = "Start with Windows and run in the background" };
            tips.SetToolTip(background, "Starts with Windows and stays in the notification area. Switches profiles for your games, warns about a low battery if you switch that on,\nand checks for updates once a day, but not during full-screen games. Off: all of that only works while this window is open.");
            autoApp.Changed += delegate(int v) { Options.AutoApp = v == 1; if (v == 1 && !AppUpdate.Ready) CheckApp(true); };
            autoFirmware.Changed += delegate(int v) { Options.AutoFirmware = v == 1; if (v == 1 && firmwareButton.Enabled) CheckFirmware(); };
            autoDriver.Changed += delegate(int v) { Options.AutoDriver = v == 1; if (v == 1 && driverButton.Enabled) CheckDrivers(); };
            background.Changed += delegate(int v) { shell.SetBackground(v == 1); };
            c.Controls.AddRange(new Control[] { background, ggText, ggButton }); ShowGG();
            view = new ProfileView(named) { Location = new Point(0, S(72)), Size = new Size(S(1098), S(538)), Use = UseProfile, Now = CurrentValues, Stored = delegate { profile.Show(Profiles.Active ?? "none"); shell.FollowGames(); } }; Controls.Add(view);

            footer = MakeLabel("", Theme.Small, Theme.Muted, 21, 615, 1050, 18); Controls.Add(footer);
        }

        static string Percent(int v) { return v + " %"; }
        static string Tenths(int v) { return v == 0 ? "Off" : v * 10 + " %"; }

        static Label MakeLabel(string text, Font f, Color c, int x, int y, int w, int h)
        {
            return new Label { Text = text, Font = f, ForeColor = c, BackColor = Color.Transparent, Location = new Point(S(x), S(y)), Size = new Size(S(w), S(h)), UseMnemonic = false };
        }
        static FlatButton MakeButton(string text, int x, int y) { return new FlatButton(text) { Location = new Point(S(x), S(y)), Size = new Size(S(100), S(36)) }; }
        Card AddCard(string title, int x, int y, int w, int h) { var c = new Card(title) { Location = new Point(S(x), S(y)), Size = new Size(S(w), S(h)) }; Controls.Add(c); return c; }

        Toggle AddAuto(Card card, int x, string name, bool on, string tip)
        {
            int w = TextRenderer.MeasureText(name, Theme.Small).Width; var t = new Toggle { Location = new Point(S(x) + w, S(210)), Value = on ? 1 : 0, AccessibleName = "Update automatically: " + name };
            var l = MakeLabel(name, Theme.Small, Theme.Text, x, 216, 90, 18); l.Width = w; card.Controls.AddRange(new Control[] { l, t }); tips.SetToolTip(l, tip); tips.SetToolTip(t, tip); return t;
        }

        void Bind(Card card, Adjustable s, Input i, string name, Func<int, string> say)
        {
            if (Array.IndexOf(Profiles.Covered, s) >= 0) named.Add(new Named { Group = card.Title, Name = name, Setting = s, Say = say });
            i.AccessibleName = name; i.Enabled = false; inputs[s] = i; card.Controls.Add(i);
            i.Changed += delegate(int v) { Queue(s, v); };
        }
        void AddSlider(Card card, ref int y, string name, Adjustable s, int step, Func<int, string> show)
        {
            card.Controls.Add(MakeLabel(name, Theme.Small, Theme.Muted, 16, y, 200, 18));
            var val = MakeLabel("", Theme.Small, Theme.Text, 216, y, 110, 18); val.TextAlign = ContentAlignment.TopRight; card.Controls.Add(val);
            var sl = new Slider(s.Min, s.Max, step) { Location = new Point(S(12), S(y + 16)), Width = S(318) };
            sl.Paint += delegate { string t = sl.Value < 0 ? "" : show(sl.Value); if (val.Text != t) val.Text = t; };
            Bind(card, s, sl, name, show); y += 48;
        }
        void AddWide(Card card, ref int y, string name, Adjustable s, Input i)
        {
            card.Controls.Add(MakeLabel(name, Theme.Small, Theme.Muted, 16, y, 300, 18));
            i.Location = new Point(S(16), S(y + 20)); i.Width = S(310); Bind(card, s, i, name, i.Say); y += 58;
        }
        void AddToggle(Card card, ref int y, string name, Adjustable s)
        {
            card.Controls.Add(MakeLabel(name, Theme.Small, Theme.Text, 16, y + 4, 260, 18));
            var t = new Toggle { Location = new Point(S(284), S(y - 4)) }; Bind(card, s, t, name, t.Say); y += 32;
        }

        // ---- headset -----------------------------------------------------------------------------------

        void Background(ThreadStart work) { new Thread(work) { IsBackground = true }.Start(); }
        void OnUi(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (InvalidOperationException) { } }

        public void Reload(bool withDts)
        {
            if (reading) return;
            reading = true; bool fw = !haveFirmware;
            Background(delegate
            {
                Status s; string error = null;
                try { s = Headset.ReadStatus(fw); } catch (Exception e) { s = new Status(); error = e.Message; }
                Dictionary<DtsSetting, int> d = null; string dtsError = null;
                try { if (withDts) d = Dts.Read(); } catch (Exception e) { dtsError = e.Message; }
                try { if (d != null) DtsDriver.KeepFromGG(); } catch (Exception) { }   // it can still be downloaded
                bool gg = Process.GetProcessesByName("SteelSeriesEngine").Length > 0;
                OnUi(delegate { reading = false; Show(s, gg, error); if (withDts) { ShowDts(d, dtsError); EnsureProfile(); } ShowProfile(); Start(); });
            });
        }

        // After the first reading, because comparing firmware needs the versions from the headset.
        void Start()
        {
            if (started) return; started = true;
            if (Options.AutoFirmware) CheckFirmware(); if (Options.AutoDriver) CheckDrivers();
        }

        void Show(Status s, bool gg, string error)
        {
            if (s.StationFirmware == null) { s.StationFirmware = last.StationFirmware; s.RadioFirmware = last.RadioFirmware; s.HeadsetFirmware = last.HeadsetFirmware; }
            last = s; haveFirmware = s.StationFirmware != null && s.HeadsetFirmware != null;
            state.Show(s, error != null ? "Could not read the base station: " + error : !s.StationFound ? "Base station not found. Check its USB cable." : null);
            lock (pending)
                foreach (var x in Setting.All)
                {
                    inputs[x].Enabled = s.Settings != null;
                    if (!sending && !pending.ContainsKey(x)) inputs[x].Value = s.Get(x);
                }
            if (s.StationFirmware != null) firmware.Text = "Station firmware " + s.StationFirmware + "\nHeadset firmware " + (s.HeadsetFirmware ?? "unknown (headset off?)");
            footer.Text = news != null && DateTime.UtcNow < newsUntil ? news : gg ? "SteelSeries GG is running and can overwrite these settings. Quit it and turn off its autostart to use only this app." : "Settings are stored in the base station, DTS settings in Windows. You can close this window.";
        }

        /// <summary>Shows a message in the footer long enough to be read, although the footer is refreshed all the time.</summary>
        public void ShowBatteryWarning() { batteryWarning.Value = Options.BatteryWarning ? 1 : 0; }

        void Tell(string text) { news = text; newsUntil = DateTime.UtcNow.AddSeconds(12); footer.Text = text; }

        void ShowDts(Dictionary<DtsSetting, int> d, string error)
        {
            if (dtsBusy) return;
            bool missing = d == null && error == null && !Dts.Installed; dtsNote.Visible = d == null; dtsButton.Visible = missing || error != null; dtsButton.Text = missing ? "Get DTS" : "Repair DTS";
            if (d == null) dtsNote.Text = error != null ? "The DTS driver does not answer. Installing it again usually helps. (" + error + ")" : missing ? "The DTS driver is not installed. The app can " + (DtsDriver.Kept ? "add it again from its own copy." : "download it from SteelSeries (26 MB). GG is not needed.") : "The headset's Game output was not found.";
            lock (pending)
                foreach (var x in DtsSetting.All)
                {
                    if (d == null || !sending && !pending.ContainsKey(x)) inputs[x].Value = d == null ? -1 : d[x];
                    if (d == null) inputs[x].Enabled = false;
                }
            if (d != null) DtsEnabled();
            foreach (Control c in dtsNote.Parent.Controls) if (c.Top > S(70) && c != dtsNote && c != dtsButton && c != dtsBar) c.Visible = d != null;
            if (d != null && dtsBack) { dtsBack = false; if (Profiles.Active != null) UseProfile(Profiles.Active); }   // a fresh driver starts with its own values
        }

        // The profiles only matter while DTS is on, as in GG.
        void DtsEnabled() { foreach (var x in DtsSetting.All) inputs[x].Enabled = x == DtsSetting.Power || inputs[DtsSetting.Power].Value == 1; }

        void DtsStep(string text, int percent) { OnUi(delegate { dtsNote.Text = text; dtsBar.Show(percent); }); }

        // Straight from SteelSeries, without GG. Also repairs a driver that does not answer.
        void GetDts()
        {
            if (dtsBusy) return; dtsBusy = true; dtsButton.Visible = false; dtsNote.Visible = true; dtsNote.Text = "Preparing…";
            Background(delegate
            {
                string problem = null;
                try
                {
                    DtsDriver.Fetch(delegate(int p) { DtsStep("Downloading the DTS driver from SteelSeries… " + p + " %", p); });
                    DtsStep("Installing the DTS driver. Please allow it when Windows asks. All sound stops for a few seconds.", -1);
                    if (!DtsDriver.Install()) problem = "DTS was not installed, because Windows was not allowed to do it.";
                }
                catch (Exception e) { problem = "DTS was not installed: " + e.Message; }
                OnUi(delegate { dtsBusy = false; dtsBack = problem == null; dtsBar.Show(-1); Tell(problem ?? "DTS is installed. It does not need SteelSeries GG."); Reload(true); });
            });
        }

        // ---- profiles ----------------------------------------------------------------------------------

        void ShowProfile() { profile.Show(Profiles.Active ?? "none"); view.Reload(null); }

        // There is always a profile: the first one takes over what the headset is set to.
        void EnsureProfile()
        {
            if (last.Settings == null || Profiles.Active != null) return;
            string n = Profiles.Unique("Default"); Profiles.Save(n, CurrentValues()); Profiles.Active = n;
        }

        /// <summary>What the controls show now, without what could not be read.</summary>
        Dictionary<Adjustable, int> CurrentValues()
        {
            var r = new Dictionary<Adjustable, int>();
            foreach (var x in Profiles.Covered) { int v = inputs[x].Value; if (v >= 0 && x.Accepts(v)) r[x] = v; }
            return r;
        }

        public void UseProfile(string name)
        {
            var v = Profiles.Load(name); if (v == null) return;
            if (last.Settings == null) { Tell("The base station has to be connected to switch profiles."); return; }
            Profiles.Active = name;
            var send = new List<Adjustable>();
            foreach (var x in v) { int now = inputs[x.Key].Value; if (now >= 0 && now != x.Value) { inputs[x.Key].Value = x.Value; send.Add(x.Key); } }
            foreach (var x in send) Send(x, v[x]);
            if (inputs[DtsSetting.Power].Value >= 0) DtsEnabled(); ShowProfile(); Tell("Profile \"" + name + "\" is active.");
        }

        // The cards are hidden and not just covered, so that the keyboard stays in the visible view.
        void OpenProfiles(bool open)
        {
            StopListening(); foreach (Control c in Controls) if (c is Card) c.Visible = !open;
            if (open) view.Open(); else view.Visible = false;
        }

        // ---- mixer -------------------------------------------------------------------------------------

        // Reading a volume is cheap, so changes made elsewhere show up within a second while the window is in front.
        void ShowVolumes()
        {
            lock (pending)
            {
                if (sending) return;
                foreach (var x in VolumeSetting.All)
                {
                    int v; try { v = x.Read(); } catch (System.Runtime.InteropServices.COMException) { v = -1; }
                    inputs[x].Value = v; inputs[x].Enabled = v >= 0;
                }
            }
            FollowVolumes();
        }

        void FollowVolumes()
        {
            int g = inputs[VolumeSetting.Game].Value, c = inputs[VolumeSetting.Chat].Value;
            balance.Enabled = g >= 0 && c >= 0 && g + c > 0; balance.Value = g < 0 || c < 0 ? -1 : Balance.From(g, c);
        }

        void MoveBalance(int v)
        {
            int g = inputs[VolumeSetting.Game].Value, c = inputs[VolumeSetting.Chat].Value; if (g < 0 || c < 0) return;
            int g0 = g, c0 = c; Balance.Apply(v, ref g, ref c);
            inputs[VolumeSetting.Game].Value = g; inputs[VolumeSetting.Chat].Value = c;
            if (g != g0) Queue(VolumeSetting.Game, g); if (c != c0) Queue(VolumeSetting.Chat, c);
        }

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
            Profiles.Keep(s, value); Send(s, value);
        }

        void Send(Adjustable s, int value)
        {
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
                        if (s.Write(v) != v) problem = (station ? "The base station" : s is DtsSetting ? "DTS" : "Windows") + " did not confirm the last change.";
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
            OnUi(delegate { if (problem != null) { Tell(problem); Reload(true); } });
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Leaving now would lose track of what is being installed, and GG would stay behind.
            if (e.CloseReason != CloseReason.WindowsShutDown && (ggBusy || dtsBusy)) { e.Cancel = true; Tell("Please wait until the installation is done. You can minimize this window."); return; }
            base.OnFormClosing(e); StopListening();
            // Finish a change made right before closing, for at most two seconds.
            for (int i = 0; i < 40; i++) { lock (pending) if (!sending) break; Thread.Sleep(50); }
        }

        // ---- this app ----------------------------------------------------------------------------------

        void OfferApp(string text, string button, Action next) { app.Text = text; appButton.Text = button; appAction = next; appButton.Enabled = true; }
        void BusyApp(string text) { app.Text = text; appButton.Enabled = false; }

        void OfferRestart() { OfferApp("The new version is installed\nand starts next time", "Restart", Restart); }
        void Restart()
        {
            try { AppUpdate.Start(AppUpdate.ExePath, false); shell.Exit(); }
            catch (Exception e) { OfferApp("Restart failed: " + e.Message, "Try again", Restart); }
        }

        // Runs once when the window opens. Being offline is no reason to bother anyone, so only a click reports errors.
        void CheckApp(bool quiet)
        {
            string me = "Arctis Slim " + AppUpdate.Text(AppUpdate.Current); if (AppUpdate.Ready) { OfferRestart(); return; } BusyApp(me);
            Background(delegate
            {
                AppRelease r = null; string problem = null;
                try { r = AppUpdate.Check(AppUpdate.Current); } catch (Exception e) { problem = e.Message; }
                OnUi(delegate
                {
                    if (r != null && quiet && Options.AutoApp) UpdateApp(r, false);
                    else if (r != null) OfferApp("Version " + AppUpdate.Text(r.Version) + " is available\n(you have " + AppUpdate.Text(AppUpdate.Current) + ")", "Update", delegate { UpdateApp(r, true); });
                    else if (!AppUpdate.Installed) OfferApp(me + "\nis not installed yet", "Install", InstallApp);
                    else OfferApp(quiet ? me : problem != null ? "Check failed: " + problem : me + "\nis the newest version", "Check", delegate { CheckApp(false); });
                });
            });
        }

        // Automatic updates swap the file quietly, because someone may be in the middle of changing a setting.
        void UpdateApp(AppRelease r, bool restart)
        {
            BusyApp("Downloading…");
            Background(delegate
            {
                try
                {
                    AppUpdate.Apply(r, AppUpdate.ExePath, delegate(int p) { OnUi(delegate { app.Text = "Downloading… " + p + " %"; }); }, delegate(string exe) { if (restart) AppUpdate.Start(exe, false); });
                    OnUi(delegate { if (restart) shell.Exit(); else { OfferRestart(); shell.Swapped(); } });
                }
                catch (Exception e) { OnUi(delegate { OfferApp("Update failed: " + e.Message, "Try again", delegate { UpdateApp(r, true); }); }); }
            });
        }

        void InstallApp()
        {
            try
            {
                AppUpdate.Start(AppUpdate.Install(AppUpdate.ExePath, AppUpdate.InstallFolder,
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)), false);
                shell.Exit();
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
            if (ggBusy) return; Busy(firmwareButton, firmwareNote, "Checking…");
            Background(delegate
            {
                try
                {
                    string gg = Updates.InstalledGG(); var have = Updates.BundledFirmware(); var r = Updates.NewRelease(gg);
                    OnUi(delegate { ShowFirmware(gg, have, r); });
                }
                catch (Exception e) { OnUi(delegate { Offer(firmwareButton, firmwareNote, "Check failed: " + e.Message, "Try again", CheckFirmware, true); }); }
            });
        }

        void ShowFirmware(string gg, string[] have, Release r)
        {
            if (ggBusy) return;
            if (r != null && Options.AutoFirmware && !Moment.Metered) DownloadRelease(r, false);
            else if (r != null)
                Offer(firmwareButton, firmwareNote, "GG " + r.Version + " is available" + (gg == null ? ". It holds the firmware and is removed again afterwards." : " (you have " + gg + "). Firmware ships inside it."), "Install", delegate { DownloadRelease(r, true); }, true);
            else if (gg == null)
                Offer(firmwareButton, firmwareNote, "Up to date with GG " + Options.FirmwareFrom + ", the newest release.", "Check", CheckFirmware, true);
            else if (have == null)
                Offer(firmwareButton, firmwareNote, "GG " + gg + " is the newest, but its firmware files were not found.", "Check", CheckFirmware, true);
            else if (last.StationFirmware == null || last.HeadsetFirmware == null)
                Offer(firmwareButton, firmwareNote, "Turn the headset on to compare versions.", "Check", CheckFirmware, true);
            else if (have[0] == last.StationFirmware && have[1] == last.HeadsetFirmware)
            {
                Options.FirmwareFrom = gg;
                if (GgPackage.Ours) RemoveGG();
                else Offer(firmwareButton, firmwareNote, "Up to date with GG " + gg + ", the newest release.", "Check", CheckFirmware, true);
            }
            else
                Offer(firmwareButton, firmwareNote, "GG has station " + have[0] + ", headset " + have[1] + ". GG does the flashing.", "Open GG", OpenGG, true);
        }

        // Only one installation or removal at a time.
        bool TakeGG() { if (ggBusy) return false; ggBusy = true; ggButton.Enabled = false; return true; }
        void FreeGG() { ggBusy = false; ggButton.Enabled = true; firmwareBar.Show(-1); ggBar.Show(-1); ShowGG(); Reload(true); }
        void Step(string text, int percent) { OnUi(delegate { firmwareNote.Text = text + (percent < 0 ? "" : " " + percent + " %"); firmwareBar.Show(percent); }); }

        /// <summary>Only reached for a GG this app added for the update.</summary>
        public void RemoveGG()
        {
            if (!TakeGG()) return; const string text = "The firmware is up to date. Removing GG, which was only added for it…";
            Busy(firmwareButton, firmwareNote, text);
            Background(delegate
            {
                string problem = null; bool gone = false;
                try { gone = GgPackage.Remove(delegate(int p) { Step(text, p); }); } catch (Exception e) { problem = "GG was not removed: " + e.Message; }
                OnUi(delegate { FreeGG(); if (gone) Offer(firmwareButton, firmwareNote, "The firmware is up to date and GG is removed.", "Check", CheckFirmware, true); else Offer(firmwareButton, firmwareNote, problem ?? "GG is still installed.", "Remove GG", RemoveGG, true); });
            });
        }

        void ShowGG()
        {
            string gg = Updates.InstalledGG(); if (ggBusy) return;
            ggText.Text = gg == null ? "SteelSeries GG is not installed" : "SteelSeries GG " + gg; ggText.ForeColor = gg == null ? Theme.Muted : Theme.Text; ggButton.Visible = gg != null;
        }

        void UninstallGG()
        {
            string gg = Updates.InstalledGG(); if (gg == null) { ShowGG(); return; }
            string text = "This removes SteelSeries GG " + gg + " for all your SteelSeries devices, with features such as Sonar. No other window opens, but Windows asks for permission."
                + (Dts.Installed ? "\n\nDTS stays on this PC and keeps working without GG." : "")
                + (File.Exists(GgConfigs.Database) ? "\n\nTo keep your GG configurations, import them into profiles first." : "");
            if (!Ask.Confirm(this, "Uninstall SteelSeries GG", text, "Uninstall GG") || !TakeGG()) return;
            ggText.Text = "Removing SteelSeries GG…"; var s = last;
            Background(delegate
            {
                bool gone = false; string problem = null;
                try
                {
                    // Remember the firmware level, so that later releases can still be offered without GG.
                    var have = Updates.BundledFirmware(); if (have != null && have[0] == s.StationFirmware && have[1] == s.HeadsetFirmware) Options.FirmwareFrom = gg;
                    gone = GgPackage.Uninstall(delegate(int p) { OnUi(delegate { ggText.Text = "Removing SteelSeries GG… " + p + " %"; ggBar.Show(p); }); });
                }
                catch (Exception e) { problem = e.Message; }
                OnUi(delegate
                {
                    FreeGG(); Tell(problem != null ? "GG was not uninstalled: " + problem : gone ? "SteelSeries GG is uninstalled." : "SteelSeries GG is still installed.");
                    if (gone) Offer(firmwareButton, firmwareNote, "", "Check", CheckFirmware, true);
                });
            });
        }

        // One click does it all: download, install without a window, compare, and remove GG again if it was only added for this.
        // An automatic check stops after the download, so that Windows never asks for permission out of nowhere.
        void DownloadRelease(Release r, bool install)
        {
            Busy(firmwareButton, firmwareNote, "Downloading…");
            Background(delegate
            {
                try
                {
                    string file = Updates.Download(r, delegate(int p) { if (p < 100) Step("Downloading GG " + r.Version + "…", p); else Step("Checking the signature…", -1); });
                    OnUi(delegate { firmwareBar.Show(-1); if (install) InstallGG(file); else Offer(firmwareButton, firmwareNote, "GG " + r.Version + " with the firmware is downloaded and verified.", "Install", delegate { InstallGG(file); }, true); });
                }
                catch (Exception e) { OnUi(delegate { firmwareBar.Show(-1); Offer(firmwareButton, firmwareNote, "Download failed: " + e.Message, "Try again", delegate { DownloadRelease(r, install); }, true); }); }
            });
        }

        public void InstallGG(string file)
        {
            if (!TakeGG()) return; Busy(firmwareButton, firmwareNote, "Installing GG in the background. Please allow it when Windows asks.");
            Background(delegate
            {
                string problem = null;
                try { GgPackage.Install(file, delegate(int p) { Step("Installing GG in the background…", p); }); } catch (Exception e) { problem = "GG was not installed: " + e.Message; }
                OnUi(delegate { FreeGG(); if (problem == null) CheckFirmware(); else Offer(firmwareButton, firmwareNote, problem, "Try again", delegate { if (File.Exists(file)) InstallGG(file); else CheckFirmware(); }, true); });
            });
        }

        void OpenGG()
        {
            try { Process.Start(new ProcessStartInfo(Path.Combine(Updates.GGFolder, "SteelSeriesGG.exe")) { UseShellExecute = true }); Offer(firmwareButton, firmwareNote, "Follow the update prompt in GG, keep both USB cables in, then check again.", "Check", CheckFirmware, true); }
            catch (Exception e) { firmwareNote.Text = "Could not start GG: " + e.Message; }
        }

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
