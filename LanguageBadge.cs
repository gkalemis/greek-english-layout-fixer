using System;
using System.Drawing;
using System.Windows.Forms;

namespace LayoutFix
{
    internal sealed class LanguageBadge : Form
    {
        private readonly Font labelFont = new Font("Segoe UI", 10, FontStyle.Bold);
        private readonly Timer lifetime = new Timer { Interval = 2000 };
        private bool greek;

        internal LanguageBadge()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            ClientSize = new Size(45, 28);
            lifetime.Tick += (s, e) => Dismiss();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ExStyle |= 0x08000000 | 0x80 | 0x20; // No activate, tool window, transparent.
                return parameters;
            }
        }

        internal void Display(Point caret, bool isGreek)
        {
            Rectangle screen = Screen.FromPoint(caret).WorkingArea;
            greek = isGreek;
            int x = Math.Max(screen.Left, Math.Min(caret.X + 8, screen.Right - Width));
            int y = caret.Y + 5;
            if (y + Height > screen.Bottom) y = caret.Y - Height - 18;
            Location = new Point(x, Math.Max(screen.Top, y));
            Invalidate();
            if (!Visible) Show();
            lifetime.Stop();
            lifetime.Start();
        }

        internal void Dismiss()
        {
            lifetime.Stop();
            Hide();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.FromArgb(32, 35, 65));
            Color accent = greek ? Color.FromArgb(189, 173, 255) : Color.FromArgb(144, 245, 227);
            var border = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            using (var pen = new Pen(accent)) e.Graphics.DrawRectangle(pen, border);
            TextRenderer.DrawText(e.Graphics, greek ? "ΕΛ" : "EN", labelFont, ClientRectangle,
                accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                lifetime.Dispose();
                labelFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
