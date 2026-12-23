using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ArctisSlim
{
    static class Theme
    {
        public static readonly Color Back = Color.FromArgb(18, 20, 24), Card = Color.FromArgb(27, 30, 36), Line = Color.FromArgb(58, 63, 73),
            Text = Color.FromArgb(233, 235, 239), Muted = Color.FromArgb(150, 157, 170), Accent = Color.FromArgb(255, 106, 43);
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
        public static void Stroke(Graphics g, Color c, RectangleF r, float radius) { using (var p = Round(r, radius)) using (var n = new Pen(c, Math.Max(1f, Scale))) g.DrawPath(n, p); }
    }

    /// <summary>Base of the hand-drawn inputs: a value, a change event and keyboard focus.</summary>
    abstract class Input : Control
    {
        int value = -1;
        public event Action<int> Changed;
        protected Input()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            TabStop = true; BackColor = Theme.Card; ForeColor = Theme.Text; Font = Theme.Small;
        }
        /// <summary>-1 while unknown. Setting it does not raise Changed.</summary>
        public int Value { get { return value; } set { if (this.value != value) { this.value = value; Invalidate(); } } }
        protected void Pick(int v) { if (v == value) return; Value = v; if (Changed != null) Changed(v); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected Color On { get { return Enabled && value >= 0 ? Theme.Accent : Theme.Line; } }
        protected bool ShowFocus { get { return Focused && ShowFocusCues; } }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; Draw(e.Graphics); base.OnPaint(e); }
        protected abstract void Draw(Graphics g);
    }

    sealed class Slider : Input
    {
        readonly int min, max, step;
        /// <summary>Fills from the middle, for a balance.</summary>
        public bool FromMiddle;
        public Slider(int min, int max, int step) { this.min = min; this.max = max; this.step = step; Height = Theme.S(22); Cursor = Cursors.Hand; }
        float R { get { return Theme.S(7); } }
        void FromMouse(int x)
        {
            float t = Math.Max(0, Math.Min(1, (x - R) / (Width - 2 * R)));
            Pick(min + (int)Math.Round(t * (max - min) / step) * step);
        }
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
            float cy = Height / 2f, h = Theme.S(4), w = Width - 2 * R, t = Value < 0 ? 0 : Math.Max(0, Math.Min(1, (Value - min) / (float)(max - min)));
            Theme.Fill(g, Theme.Line, new RectangleF(R, cy - h / 2, w, h), h / 2);
            if (Value < 0) return;
            float x = R + w * t, from = FromMiddle ? R + w / 2 : R;
            if (Math.Abs(x - from) >= h) Theme.Fill(g, On, new RectangleF(Math.Min(x, from), cy - h / 2, Math.Abs(x - from), h), h / 2);
            if (FromMiddle) Theme.Fill(g, Theme.Muted, new RectangleF(R + w / 2 - h / 4, cy - Theme.S(5), h / 2, Theme.S(10)), h / 4);
            using (var b = new SolidBrush(Enabled ? Theme.Text : Theme.Muted)) g.FillEllipse(b, x - R, cy - R, 2 * R, 2 * R);
            if (ShowFocus) using (var p = new Pen(Theme.Accent, Theme.S(2))) g.DrawEllipse(p, x - R, cy - R, 2 * R, 2 * R);
        }
    }

    sealed class Toggle : Input
    {
        public Toggle() { Size = new Size(Theme.S(38), Theme.S(22)); Cursor = Cursors.Hand; }
        void Flip() { if (Value >= 0) Pick(Value == 0 ? 1 : 0); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); Flip(); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) Flip(); }
        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            Theme.Fill(g, Value == 1 ? On : Theme.Line, r, r.Height / 2);
            float d = r.Height - Theme.S(6), pad = Theme.S(3);
            using (var b = new SolidBrush(Value < 0 ? Theme.Muted : Theme.Text)) g.FillEllipse(b, Value == 1 ? r.Right - pad - d : r.X + pad, r.Y + pad, d, d);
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
            if (shown > 0.02f) Theme.Fill(e.Graphics, Theme.Accent, new RectangleF(0, 0, Math.Max(r.Height, r.Width * Math.Min(1, shown)), r.Height), r.Height / 2);
        }
    }

    /// <summary>A row of options, one selected. Values map options to what the station expects.</summary>
    sealed class Segments : Input
    {
        readonly string[] names; readonly int[] values;
        public Segments(string[] names, int[] values) { this.names = names; this.values = values; Height = Theme.S(28); Cursor = Cursors.Hand; }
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
            for (int i = 0; i < names.Length; i++)
            {
                var r = new RectangleF(all.X + i * w, all.Y, w, all.Height); bool sel = values[i] == Value;
                if (sel) { r.Inflate(-Theme.S(2), -Theme.S(2)); Theme.Fill(g, Enabled ? Theme.Line : Theme.Card, r, Theme.S(5)); }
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
        void Open()
        {
            var m = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new Dark()), ShowImageMargin = false, Font = Font, ForeColor = Theme.Text };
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
            Theme.Fill(g, Theme.Back, r, Theme.S(6)); if (ShowFocus) Theme.Stroke(g, Theme.Accent, r, Theme.S(6));
            string t = Value < 0 ? "" : Value < names.Length ? names[Value] : "Preset " + Value;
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

    sealed class FlatButton : Button
    {
        public FlatButton(string text)
        {
            Text = text; FlatStyle = FlatStyle.Flat; BackColor = Theme.Line; ForeColor = Theme.Text; Font = Theme.Small; Cursor = Cursors.Hand;
            FlatAppearance.BorderSize = 0; FlatAppearance.MouseOverBackColor = Color.FromArgb(74, 80, 92); FlatAppearance.MouseDownBackColor = Theme.Accent;
        }
    }

    sealed class Card : Panel
    {
        readonly string title;
        public Card(string title) { this.title = title; DoubleBuffered = true; BackColor = Theme.Back; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Theme.Fill(e.Graphics, Theme.Card, new RectangleF(0, 0, Width - 1, Height - 1), Theme.S(10));
            TextRenderer.DrawText(e.Graphics, title, Theme.Head, new Point(Theme.S(16), Theme.S(12)), Theme.Text, TextFormatFlags.NoPadding);
        }
    }
}
