using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace LayoutFix
{
    internal static class ProjectInfo
    {
        internal const string Version = "0.1.10-alpha";
        internal const string Title = "LayoutFix v" + Version;
        internal const string Author = "Καλέμης Γεώργιος";
        internal const string GitHubProfile = "https://github.com/gkalemis";
    }

    internal sealed class AboutForm : Form
    {
        private readonly Bitmap artwork;
        private readonly Font heading;

        internal AboutForm(Icon icon)
        {
            Text = "Περί LayoutFix";
            Icon = icon;
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(460, 224);

            var content = new TableLayoutPanel
            {
                ColumnCount = 2,
                Dock = DockStyle.Fill,
                Padding = new Padding(18)
            };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(content);

            artwork = icon.ToBitmap();
            var logo = new PictureBox
            {
                Image = artwork,
                Size = new Size(52, 52),
                SizeMode = PictureBoxSizeMode.Zoom,
                Margin = new Padding(0, 3, 10, 0)
            };
            content.Controls.Add(logo, 0, 0);

            var description = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false
            };
            content.Controls.Add(description, 1, 0);
            heading = new Font(Font.FontFamily, 17, FontStyle.Bold);
            var title = Line("LayoutFix", 1);
            title.Font = heading;
            description.Controls.Add(title);
            description.Controls.Add(Line("Έκδοση " + ProjectInfo.Version, 10));
            description.Controls.Add(Line("Διόρθωση διάταξης Ελληνικών και Αγγλικών.", 8));
            description.Controls.Add(Line("Δημιουργός της εφαρμογής είναι ο " + ProjectInfo.Author, 4));
            var profile = new LinkLabel
            {
                Text = "github.com/gkalemis",
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 10)
            };
            profile.LinkClicked += (sender, args) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo(ProjectInfo.GitHubProfile) { UseShellExecute = true });
                }
                catch (Win32Exception)
                {
                    MessageBox.Show(this, ProjectInfo.GitHubProfile, Text);
                }
            };
            description.Controls.Add(profile);
            description.Controls.Add(Line("Λεξικά · FrequencyWords (CC BY-SA 4.0)", 0));

            var close = new Button
            {
                Text = "Κλείσιμο",
                AutoSize = true,
                Anchor = AnchorStyles.Right,
                DialogResult = DialogResult.OK,
                Margin = new Padding(0, 6, 0, 0)
            };
            content.Controls.Add(close, 1, 1);
            AcceptButton = close;
            CancelButton = close;
        }

        private static Label Line(string text, int gap)
        {
            return new Label
            {
                Text = text, AutoSize = true, MaximumSize = new Size(344, 0),
                Margin = new Padding(0, 0, 0, gap)
            };
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (!disposing) return;
            artwork.Dispose();
            heading.Dispose();
        }
    }
}
