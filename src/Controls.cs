using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace ArctisSlim
{
    static class Theme
    {
        public static readonly Color Text = Color.FromArgb(233, 235, 239), Muted = Color.FromArgb(150, 157, 170);
        /// <summary>The dark surfaces are the same in every theme.</summary>
        public static readonly Color Back = Color.FromArgb(18, 20, 24), Card = Color.FromArgb(27, 30, 36), Line = Color.FromArgb(58, 63, 73), Edge = Color.FromArgb(40, 44, 53);
        public static Color Accent, AccentLight, AccentDark;

        public static readonly string[] Names = { "Orange", "Purple", "Blue", "Teal", "Pink", "Red" };
        static readonly int[,] Accents = { { 0xFF6A2B, 0xFF9E54, 0xCE4216 }, { 0x9B5CFF, 0xC79AFF, 0x6A32D0 }, { 0x3884FF, 0x78B8FF, 0x1C58D0 }, { 0x14AAA5, 0x5EDCD2, 0x0A7878 }, { 0xF04896, 0xFF8CBE, 0xB6246C }, { 0xEC4040, 0xFF8276, 0xAE2028 } };
        public static int Current { get; private set; }
        public static Color AccentOf(int theme, int shade) { return Color.FromArgb(255, Color.FromArgb(Accents[theme, shade])); }

        static Theme() { Use(0); }

        /// <summary>Switches the accent color. Open windows only have to be drawn again.</summary>
        public static void Use(int theme)
        {
            if (theme < 0 || theme >= Names.Length) theme = 0;
            Current = theme; Accent = AccentOf(theme, 0); AccentLight = AccentOf(theme, 1); AccentDark = AccentOf(theme, 2);
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
        /// <summary>Dark, with round corners. The thin line around it only stays for a dialog, which would blend into the window behind it. Windows 10 ignores what it does not know.</summary>
        public static void Frame(IntPtr window, bool dialog) { int dark = 1, round = 2, line = dialog ? ColorTranslator.ToWin32(Mix(Line, Muted, 0.35f)) : -2; DwmSetWindowAttribute(window, 20, ref dark, 4); DwmSetWindowAttribute(window, 33, ref round, 4); DwmSetWindowAttribute(window, 34, ref line, 4); }

        public static float Scale = 1f;
        public static int S(int v) { return (int)Math.Round(v * Scale); }
        public static readonly Font Body = new Font("Segoe UI", 9.5f), Small = new Font("Segoe UI", 8.5f), Title = new Font("Segoe UI Semibold", 15f), Head = new Font("Segoe UI Semibold", 9.5f);

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
        public static void Fill(Graphics g, Color c, RectangleF r, float radius) { using (var p = Round(r, radius)) using (var b = new SolidBrush(c)) g.FillPath(b, p); }
        public static Color Mix(Color a, Color b, float t) { t = Math.Max(0, Math.Min(1, t)); return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }

        /// <summary>A filled shape that runs from one color to the other, left to right.</summary>
        public static void Fill(Graphics g, Color from, Color to, RectangleF r, float radius)
        {
            using (var p = Round(r, radius)) using (var b = new LinearGradientBrush(RectangleF.Inflate(r, 1, 1), from, to, LinearGradientMode.Horizontal)) g.FillPath(b, p);
        }

        /// <summary>Soft light around a point.</summary>
        public static void Glow(Graphics g, Color c, float x, float y, float radius, float strength)
        {
            if (strength <= 0.01f) return;
            using (var p = new GraphicsPath())
            {
                p.AddEllipse(x - radius, y - radius, 2 * radius, 2 * radius);
                using (var b = new PathGradientBrush(p) { CenterPoint = new PointF(x, y), CenterColor = Color.FromArgb((int)(210 * Math.Min(1, strength)), c), SurroundColors = new[] { Color.FromArgb(0, c) } }) g.FillPath(b, p);
            }
        }

        /// <summary>Soft light around a bar, built from a few faint layers.</summary>
        public static void Halo(Graphics g, Color c, RectangleF r, float size, float strength)
        {
            for (int i = 3; i >= 1 && strength > 0.01f; i--) { var o = RectangleF.Inflate(r, size * i / 3, size * i / 3); Fill(g, Color.FromArgb((int)(34 * Math.Min(1, strength)), c), o, o.Height / 2); }
        }

        public static void Stroke(Graphics g, Color c, RectangleF r, float radius) { using (var p = Round(r, radius)) using (var n = new Pen(c, Math.Max(1f, Scale))) g.DrawPath(n, p); }
    }

    /// <summary>Base of the hand-drawn inputs: a value, a change event and keyboard focus.</summary>
    abstract class Input : Control
    {
        int value = -1; float light, position; bool over; Timer motion;
        public event Action<int> Changed;
        protected Input()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            TabStop = true; BackColor = Theme.Card; ForeColor = Theme.Text; Font = Theme.Small;
        }
        /// <summary>-1 while unknown. Setting it does not raise Changed.</summary>
        public int Value { get { return value; } set { if (this.value != value) { this.value = value; Animate(); Invalidate(); } } }
        protected void Pick(int v) { if (v == value) return; Value = v; if (Changed != null) Changed(v); }

        // ---- motion: a timer runs only until everything has arrived, so an idle window costs nothing
        /// <summary>0 at rest, 1 while the mouse is over the control.</summary>
        protected float Light { get { return Enabled ? light : 0; } }
        /// <summary>Follows <see cref="Target"/> smoothly.</summary>
        protected float Position { get { return position; } }
        protected virtual float Target { get { return 0; } }
        void Animate()
        {
            if (!IsHandleCreated || !Visible) { position = Target; return; }
            if (motion == null)
            {
                motion = new Timer { Interval = 15 };
                motion.Tick += delegate
                {
                    float l = over ? 1 : 0, t = Target;
                    light += (l - light) * 0.25f; position += (t - position) * 0.35f;
                    if (Math.Abs(l - light) < 0.02f) light = l; if (Math.Abs(t - position) < 0.003f) position = t;
                    if (light == l && position == t) motion.Stop();
                    Invalidate();
                };
            }
            motion.Start();
        }
        /// <summary>Skips the motion, for a slider that is being dragged.</summary>
        protected void Arrive() { position = Target; Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Animate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; Animate(); }
        protected override void Dispose(bool all) { if (all && motion != null) motion.Dispose(); base.Dispose(all); }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected Color On { get { return Enabled && value >= 0 ? Theme.Accent : Theme.Line; } }
        /// <summary>A value in words, for the profile view.</summary>
        public virtual string Say(int v) { return v == 1 ? "On" : "Off"; }
        protected bool ShowFocus { get { return Focused && ShowFocusCues; } }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; Draw(e.Graphics); base.OnPaint(e); }
        protected abstract void Draw(Graphics g);
    }

    sealed class Slider : Input
    {
        readonly int min, max, step;
        /// <summary>Fills from the middle, for a balance.</summary>
        public bool FromMiddle;
        public Slider(int min, int max, int step) { this.min = min; this.max = max; this.step = step; Height = Theme.S(28); Cursor = Cursors.Hand; }
        float R { get { return Theme.S(7); } }
        void FromMouse(int x)
        {
            float t = Math.Max(0, Math.Min(1, (x - R) / (Width - 2 * R)));
            Pick(min + (int)Math.Round(t * (max - min) / step) * step); Arrive();
        }
        protected override float Target { get { return Value < 0 ? (FromMiddle ? 0.5f : 0) : Math.Max(0, Math.Min(1, (Value - min) / (float)(max - min))); } }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) FromMouse(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left) FromMouse(e.X); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); if (Value < 0) return;
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) Pick(Math.Max(min, Value - step));
            if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) Pick(Math.Min(max, Value + step));
        }
        protected override void Draw(Graphics g)
        {
            float cy = Height / 2f, h = Theme.S(4), w = Width - 2 * R, t = Position;
            Theme.Fill(g, Theme.Line, new RectangleF(R, cy - h / 2, w, h), h / 2);
            if (Value < 0) return;
            float x = R + w * t, from = FromMiddle ? R + w / 2 : R;
            if (Math.Abs(x - from) >= h)
            {
                var bar = new RectangleF(Math.Min(x, from), cy - h / 2, Math.Abs(x - from), h);
                if (Enabled) { Theme.Halo(g, Theme.Accent, bar, Theme.S(6), 0.55f + 0.45f * Light); Theme.Fill(g, x > from ? Theme.AccentDark : Theme.AccentLight, x > from ? Theme.AccentLight : Theme.AccentDark, bar, h / 2); }
                else Theme.Fill(g, Theme.Line, bar, h / 2);
            }
            if (FromMiddle) Theme.Fill(g, Theme.Muted, new RectangleF(R + w / 2 - h / 4, cy - Theme.S(5), h / 2, Theme.S(10)), h / 4);
            if (Enabled) Theme.Glow(g, Theme.Accent, x, cy, Theme.S(14), 0.55f + 0.45f * Light);
            using (var b = new SolidBrush(Enabled ? Theme.Text : Theme.Muted)) g.FillEllipse(b, x - R, cy - R, 2 * R, 2 * R);
            if (Enabled) { float d = R * (0.42f + 0.16f * Light); using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, x - d, cy - d, 2 * d, 2 * d); }
            if (ShowFocus) using (var p = new Pen(Theme.Accent, Theme.S(2))) g.DrawEllipse(p, x - R, cy - R, 2 * R, 2 * R);
        }
    }

    /// <summary>One dot per color theme, the current one ringed.</summary>
    sealed class Swatches : Input
    {
        public Swatches() { Size = new Size(Theme.S(24) * Theme.Names.Length, Theme.S(26)); Cursor = Cursors.Hand; BackColor = Theme.Back; AccessibleName = "Color theme"; }
        protected override float Target { get { return Math.Max(0, Value); } }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) Pick(Math.Max(0, Math.Min(Theme.Names.Length - 1, e.X / Theme.S(24)))); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left && Value > 0) Pick(Value - 1);
            if (e.KeyCode == Keys.Right && Value < Theme.Names.Length - 1) Pick(Value + 1);
        }
        protected override void Draw(Graphics g)
        {
            float w = Theme.S(24), cy = Height / 2f, r = Theme.S(5), ring = Theme.S(8), x = w * (Position + 0.5f);
            Theme.Glow(g, Theme.Accent, x, cy, Theme.S(12), 0.6f + 0.4f * Light);
            for (int i = 0; i < Theme.Names.Length; i++) using (var b = new SolidBrush(Theme.AccentOf(i, 0))) g.FillEllipse(b, w * (i + 0.5f) - r, cy - r, 2 * r, 2 * r);
            using (var p = new Pen(ShowFocus ? Theme.AccentLight : Theme.Text, 1.5f * Theme.Scale)) g.DrawEllipse(p, x - ring, cy - ring, 2 * ring, 2 * ring);
        }
    }

    sealed class Toggle : Input
    {
        public Toggle() { Size = new Size(Theme.S(46), Theme.S(30)); Cursor = Cursors.Hand; }
        protected override float Target { get { return Value == 1 ? 1 : 0; } }
        void Flip() { if (Value >= 0) Pick(Value == 0 ? 1 : 0); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); Flip(); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) Flip(); }
        protected override void Draw(Graphics g)
        {
            float m = Theme.S(5), t = Position; var r = new RectangleF(m, m, Width - 2 * m, Height - 2 * m);
            if (Enabled) Theme.Halo(g, Theme.Accent, r, Theme.S(5), t * (0.7f + 0.3f * Light));
            var off = Theme.Mix(Theme.Line, Theme.Muted, 0.35f * Light);
            if (Enabled) Theme.Fill(g, Theme.Mix(off, Theme.AccentDark, t), Theme.Mix(off, Theme.AccentLight, t), r, r.Height / 2); else Theme.Fill(g, Theme.Line, r, r.Height / 2);
            float d = r.Height - Theme.S(6), pad = Theme.S(3);
            using (var b = new SolidBrush(Value < 0 ? Theme.Muted : Theme.Text)) g.FillEllipse(b, r.X + pad + (r.Width - 2 * pad - d) * t, r.Y + pad, d, d);
            if (ShowFocus) Theme.Stroke(g, Theme.Text, r, r.Height / 2);
        }
    }

    /// <summary>Shows a level from 0 to 1 on a decibel scale.</summary>
    sealed class Meter : Control
    {
        float shown;
        public Meter() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); TabStop = false; BackColor = Theme.Card; AccessibleName = "Microphone level"; }
        public void Show(float level)
        {
            float v = level <= 0.001f ? 0 : (float)(1 + Math.Log10(level) / 3);   // -60 dB to 0 dB
            if (Math.Abs(v - shown) > 0.004f) { shown = v; Invalidate(); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; var r = new RectangleF(0, 0, Width - 1, Height - 1);
            Theme.Fill(e.Graphics, Theme.Line, r, r.Height / 2);
            if (shown > 0.02f) Theme.Fill(e.Graphics, Color.FromArgb(92, 200, 130), shown > 0.85f ? Theme.Accent : Theme.AccentLight, new RectangleF(0, 0, Math.Max(r.Height, r.Width * Math.Min(1, shown)), r.Height), r.Height / 2);
        }
    }

    /// <summary>A thin bar for a download or an installation, visible only while one runs.</summary>
    sealed class Progress : Control
    {
        int percent;
        public Progress() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); TabStop = false; BackColor = Theme.Card; Visible = false; AccessibleRole = AccessibleRole.ProgressBar; AccessibleName = "Progress"; }
        /// <summary>Shows 0 to 100, or hides the bar for a negative value.</summary>
        public void Show(int value) { Visible = value >= 0; if (value == percent) return; percent = value; AccessibleDescription = value + " %"; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; var r = new RectangleF(0, 0, Width - 1, Height - 1); Theme.Fill(e.Graphics, Theme.Line, r, r.Height / 2);
            if (percent > 0) Theme.Fill(e.Graphics, Theme.AccentDark, Theme.AccentLight, new RectangleF(0, 0, Math.Max(r.Height, r.Width * Math.Min(100, percent) / 100), r.Height), r.Height / 2);
        }
    }

    /// <summary>A row of options, one selected. Values map options to what the station expects.</summary>
    sealed class Segments : Input
    {
        readonly string[] names; readonly int[] values;
        public Segments(string[] names, int[] values) { this.names = names; this.values = values; Height = Theme.S(28); Cursor = Cursors.Hand; }
        public override string Say(int v) { int i = Array.IndexOf(values, v); return i < 0 ? v.ToString() : names[i]; }
        protected override float Target { get { return Math.Max(0, Array.IndexOf(values, Value)); } }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) Pick(values[Math.Max(0, Math.Min(names.Length - 1, e.X * names.Length / Math.Max(1, Width)))]);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); int i = Array.IndexOf(values, Value);
            if (e.KeyCode == Keys.Left && i > 0) Pick(values[i - 1]);
            if (e.KeyCode == Keys.Right && i >= 0 && i < values.Length - 1) Pick(values[i + 1]);
        }
        protected override void Draw(Graphics g)
        {
            var all = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.Fill(g, Theme.Back, all, Theme.S(6));
            float w = all.Width / names.Length;
            if (Array.IndexOf(values, Value) >= 0)
            {
                var pill = RectangleF.Inflate(new RectangleF(all.X + Position * w, all.Y, w, all.Height), -Theme.S(2), -Theme.S(2));
                Theme.Fill(g, Enabled ? Theme.Line : Theme.Card, pill, Theme.S(5));
                if (Enabled) { var bar = new RectangleF(pill.X + pill.Width / 2 - Theme.S(10), pill.Bottom - Theme.S(3), Theme.S(20), Theme.S(2)); Theme.Halo(g, Theme.Accent, bar, Theme.S(4), 0.8f + 0.2f * Light); Theme.Fill(g, Theme.AccentDark, Theme.AccentLight, bar, Theme.S(1)); }
            }
            for (int i = 0; i < names.Length; i++)
            {
                var r = new RectangleF(all.X + i * w, all.Y, w, all.Height); bool sel = values[i] == Value;
                TextRenderer.DrawText(g, names[i], Font, Rectangle.Round(r), sel ? Theme.Text : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            if (ShowFocus) Theme.Stroke(g, Theme.Accent, all, Theme.S(6));
        }
    }

    /// <summary>A compact drop-down for longer option lists.</summary>
    sealed class Picker : Input
    {
        readonly string[] names;
        public Picker(string[] names) { this.names = names; Height = Theme.S(28); Cursor = Cursors.Hand; }
        public override string Say(int v) { return v < names.Length ? names[v] : "Preset " + v; }
        /// <summary>An empty menu in the look of the app.</summary>
        public static ContextMenuStrip Menu(Font font) { return new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new Dark()), ShowImageMargin = false, Font = font, ForeColor = Theme.Text }; }
        void Open()
        {
            var m = Menu(Font);
            for (int i = 0; i < names.Length; i++)
            {
                int v = i;
                var it = new ToolStripMenuItem(names[i]) { ForeColor = i == Value ? Theme.Accent : Theme.Text, AutoSize = false, Size = new Size(Width - 2, Theme.S(26)) };
                it.Click += delegate { Pick(v); }; m.Items.Add(it);
            }
            m.Closed += delegate { BeginInvoke((Action)m.Dispose); };
            m.Show(this, 0, Height);
        }
        protected override void OnClick(EventArgs e) { base.OnClick(e); if (Value >= 0) Open(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); if (Value < 0) return;
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) Open();
            if (e.KeyCode == Keys.Up && Value > 0) Pick(Value - 1);
            if (e.KeyCode == Keys.Down && Value < names.Length - 1) Pick(Value + 1);
        }
        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.Fill(g, Theme.Back, r, Theme.S(6)); if (Light > 0) Theme.Stroke(g, Theme.Mix(Theme.Back, Theme.Accent, 0.7f * Light), r, Theme.S(6)); if (ShowFocus) Theme.Stroke(g, Theme.Accent, r, Theme.S(6));
            string t = Value < 0 ? "" : Say(Value);
            TextRenderer.DrawText(g, t, Font, new Rectangle(Theme.S(10), 0, Width - Theme.S(34), Height), Enabled ? Theme.Text : Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            float x = Width - Theme.S(18), y = Height / 2f - Theme.S(2), a = Theme.S(4);
            using (var p = new Pen(Theme.Muted, Theme.S(2))) g.DrawLines(p, new[] { new PointF(x - a, y), new PointF(x, y + a), new PointF(x + a, y) });
        }
        sealed class Dark : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
            public override Color MenuBorder { get { return Theme.Line; } }
            public override Color MenuItemBorder { get { return Theme.Line; } }
            public override Color MenuItemSelected { get { return Theme.Line; } }
        }
    }

    /// <summary>Glows in the accent color when it offers something, and stays quiet for a plain "Check".</summary>
    sealed class FlatButton : Button
    {
        bool over, down;
        /// <summary>For an action nobody should be drawn to.</summary>
        public bool Quiet;
        public FlatButton(string text)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Text = text; ForeColor = Theme.Text; Font = Theme.Small; Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Parent is Card ? Theme.Card : Theme.Back); g.SmoothingMode = SmoothingMode.AntiAlias;
            bool offer = Enabled && !Quiet && Text != "Check"; float m = Theme.S(4); var r = new RectangleF(m, m, Width - 2 * m - 1, Height - 2 * m - 1);
            if (offer) { for (int i = 3; i >= 1; i--) Theme.Fill(g, Color.FromArgb(over ? 44 : 28, Theme.Accent), RectangleF.Inflate(r, m * i / 3, m * i / 3), Theme.S(8)); Theme.Fill(g, down ? Theme.AccentDark : Theme.Mix(Theme.AccentDark, Theme.Accent, over ? 0.8f : 0.4f), down ? Theme.Accent : over ? Theme.AccentLight : Theme.Accent, r, Theme.S(6)); }
            else { Theme.Fill(g, !Enabled ? Theme.Edge : Theme.Mix(Theme.Line, Theme.Muted, down ? 0.4f : over ? 0.2f : 0), r, Theme.S(6)); if (over && Enabled) Theme.Stroke(g, Theme.Accent, r, Theme.S(6)); }
            if (Focused && ShowFocusCues) Theme.Stroke(g, Theme.Text, r, Theme.S(6));
            TextRenderer.DrawText(g, Text, Font, Rectangle.Round(r), Enabled ? Theme.Text : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    sealed class Card : Panel
    {
        readonly string title;
        public string Title { get { return title; } }
        public Card(string title) { this.title = title; DoubleBuffered = true; BackColor = Theme.Back; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Theme.Fill(e.Graphics, Theme.Card, new RectangleF(0, 0, Width - 1, Height - 1), Theme.S(10));
            Theme.Stroke(e.Graphics, Theme.Edge, new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), Theme.S(10));
            var mark = new RectangleF(Theme.S(16), Theme.S(14), Theme.S(3), Theme.S(13)); Theme.Halo(e.Graphics, Theme.Accent, mark, Theme.S(4), 0.8f); Theme.Fill(e.Graphics, Theme.Accent, mark, Theme.S(2));
            TextRenderer.DrawText(e.Graphics, title, Theme.Head, new Point(Theme.S(26), Theme.S(12)), Theme.Text, TextFormatFlags.NoPadding);
        }
    }
}
