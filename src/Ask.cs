using System;
using System.Drawing;
using System.Windows.Forms;

namespace ArctisSlim
{
    /// <summary>A small question in the look of the app, for steps that cannot be undone. It starts on Cancel.</summary>
    sealed class Ask : Frameless
    {
        Ask(string title, string text, string yes)
        {
            Dialog = true; Text = title; BackColor = Theme.Back; ForeColor = Theme.Text; Font = Theme.Body; AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = ShowInTaskbar = ShowIcon = false; StartPosition = FormStartPosition.CenterParent;
            int w = Theme.S(430), m = Theme.S(20), inner = w - 2 * m, top = Theme.S(50), y = top + TextRenderer.MeasureText(text, Font, new Size(inner, 0), TextFormatFlags.WordBreak).Height + Theme.S(4);
            var head = new Label { Text = title, Font = Theme.Head, Location = new Point(m, Theme.S(18)), Size = new Size(inner, Theme.S(22)), UseMnemonic = false }; Controls.Add(head); Header = top; Grip(head);
            Controls.Add(new Label { Text = text, Location = new Point(m, top), Size = new Size(inner, y - top), UseMnemonic = false }); y += Theme.S(12);
            int x = w - m;
            foreach (var b in new[] { new FlatButton("Cancel") { Quiet = true, DialogResult = DialogResult.Cancel }, new FlatButton(yes) { Quiet = true, DialogResult = DialogResult.Yes } })
            {
                b.Size = new Size(Math.Max(Theme.S(100), TextRenderer.MeasureText(b.Text, b.Font).Width + Theme.S(32)), Theme.S(36)); x -= b.Width; b.Location = new Point(x, y); x -= Theme.S(6); Controls.Add(b);
                if (b.DialogResult == DialogResult.Cancel) { CancelButton = b; ActiveControl = b; }
            }
            Fit(w, y + Theme.S(36) + m);
        }

        public static bool Confirm(IWin32Window owner, string title, string text, string yes) { using (var a = new Ask(title, text, yes)) { if (owner == null) { a.StartPosition = FormStartPosition.CenterScreen; a.ShowInTaskbar = true; a.Shown += delegate { a.Activate(); }; } return a.ShowDialog(owner) == DialogResult.Yes; } }
    }
}
