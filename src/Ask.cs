using System;
using System.Drawing;
using System.Windows.Forms;

namespace ArctisSlim
{
    /// <summary>A small question in the look of the app, for steps that cannot be undone. It starts on Cancel.</summary>
    sealed class Ask : Form
    {
        Ask(string title, string text, string yes)
        {
            Text = title; BackColor = Theme.Back; ForeColor = Theme.Text; Font = Theme.Body; AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = ShowInTaskbar = ShowIcon = false; StartPosition = FormStartPosition.CenterParent;
            int w = Theme.S(430), m = Theme.S(20), inner = w - 2 * m, y = m + TextRenderer.MeasureText(text, Font, new Size(inner, 0), TextFormatFlags.WordBreak).Height + Theme.S(4);
            Controls.Add(new Label { Text = text, Location = new Point(m, m), Size = new Size(inner, y - m), UseMnemonic = false }); y += Theme.S(12);
            int x = w - m;
            foreach (var b in new[] { new FlatButton("Cancel") { Quiet = true, DialogResult = DialogResult.Cancel }, new FlatButton(yes) { Quiet = true, DialogResult = DialogResult.Yes } })
            {
                b.Size = new Size(Math.Max(Theme.S(100), TextRenderer.MeasureText(b.Text, b.Font).Width + Theme.S(32)), Theme.S(36)); x -= b.Width; b.Location = new Point(x, y); x -= Theme.S(6); Controls.Add(b);
                if (b.DialogResult == DialogResult.Cancel) { CancelButton = b; ActiveControl = b; }
            }
            ClientSize = new Size(w, y + Theme.S(36) + m);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitle(Handle); }

        public static bool Confirm(IWin32Window owner, string title, string text, string yes) { using (var a = new Ask(title, text, yes)) return a.ShowDialog(owner) == DialogResult.Yes; }
    }
}
