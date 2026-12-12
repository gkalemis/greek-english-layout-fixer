using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace LayoutFix
{
    internal enum CorrectionMode { Automatic, Manual, Disabled }

    internal sealed class Options
    {
        private readonly Dictionary<string, CorrectionMode> rules;
        internal readonly bool SwitchLayout;
        internal readonly bool ShowLanguage;

        internal Options(bool switchLayout, IDictionary<string, CorrectionMode> rules, bool showLanguage = true)
        {
            SwitchLayout = switchLayout;
            ShowLanguage = showLanguage;
            this.rules = new Dictionary<string, CorrectionMode>(rules, StringComparer.OrdinalIgnoreCase);
        }

        internal CorrectionMode ForProcess(string process)
        {
            CorrectionMode mode;
            return process != null && rules.TryGetValue(process, out mode) ? mode : CorrectionMode.Automatic;
        }

        internal bool HasRules { get { return rules.Count != 0; } }
        internal IEnumerable<KeyValuePair<string, CorrectionMode>> Rules { get { return rules; } }

        internal static Options Load(string path)
        {
            var rules = new Dictionary<string, CorrectionMode>(StringComparer.OrdinalIgnoreCase);
            bool switchLayout = false;
            bool showLanguage = true;
            if (File.Exists(path))
            {
                foreach (string line in File.ReadLines(path))
                {
                    if (line == "switch-layout\ttrue") switchLayout = true;
                    if (line == "show-language\tfalse") showLanguage = false;
                    string[] parts = line.Split('\t');
                    CorrectionMode mode;
                    string name;
                    if (parts.Length == 3 && parts[0] == "app" && TryProcessName(parts[1], out name) &&
                        Enum.TryParse(parts[2], out mode) && Enum.IsDefined(typeof(CorrectionMode), mode))
                        rules[name] = mode;
                }
            }
            return new Options(switchLayout, rules, showLanguage);
        }

        internal void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var lines = new List<string>
            {
                "switch-layout\t" + (SwitchLayout ? "true" : "false"),
                "show-language\t" + (ShowLanguage ? "true" : "false")
            };
            foreach (var rule in rules) lines.Add("app\t" + rule.Key + "\t" + rule.Value);
            string temp = path + ".tmp";
            File.WriteAllLines(temp, lines, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        internal static bool TryProcessName(string value, out string name)
        {
            name = value.Trim();
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4);
            return name.Length > 0 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }
    }

    internal sealed class OptionsForm : Form
    {
        private static readonly string[] Labels = { "Αυτόματα", "Μόνο χειροκίνητα", "Ανενεργό" };
        private readonly CheckBox switchLayout;
        private readonly CheckBox showLanguage;
        private readonly DataGridView apps;
        internal Options Value { get; private set; }

        internal OptionsForm(Options current)
        {
            Text = "Ρυθμίσεις LayoutFix";
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            ClientSize = new System.Drawing.Size(620, 410);
            MinimumSize = new System.Drawing.Size(555, 325);
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 5 };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);

            switchLayout = new CheckBox
            {
                AutoSize = true, Checked = current.SwitchLayout,
                Text = "Αλλαγή διάταξης μετά τη διόρθωση",
                Margin = new Padding(3, 5, 3, 6)
            };
            layout.Controls.Add(switchLayout);
            showLanguage = new CheckBox
            {
                AutoSize = true, Checked = current.ShowLanguage,
                Text = "Ένδειξη γλώσσας δίπλα στον κέρσορα",
                Margin = new Padding(3, 2, 3, 16)
            };
            layout.Controls.Add(showLanguage);
            layout.Controls.Add(new Label
            {
                AutoSize = true, Text = "Κανόνες ανά εφαρμογή. Γράψε π.χ. chrome.exe ή Code.exe.",
                Margin = new Padding(3, 0, 3, 6)
            });

            apps = new DataGridView
            {
                Dock = DockStyle.Fill, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                RowHeadersVisible = false, MultiSelect = false, AllowUserToResizeRows = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = System.Drawing.SystemColors.Window
            };
            apps.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Εφαρμογή" });
            var modes = new DataGridViewComboBoxColumn { HeaderText = "Διόρθωση" };
            modes.Items.AddRange(Labels);
            modes.DefaultCellStyle.NullValue = Labels[0];
            apps.Columns.Add(modes);
            apps.DefaultValuesNeeded += (s, e) => e.Row.Cells[1].Value = Labels[0];
            foreach (var rule in current.Rules) apps.Rows.Add(rule.Key + ".exe", Labels[(int)rule.Value]);
            layout.Controls.Add(apps);

            var actions = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true };
            var save = new Button { Text = "Αποθήκευση", AutoSize = true };
            var cancel = new Button { Text = "Άκυρο", DialogResult = DialogResult.Cancel, AutoSize = true };
            var remove = new Button { Text = "Αφαίρεση κανόνα", AutoSize = true };
            var browse = new Button { Text = "Επιλογή εφαρμογής…", AutoSize = true };
            save.Click += (s, e) => Save();
            remove.Click += (s, e) =>
            {
                if (apps.CurrentRow != null && !apps.CurrentRow.IsNewRow) apps.Rows.Remove(apps.CurrentRow);
            };
            browse.Click += (s, e) =>
            {
                using (var dialog = new OpenFileDialog { Filter = "Εφαρμογές Windows (*.exe)|*.exe", CheckFileExists = true })
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        apps.Rows.Add(Path.GetFileName(dialog.FileName), Labels[0]);
            };
            actions.Controls.AddRange(new Control[] { save, cancel, remove, browse });
            layout.Controls.Add(actions);
            AcceptButton = save;
            CancelButton = cancel;
        }

        private void Save()
        {
            if (!apps.EndEdit()) return;
            var rules = new Dictionary<string, CorrectionMode>(StringComparer.OrdinalIgnoreCase);
            foreach (DataGridViewRow row in apps.Rows)
            {
                string value = Convert.ToString(row.Cells[0].Value);
                if (row.IsNewRow || String.IsNullOrWhiteSpace(value)) continue;
                string name;
                if (!Options.TryProcessName(value, out name) || rules.ContainsKey(name))
                {
                    MessageBox.Show(this, "Κάθε εφαρμογή χρειάζεται ένα έγκυρο και μοναδικό όνομα αρχείου.",
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                int label = Array.IndexOf(Labels, Convert.ToString(row.Cells[1].Value));
                rules.Add(name, label < 0 ? CorrectionMode.Automatic : (CorrectionMode)label);
            }

            Value = new Options(switchLayout.Checked, rules, showLanguage.Checked);
            DialogResult = DialogResult.OK;
        }
    }
}

