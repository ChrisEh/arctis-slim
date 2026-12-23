using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace ArctisSlim
{
    /// <summary>How a setting is called in the window and what its values mean there.</summary>
    sealed class Named { public string Group, Name; public Adjustable Setting; public Func<int, string> Say; }

    /// <summary>Opens and closes the profile view. Shows which profile is active.</summary>
    sealed class ProfileButton : Input
    {
        string name = "";
        public ProfileButton() { Value = 0; BackColor = Theme.Back; Cursor = Cursors.Hand; Height = Theme.S(30); AccessibleRole = AccessibleRole.PushButton; AccessibleName = "Profiles"; }
        public void Show(string profile) { if (name == profile) return; name = profile; AccessibleDescription = profile; Invalidate(); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); Pick(1 - Value); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) Pick(1 - Value); }
        protected override void Draw(Graphics g)
        {
            float m = Theme.S(3); var r = new RectangleF(m, m, Width - 2 * m - 1, Height - 2 * m - 1); bool open = Value == 1;
            Theme.Halo(g, Theme.Accent, r, m, 0.9f * Light);
            Theme.Fill(g, Theme.Mix(Theme.Card, Theme.Line, 0.4f * Light), r, Theme.S(7)); Theme.Stroke(g, Theme.Mix(Theme.Line, Theme.Accent, ShowFocus ? 1 : 0.8f * Light), r, Theme.S(7));
            float cy = Height / 2f, a = Theme.S(4), x = open ? Theme.S(18) : Width - Theme.S(18), d = open ? -1 : 1;
            using (var p = new Pen(Theme.Mix(Theme.Muted, Theme.AccentLight, Light), Theme.S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLines(p, new[] { new PointF(x - d * a / 2, cy - a), new PointF(x + d * a / 2, cy), new PointF(x - d * a / 2, cy + a) });
            var f = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            if (open) { TextRenderer.DrawText(g, "Back to the settings", Font, new Rectangle(Theme.S(32), 0, Width - Theme.S(44), Height), Theme.Text, f); return; }
            Theme.Glow(g, Theme.Accent, Theme.S(17), cy, Theme.S(9), 0.9f); using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, Theme.S(17) - a, cy - a, 2 * a, 2 * a);
            int w = TextRenderer.MeasureText(g, "Profile", Font, Size, f).Width;
            TextRenderer.DrawText(g, "Profile", Font, new Rectangle(Theme.S(30), 0, w + 2, Height), Theme.Muted, f);
            TextRenderer.DrawText(g, name, Font, new Rectangle(Theme.S(38) + w, 0, Width - Theme.S(66) - w, Height), Theme.Text, f);
        }
    }

    /// <summary>The list on the left: the stored profiles, then what GG has to offer.</summary>
    sealed class ProfileList : Input
    {
        /// <summary>A profile, a GG configuration or, without <see cref="Values"/>, a heading.</summary>
        public sealed class Row { public string Name, Detail; public bool Active; public GgConfig Gg; public Dictionary<Adjustable, int> Values; }
        List<Row> rows = new List<Row>(); int scroll, hover = -1;
        public Action Activated;   // double click or Enter
        public ProfileList() { Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.List; AccessibleName = "Profiles"; }

        public Row Selected { get { return Value >= 0 && Value < rows.Count ? rows[Value] : null; } }
        public void Fill(List<Row> r, int selected) { rows = r; Value = selected; Reveal(); Invalidate(); }
        static int HeightOf(Row r) { return Theme.S(r.Values == null ? 38 : 50); }
        int Offset(int index) { int y = 0; for (int i = 0; i < index && i < rows.Count; i++) y += HeightOf(rows[i]); return y; }
        int Overflow { get { return Math.Max(0, Offset(rows.Count) - Height); } }
        protected override float Target { get { return Offset(Math.Max(0, Value)); } }
        void Reveal() { if (Selected == null) { scroll = 0; return; } int y = Offset(Value); scroll = Math.Max(0, Math.Min(Overflow, Math.Max(y + HeightOf(rows[Value]) - Height, Math.Min(scroll, y)))); }
        int At(int y) { y += scroll; for (int i = 0; i < rows.Count; i++) { y -= HeightOf(rows[i]); if (y < 0) return rows[i].Values == null ? -1 : i; } return -1; }
        void Step(int d) { for (int i = Value + d; i >= 0 && i < rows.Count; i += d) if (rows[i].Values != null) { Pick(i); Reveal(); return; } }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); int i = At(e.Y); if (e.Button == MouseButtons.Left && i >= 0) { Pick(i); Reveal(); } }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (At(e.Y) == Value && Activated != null) Activated(); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int i = At(e.Y); if (i != hover) { hover = i; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); scroll = Math.Max(0, Math.Min(Overflow, scroll - e.Delta * Theme.S(50) / 120)); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Up) Step(-1); if (e.KeyCode == Keys.Down) Step(1);
            if (e.KeyCode == Keys.Enter && Activated != null) Activated();
        }

        protected override void Draw(Graphics g)
        {
            int y = -scroll, inset = Theme.S(5), w = Width - Theme.S(Overflow > 0 ? 8 : 0); var one = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            if (Selected != null)
            {
                var r = new RectangleF(inset, Position - scroll + Theme.S(3), w - 2 * inset - 1, HeightOf(Selected) - Theme.S(7));
                Theme.Halo(g, Theme.Accent, new RectangleF(r.X, r.Y + Theme.S(6), Theme.S(3), r.Height - Theme.S(12)), Theme.S(5), 1);
                Theme.Fill(g, Theme.Line, r, Theme.S(8)); if (ShowFocus) Theme.Stroke(g, Theme.Accent, r, Theme.S(8));
                Theme.Fill(g, Theme.AccentLight, Theme.AccentDark, new RectangleF(r.X, r.Y + Theme.S(6), Theme.S(3), r.Height - Theme.S(12)), Theme.S(2));
            }
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i]; int h = HeightOf(r);
                if (y + h > 0 && y < Height)
                {
                    if (r.Values == null) TextRenderer.DrawText(g, r.Name, Font, new Rectangle(Theme.S(14), y + Theme.S(16), w - Theme.S(20), Theme.S(18)), Theme.Muted, one);
                    else
                    {
                        if (i == hover && i != Value) Theme.Fill(g, Theme.Mix(Theme.Card, Theme.Line, 0.45f), new RectangleF(inset, y + Theme.S(3), w - 2 * inset - 1, h - Theme.S(7)), Theme.S(8));
                        TextRenderer.DrawText(g, r.Name, Theme.Head, new Rectangle(Theme.S(20), y + Theme.S(7), w - Theme.S(r.Active ? 96 : 34), Theme.S(18)), Theme.Text, one);
                        TextRenderer.DrawText(g, r.Detail, Font, new Rectangle(Theme.S(20), y + Theme.S(26), w - Theme.S(34), Theme.S(16)), Theme.Muted, one);
                        if (r.Active)
                        {
                            var pill = new RectangleF(w - Theme.S(66), y + Theme.S(9), Theme.S(50), Theme.S(17)); Theme.Halo(g, Theme.Accent, pill, Theme.S(4), 0.8f); Theme.Fill(g, Theme.AccentDark, Theme.Accent, pill, pill.Height / 2);
                            TextRenderer.DrawText(g, "Active", Font, Rectangle.Round(pill), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        }
                    }
                }
                y += h;
            }
            if (Overflow > 0) { float part = Height / (float)(Height + Overflow), t = scroll / (float)Overflow; Theme.Fill(g, Theme.Line, new RectangleF(Width - Theme.S(5), t * (1 - part) * Height, Theme.S(4), part * Height), Theme.S(2)); }
        }
    }

    /// <summary>All settings of a profile at a glance. Values that differ from another set are shown in the accent color.</summary>
    sealed class ProfileSummary : Control
    {
        readonly List<Named> all; Dictionary<Adjustable, int> values, other;
        public ProfileSummary(List<Named> all) { this.all = all; DoubleBuffered = true; ResizeRedraw = true; BackColor = Theme.Card; Font = Theme.Small; }
        public void Show(Dictionary<Adjustable, int> v, Dictionary<Adjustable, int> compare) { values = v; other = compare; Invalidate(); }
        public static bool Differ(Dictionary<Adjustable, int> a, Dictionary<Adjustable, int> b) { int v; if (a != null && b != null) foreach (var x in a) if (b.TryGetValue(x.Key, out v) && v != x.Value) return true; return false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (values == null) return;
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; var f = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            int gap = Theme.S(28), w = (Width - gap) / 2, row = Theme.S(23); var y = new[] { 0, 0 }; string group = null; int side = 0;
            foreach (var n in all)
            {
                if (n.Group != group)
                {
                    group = n.Group; side = y[0] <= y[1] ? 0 : 1; if (y[side] > 0) y[side] += Theme.S(12);
                    TextRenderer.DrawText(g, group, Theme.Head, new Rectangle(side * (w + gap), y[side], w, row), Theme.Text, f); y[side] += row + Theme.S(2);
                    using (var p = new Pen(Theme.Edge)) g.DrawLine(p, side * (w + gap), y[side] - 1, side * (w + gap) + w, y[side] - 1); y[side] += Theme.S(3);
                }
                int v, o; bool has = values.TryGetValue(n.Setting, out v), differs = has && other != null && other.TryGetValue(n.Setting, out o) && o != v; var line = new Rectangle(side * (w + gap), y[side], w, row);
                TextRenderer.DrawText(g, n.Name, Font, line, Theme.Muted, f);
                TextRenderer.DrawText(g, has ? n.Say(v) : "not set", Font, line, !has ? Theme.Muted : differs ? Theme.AccentLight : Theme.Text, f | TextFormatFlags.Right); y[side] += row;
            }
        }
    }

    /// <summary>The second view of the window: create, rename, compare, import and delete profiles.</summary>
    sealed class ProfileView : Panel
    {
        readonly List<Named> all; readonly ProfileList list = new ProfileList(); readonly ProfileSummary summary; readonly Card right = new Card("Selected profile");
        readonly TextBox name = new TextBox(); readonly Label status = new Label(), note = new Label(), gamesHead = new Label(), gamesText = new Label();
        readonly FlatButton use = new FlatButton("Use profile"), games = new FlatButton("Choose…") { Quiet = true, AccessibleName = "Choose programs for this profile" }, keep = new FlatButton("Keep them") { Quiet = true }, copy = new FlatButton("Duplicate") { Quiet = true }, delete = new FlatButton("Delete") { Quiet = true }, add = new FlatButton("New profile");
        List<GgConfig> gg = new List<GgConfig>(); string ggProblem, problem; bool filling;

        /// <summary>Applies a profile to the headset.</summary>
        public Action<string> Use;
        /// <summary>What the headset is set to now.</summary>
        public Func<Dictionary<Adjustable, int>> Now;
        /// <summary>Called after anything about the stored profiles has changed.</summary>
        public Action Stored;

        static int S(int v) { return Theme.S(v); }

        public ProfileView(List<Named> all)
        {
            this.all = all; BackColor = Theme.Back; DoubleBuffered = true; Visible = false;
            var left = new Card("Profiles") { Location = new Point(S(20), 0), Size = new Size(S(342), S(536)) }; right.Location = new Point(S(378), 0); right.Size = new Size(S(700), S(536)); Controls.AddRange(new Control[] { left, right });
            list.Location = new Point(S(8), S(38)); list.Size = new Size(S(326), S(436)); Place(add, 12, 488, 318); left.Controls.AddRange(new Control[] { list, add });

            name.Location = new Point(S(18), S(46)); name.Width = S(480); name.Font = Theme.Title; name.BorderStyle = BorderStyle.None; name.BackColor = Theme.Card; name.ForeColor = Theme.Text; name.MaxLength = Profiles.MaxName; name.AccessibleName = "Profile name";
            Note(status, 15, 84, 660, 18); Note(note, 15, 432, 530, 34);
            summary = new ProfileSummary(all) { Location = new Point(S(18), S(116)), Size = new Size(S(664), S(306)) };
            Place(use, 552, 40, 132); Place(keep, 552, 428, 132); Place(copy, 14, 488, 110); Place(delete, 130, 488, 110);
            Note(gamesHead, 361, 356, 200, 20); gamesHead.Font = Theme.Head; gamesHead.ForeColor = Theme.Text; gamesHead.Text = "Switch on with a game"; Note(gamesText, 361, 380, 190, 34); gamesText.AutoEllipsis = true; Place(games, 552, 372, 132); games.Click += delegate { ChooseGames(); };
            right.Controls.AddRange(new Control[] { gamesHead, gamesText, games, name, status, note, summary, use, keep, copy, delete });
            right.Paint += delegate(object o, PaintEventArgs e) { if (!name.ReadOnly) using (var p = new Pen(name.Focused ? Theme.Accent : Theme.Line, S(1))) e.Graphics.DrawLine(p, name.Left, name.Bottom + S(3), name.Right, name.Bottom + S(3)); };

            list.Changed += delegate { problem = null; ShowSelected(); }; list.Activated = delegate { if (use.Visible) UseSelected(); };
            use.Click += delegate { UseSelected(); }; add.Click += delegate { Add(); }; copy.Click += delegate { Duplicate(); }; delete.Click += delegate { Delete(); };
            keep.Click += delegate { Profiles.Save(list.Selected.Name, Merge(list.Selected.Values, Now())); Changed(list.Selected.Name); };
            name.GotFocus += delegate { right.Invalidate(); };
            name.LostFocus += delegate { Rename(); right.Invalidate(); };
            name.TextChanged += delegate { if (!filling && problem != null) { problem = null; ShowStatus(); } };
            name.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Rename(); if (problem == null) list.Focus(); }
                if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; problem = null; name.Modified = false; ShowSelected(); list.Focus(); }
            };
        }

        static void Place(Control c, int x, int y, int w) { c.Location = new Point(S(x), S(y)); c.Size = new Size(S(w), S(36)); }
        static void Note(Label l, int x, int y, int w, int h) { l.Location = new Point(S(x), S(y)); l.Size = new Size(S(w), S(h)); l.Font = Theme.Small; l.ForeColor = Theme.Muted; l.BackColor = Color.Transparent; l.UseMnemonic = false; }

        /// <summary>Reads GG's configurations and shows the active profile.</summary>
        public void Open()
        {
            gg = new List<GgConfig>(); ggProblem = problem = null;
            if (File.Exists(GgConfigs.Database)) try { gg = GgConfigs.Read(GgConfigs.Database); } catch (Exception e) { ggProblem = "SteelSeries GG: " + e.Message; }
            Visible = true; BringToFront(); Reload(null); list.Focus();
        }

        /// <summary>Fills the list again. Without a name the selection stays, or goes to the active profile.</summary>
        public void Reload(string select)
        {
            if (!Visible) return;
            string active = Profiles.Active; add.Enabled = active != null || Now().Count > 0; var was = list.Selected; var rows = new List<ProfileList.Row>(); int at = -1;
            foreach (string n in Profiles.Names()) { var v = Profiles.Load(n); rows.Add(new ProfileList.Row { Name = n, Values = v, Active = n == active, Detail = Detail(v) }); }
            if (gg.Count > 0 || ggProblem != null) rows.Add(new ProfileList.Row { Name = ggProblem ?? "Found in SteelSeries GG" });
            foreach (var c in gg) rows.Add(new ProfileList.Row { Name = c.Name, Values = c.Values, Gg = c, Detail = Detail(c.Values) });
            if (select == null && was != null && was.Gg != null) at = rows.FindIndex(delegate(ProfileList.Row r) { return r.Gg == was.Gg; });
            else { string want = select ?? (was != null ? was.Name : active); at = rows.FindIndex(delegate(ProfileList.Row r) { return r.Gg == null && r.Values != null && r.Name == want; }); }
            if (at < 0) at = rows.FindIndex(delegate(ProfileList.Row r) { return r.Active; });
            list.Fill(rows, at < 0 && rows.Count > 0 && rows[0].Values != null ? 0 : at); ShowSelected();
        }

        string Detail(Dictionary<Adjustable, int> v)
        {
            var s = new List<string>(); int x;
            if (v.TryGetValue(Setting.Equalizer, out x)) s.Add(all.Find(delegate(Named n) { return n.Setting == Setting.Equalizer; }).Say(x));
            if (v.TryGetValue(Setting.Sidetone, out x)) s.Add(x == 0 ? "Sidetone off" : "Sidetone " + x);
            if (v.TryGetValue(DtsSetting.Power, out x)) s.Add(x == 1 ? "DTS on" : "DTS off");
            return string.Join("  ·  ", s.ToArray());
        }

        void ShowSelected()
        {
            var r = list.Selected; right.Visible = r != null; if (r == null) return;
            bool mine = r.Gg == null, drift = false; Dictionary<Adjustable, int> compare;
            if (r.Active) { compare = Now(); drift = ProfileSummary.Differ(r.Values, compare); } else { string a = Profiles.Active; compare = a == null ? null : Profiles.Load(a); }
            if (!Editing || name.ReadOnly) {   // a refresh must not disturb typing
                filling = true; name.Text = r.Name; filling = false;
            }
            name.ReadOnly = !mine; name.TabStop = mine; use.Text = !mine ? "Import" : r.Active ? "Apply again" : "Use profile"; use.Visible = !r.Active || drift; keep.Visible = drift; copy.Visible = delete.Visible = mine;
            delete.Enabled = Profiles.Names().Length > 1;
            summary.Show(r.Values, compare); gamesHead.Visible = gamesText.Visible = games.Visible = mine; if (mine) ShowGames(r.Name);
            note.Text = drift ? "The headset has other values than this profile, shown in color. They were changed outside this app, for example at the base station."
                : !mine && r.Gg.OwnCurve ? "The equalizer curve drawn in GG cannot be imported." : !r.Active && ProfileSummary.Differ(r.Values, compare) ? "Values in color differ from the active profile." : "";
            ShowStatus(); right.Invalidate();
        }

        void ShowStatus()
        {
            var r = list.Selected; status.ForeColor = problem != null ? Theme.AccentLight : Theme.Muted;
            status.Text = problem ?? (r.Gg != null ? "A configuration from SteelSeries GG. Import it to use it here." : r.Active ? "Active. Every change you make in the settings is saved here automatically." : "Not in use. Click the name to change it.");
        }

        void ShowGames(string profile)
        {
            string[] g = Games.Of(profile);
            gamesText.Text = g.Length == 0 ? "No game chosen" : string.Join(", ", g) + (Options.Background ? "" : "\nOnly while this window is open");
        }

        // Click a program to add it, click it again to remove it.
        void ChooseGames()
        {
            string profile = list.Selected.Name; string[] mine = Games.Of(profile); var m = Picker.Menu(Theme.Small);
            foreach (string x in mine) { string g = x; m.Items.Add(new ToolStripMenuItem("Remove " + g.Replace("&", "&&"), null, delegate { Give(g, null); }) { ForeColor = Theme.AccentLight }); }
            if (mine.Length > 0) m.Items.Add(new ToolStripSeparator());
            foreach (var x in GameWatch.Running())
            {
                string g = x.Key, title = x.Value.Length > 40 ? x.Value.Substring(0, 40) + "…" : x.Value, other = Games.ProfileFor(g); if (Games.Same(other, profile)) continue;
                m.Items.Add(new ToolStripMenuItem((g + "   " + title + (other == null ? "" : "   (now " + other + ")")).Replace("&", "&&"), null, delegate { Give(g, profile); }) { ForeColor = Theme.Text });
            }
            m.Items.Add(new ToolStripSeparator()); m.Items.Add(new ToolStripMenuItem("Another program…", null, delegate { Browse(profile); }) { ForeColor = Theme.Text });
            m.Closed += delegate { BeginInvoke((Action)m.Dispose); }; m.Show(games, 0, games.Height);
        }
        void Browse(string profile)
        {
            using (var d = new OpenFileDialog { Title = "Choose the program of the game", Filter = "Programs (*.exe)|*.exe", DereferenceLinks = true })
                if (d.ShowDialog(FindForm()) == DialogResult.OK) Give(Path.GetFileName(d.FileName), profile);
        }
        void Give(string program, string profile) { Games.Assign(program, profile); Changed(null); }

        bool Editing { get { return name.Focused && name.Modified; } }

        void Rename()
        {
            var r = list.Selected; string to = name.Text.Trim(); if (r == null || r.Gg != null || name.ReadOnly || to == r.Name) { problem = null; if (r != null) { filling = true; name.Text = r.Name; filling = false; name.Modified = false; ShowStatus(); } return; }
            problem = Profiles.Problem(to, r.Name);
            if (problem != null) { if (!name.Focused) { filling = true; name.Text = r.Name; filling = false; } ShowStatus(); return; }
            name.Modified = false; Profiles.Rename(r.Name, to); Changed(to);
        }

        void UseSelected()
        {
            var r = list.Selected; if (r == null) return;
            if (r.Gg == null) { Use(r.Name); Reload(null); return; }
            string n = Profiles.Unique(r.Name); Profiles.Save(n, r.Values); Changed(n);
        }

        // The new profile starts with the current settings and is active, so whatever is changed next goes into it.
        void Add() { string n = Profiles.Unique("New profile"), a = Profiles.Active; Profiles.Save(n, Merge(a == null ? null : Profiles.Load(a), Now())); Profiles.Active = n; Changed(n); EditName(); }
        void Duplicate() { string n = Profiles.Unique(list.Selected.Name); Profiles.Save(n, list.Selected.Values); Changed(n); EditName(); }
        void EditName() { name.Focus(); name.SelectAll(); }

        void Delete()
        {
            var r = list.Selected; string next = r.Active ? Array.Find(Profiles.Names(), delegate(string x) { return x != r.Name; }) : null;
            if (!Ask.Confirm(FindForm(), "Delete profile", "Delete the profile \"" + r.Name + "\"?" + (next == null ? "" : " \"" + next + "\" is used instead."), "Delete")) return;
            if (next != null) Use(next);
            if (next != null && Profiles.Active != next) return;   // the base station is missing: keep the profile
            Profiles.Delete(r.Name); Changed(next ?? Profiles.Active);
        }

        void Changed(string select) { problem = null; Reload(select); Stored(); }

        static Dictionary<Adjustable, int> Merge(Dictionary<Adjustable, int> old, Dictionary<Adjustable, int> now)
        {
            var r = old == null ? new Dictionary<Adjustable, int>() : new Dictionary<Adjustable, int>(old); foreach (var x in now) r[x.Key] = x.Value; return r;
        }
    }
}
