using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ArctisSlim
{
    /// <summary>The icons under the title: headset connection, its battery, and the battery in the station's charger.</summary>
    sealed class Indicators : Control
    {
        static readonly Color Good = Color.FromArgb(92, 200, 130);
        Status s = new Status(); string message = "";

        public Indicators()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            TabStop = false; BackColor = Theme.Back; Font = Theme.Body; AccessibleRole = AccessibleRole.StaticText;
        }

        /// <summary>Shows a message instead of the icons unless it is null.</summary>
        public void Show(Status status, string text)
        {
            s = status; message = text; AccessibleName = Text = text ?? HeadsetText + ", " + BatteryText + ", " + SpareText; Invalidate();
        }

        string HeadsetText { get { return s.HeadsetOn ? "Headset connected" : "Headset off"; } }
        string BatteryText { get { return !s.HeadsetOn || s.Battery < 0 ? "Battery unknown" : s.Battery == 0 ? "Battery empty" : "Battery " + s.Battery + " of 4"; } }
        string SpareText { get { return !s.SpareInCharger ? "Charger empty" : s.SpareCharging ? "Spare charging, " + s.Spare + " of 4" : "Spare fully charged"; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            if (message != null) { Write(g, message, 0, Theme.Accent); return; }
            int x = 0;
            Headphones(g, x, s.HeadsetOn); x = Write(g, HeadsetText, x + Theme.S(27), s.HeadsetOn ? Theme.Text : Theme.Muted) + Theme.S(24);
            bool known = s.HeadsetOn && s.Battery >= 0;
            Battery(g, x, known ? s.Battery : 0, known, s.Battery <= 1 ? Theme.Accent : Theme.Text); x = Write(g, BatteryText, x + Theme.S(37), known ? Theme.Text : Theme.Muted) + Theme.S(24);
            Battery(g, x, s.Spare, s.SpareInCharger, s.SpareCharging ? Theme.Muted : Good);
            if (s.SpareCharging) Bolt(g, x + Theme.S(12)); else if (s.SpareInCharger) Plug(g, x + Theme.S(30));
            Write(g, SpareText, x + Theme.S(s.SpareInCharger && !s.SpareCharging ? 52 : 37), s.SpareInCharger ? Theme.Text : Theme.Muted);
        }

        int Write(Graphics g, string t, int x, Color c)
        {
            TextRenderer.DrawText(g, t, Font, new Rectangle(x, 0, Width - x, Height), c, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return x + TextRenderer.MeasureText(g, t, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
        }

        void Headphones(Graphics g, int x, bool on)
        {
            float u = Theme.Scale, y = Height / 2f - 9 * u; var c = on ? Good : Theme.Muted;
            using (var p = new Pen(c, 2 * u)) g.DrawArc(p, x + 2 * u, y + 2 * u, 15 * u, 16 * u, 180, 180);
            Theme.Fill(g, c, new RectangleF(x, y + 9 * u, 5 * u, 8 * u), 2 * u); Theme.Fill(g, c, new RectangleF(x + 14 * u, y + 9 * u, 5 * u, 8 * u), 2 * u);
            if (on) return;
            using (var b = new Pen(Theme.Back, 5 * u)) g.DrawLine(b, x, y + 17 * u, x + 19 * u, y + 1 * u);
            using (var p = new Pen(c, 2 * u)) g.DrawLine(p, x + 1 * u, y + 17 * u, x + 18 * u, y + 1 * u);
        }

        void Battery(Graphics g, int x, int bars, bool present, Color c)
        {
            float u = Theme.Scale, y = Height / 2f - 6.5f * u; var r = new RectangleF(x + u, y, 26 * u, 13 * u);
            using (var path = Theme.Round(r, 3 * u)) using (var p = new Pen(present ? Theme.Text : Theme.Muted, 1.5f * u)) { if (!present) p.DashStyle = DashStyle.Dash; g.DrawPath(p, path); }
            if (!present) return;
            Theme.Fill(g, Theme.Text, new RectangleF(r.Right + 1.5f * u, y + 4 * u, 2 * u, 5 * u), u);
            for (int i = 0; i < bars; i++) Theme.Fill(g, c, new RectangleF(r.X + 3 * u + i * 5.2f * u, y + 3 * u, 4.2f * u, 7 * u), u);
        }

        void Bolt(Graphics g, int x)
        {
            float u = Theme.Scale, y = Height / 2f - 9 * u;
            var b = new[] { new PointF(x + 4.5f * u, y), new PointF(x - 1.5f * u, y + 10 * u), new PointF(x + 1.8f * u, y + 10 * u), new PointF(x - 0.5f * u, y + 18 * u), new PointF(x + 6.5f * u, y + 7.5f * u), new PointF(x + 2.8f * u, y + 7.5f * u) };
            using (var p = new Pen(Theme.Back, 3 * u) { LineJoin = LineJoin.Round }) g.DrawPolygon(p, b);
            using (var f = new SolidBrush(Theme.Accent)) g.FillPolygon(f, b);
        }

        void Plug(Graphics g, int x)
        {
            float u = Theme.Scale, y = Height / 2f;
            using (var p = new Pen(Good, 1.6f * u)) { g.DrawLine(p, x + 2 * u, y, x + 6 * u, y); g.DrawLine(p, x + 11 * u, y - 2.5f * u, x + 14.5f * u, y - 2.5f * u); g.DrawLine(p, x + 11 * u, y + 2.5f * u, x + 14.5f * u, y + 2.5f * u); }
            Theme.Fill(g, Good, new RectangleF(x + 5 * u, y - 4.5f * u, 6 * u, 9 * u), 2.5f * u);
        }
    }
}
