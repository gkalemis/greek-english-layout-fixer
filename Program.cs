using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("LayoutFix")]
[assembly: AssemblyDescription("Greek and English keyboard layout correction")]
[assembly: AssemblyVersion("0.1.10.0")]
[assembly: AssemblyInformationalVersion(LayoutFix.ProjectInfo.Version)]

namespace LayoutFix
{
    internal static class Program
    {
        private const string Title = ProjectInfo.Title;

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--self-test") return SelfTest.Run();
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            bool first;
            using (var single = new Mutex(true, @"Local\LayoutFix.UserSession", out first))
            {
                if (!first)
                {
                    MessageBox.Show("Το LayoutFix εκτελείται ήδη δίπλα στο ρολόι.", Title);
                    return 0;
                }
                try
                {
                    string settings = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "LayoutFix", "preferences.tsv");
                    using (var tray = new Tray(new Lexicon(settings),
                        Path.Combine(Path.GetDirectoryName(settings), "options.tsv"))) Application.Run();
                    return 0;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }
        }
    }

    internal sealed class Tray : IDisposable
    {
        private const string Title = ProjectInfo.Title;
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private readonly NotifyIcon icon;
        private readonly System.Drawing.Icon graphic;
        private readonly ContextMenuStrip menu;
        private readonly Keyboard keyboard;

        internal Tray(Lexicon lexicon, string optionsPath)
        {
            Options options = Options.Load(optionsPath);
            keyboard = new Keyboard(lexicon, options);
            menu = new ContextMenuStrip();
            menu.Items.Add(Title).Enabled = false;
            var enabled = (ToolStripMenuItem)menu.Items.Add("Ενεργό");
            enabled.Checked = true;
            enabled.Click += (sender, args) =>
            {
                keyboard.Enabled = !keyboard.Enabled;
                enabled.Checked = keyboard.Enabled;
                icon.Text = keyboard.Enabled ? Title : Title + " (παύση)";
            };

            var autoStart = (ToolStripMenuItem)menu.Items.Add("Εκκίνηση με τα Windows");
            menu.Opening += (sender, args) =>
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
                    autoStart.Checked = key != null && Equals(key.GetValue("LayoutFix"), RunCommand);
            };
            autoStart.Click += (sender, args) =>
            {
                try
                {
                    using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (autoStart.Checked) key.DeleteValue("LayoutFix", false);
                        else key.SetValue("LayoutFix", RunCommand);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            menu.Items.Add("Προσωπικό λεξικό…", null, (sender, args) =>
            {
                bool wasEnabled = keyboard.Enabled;
                keyboard.Enabled = false;
                try
                {
                    using (var form = new PersonalDictionaryForm(lexicon)) form.ShowDialog();
                }
                finally { keyboard.Enabled = wasEnabled; }
            });
            menu.Items.Add("Ρυθμίσεις…", null, (sender, args) =>
            {
                using (var form = new OptionsForm(options))
                {
                    if (form.ShowDialog() != DialogResult.OK) return;
                    try
                    {
                        form.Value.Save(optionsPath);
                        options = form.Value;
                        keyboard.SetOptions(options);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            });
            menu.Items.Add("Γιατί δεν διορθώθηκε;", null, (sender, args) => MessageBox.Show(
                keyboard.Enabled ? keyboard.LastDecision : "Το LayoutFix βρίσκεται σε παύση.",
                "Γιατί δεν διορθώθηκε;", MessageBoxButtons.OK, MessageBoxIcon.Information));
            menu.Items.Add("Συντομεύσεις", null, (sender, args) => MessageBox.Show(
                "Κενό · Αυτόματη διόρθωση, ακόμη και μετά από κόμμα ή τελεία\n" +
                "Ctrl+F9 · Αποθήκευση προσωπικής αντιστοίχισης\n" +
                "F9 · Διόρθωση λέξης πριν ή αμέσως μετά το κενό και αποθήκευση προτίμησης\n" +
                "F10 · Άμεση αναίρεση και εξαίρεση της λέξης\nCtrl+Shift+F8 · Διόρθωση επιλεγμένου κειμένου", Title));
            menu.Items.Add("Περί…", null, (sender, args) =>
            {
                using (var form = new AboutForm(graphic ?? System.Drawing.SystemIcons.Application))
                    form.ShowDialog();
            });
            menu.Items.Add("Έξοδος", null, (sender, args) => Application.Exit());
            graphic = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            icon = new NotifyIcon
            {
                Text = Title,
                Icon = graphic ?? System.Drawing.SystemIcons.Application,
                ContextMenuStrip = menu,
                Visible = true
            };
        }

        private static string RunCommand
        {
            get { return "\"" + Application.ExecutablePath + "\""; }
        }

        public void Dispose()
        {
            keyboard.Dispose();
            icon.Dispose();
            if (graphic != null) graphic.Dispose();
            menu.Dispose();
        }
    }
}






