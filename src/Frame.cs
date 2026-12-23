using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ArctisSlim
{
    /// <summary>
    /// A window without the frame and title bar of Windows. For Windows it still has them, so the shadow, the round corners, the animations, the
    /// taskbar and the menu on Alt+Space keep working. Only the space they would take is given to the content.
    /// </summary>
    class Frameless : Form
    {
        const int NcCalcSize = 0x83, NcHitTest = 0x84, NcActivate = 0x86, NcMouseDown = 0xA1, Caption = 2, Client = 1;

        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();

        /// <summary>The window can be moved by everything above this line that is not a control.</summary>
        protected int Header;
        protected bool Dialog;

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.Frame(Handle, Dialog); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NcCalcSize && m.WParam != IntPtr.Zero) { m.Result = IntPtr.Zero; return; }
            if (m.Msg == NcHitTest)
            {
                long at = m.LParam.ToInt64(); var p = PointToClient(new Point((short)(at & 0xFFFF), (short)(at >> 16 & 0xFFFF)));
                m.Result = (IntPtr)(p.Y < Header ? Caption : Client); return;
            }
            if (m.Msg == NcActivate) m.LParam = (IntPtr)(-1);   // do not draw the title bar over the content
            base.WndProc(ref m);
        }

        /// <summary>To be used instead of ClientSize, which would add the frame that is not there.</summary>
        protected void Fit(int width, int height) { Size = new Size(width, height); }

        /// <summary>Lets a text in the header move the window as well.</summary>
        protected void Grip(params Control[] controls)
        {
            foreach (var c in controls) c.MouseDown += delegate(object o, MouseEventArgs e) { if (e.Button != MouseButtons.Left) return; ReleaseCapture(); SendMessage(Handle, NcMouseDown, (IntPtr)Caption, IntPtr.Zero); };
        }
    }

    /// <summary>Minimizes or closes the window. Not in the tab order, as in every other window: the keyboard has Alt+F4 and Alt+Space.</summary>
    sealed class WindowButton : Control
    {
        readonly bool close; bool over, down;
        public WindowButton(bool close)
        {
            this.close = close; TabStop = false; AccessibleRole = AccessibleRole.PushButton; AccessibleName = close ? "Close" : "Minimize";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); SetStyle(ControlStyles.Selectable, false);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = e.Button == MouseButtons.Left; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
        protected override void OnClick(EventArgs e)
        {
            var mouse = e as MouseEventArgs; if (mouse != null && mouse.Button != MouseButtons.Left) return;
            base.OnClick(e); over = down = false; Invalidate(); var f = FindForm(); if (close) f.Close(); else f.WindowState = FormWindowState.Minimized;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var red = Color.FromArgb(196, 43, 28); g.Clear(!over ? Theme.Back : close ? down ? Theme.Mix(red, Theme.Back, 0.25f) : red : down ? Theme.Edge : Theme.Line);
            float x = Width / 2f, y = Height / 2f, a = Theme.S(5);
            using (var p = new Pen(over ? Color.White : Theme.Muted, Math.Max(1, Theme.Scale)))
                if (close) { g.SmoothingMode = SmoothingMode.AntiAlias; g.DrawLine(p, x - a, y - a, x + a, y + a); g.DrawLine(p, x - a, y + a, x + a, y - a); }
                else g.DrawLine(p, x - a, (int)y, x + a, (int)y);
        }
    }
}
