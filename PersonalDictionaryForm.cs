using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;

namespace LayoutFix
{
    internal sealed class PersonalDictionaryForm : Form
    {
        private readonly Lexicon lexicon;
        private readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        private readonly DataGridView words = Grid();
        private readonly DataGridView mappings = Grid();
        private readonly DataGridView rules = Grid();

        internal PersonalDictionaryForm(Lexicon lexicon)
        {
            this.lexicon = lexicon;
            Text = "Προσωπικό λεξικό LayoutFix";
            ClientSize = new System.Drawing.Size(660, 440);
            MinimumSize = new System.Drawing.Size(560, 340);
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 3 };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label
            {
                AutoSize = true, Margin = new Padding(4, 4, 4, 9),
                Text = "Οι προσωπικές λέξεις χρησιμοποιούνται στη διόρθωση και προστατεύονται στη γλώσσα τους."
            });
            Controls.Add(layout);

            words.AllowUserToAddRows = true;
            words.Columns.Add(new DataGridViewComboBoxColumn { HeaderText = "Γλώσσα", FillWeight = 35 });
            ((DataGridViewComboBoxColumn)words.Columns[0]).Items.AddRange("EL", "EN");
            words.Columns.Add("Word", "Λέξη");
            foreach (PersonalWord word in lexicon.PersonalWords) words.Rows.Add(word.Language.ToUpperInvariant(), word.Display);
            var wordTab = new TabPage("Λέξεις");
            wordTab.Controls.Add(words);
            tabs.TabPages.Add(wordTab);

            rules.ReadOnly = true;
            rules.AllowUserToAddRows = false;
            rules.Columns.Add("Typed", "Πληκτρολογήθηκε");
            rules.Columns.Add("Result", "Διόρθωση");
            rules.Columns.Add("Action", "Προτίμηση");
            foreach (var rule in lexicon.LearnedRules)
            {
                bool greek = rule.Key.StartsWith("el\t", StringComparison.Ordinal);
                string keys = rule.Key.Substring(3);
                int row = rules.Rows.Add(Lexicon.Render(keys, greek) ?? keys,
                    lexicon.Convert(keys, greek) ?? "", rule.Value ? "Να διορθώνεται" : "Εξαίρεση");
                rules.Rows[row].Tag = rule;
            }
            var ruleTab = new TabPage("Κανόνες F9 / F10");
            ruleTab.Controls.Add(rules);
            tabs.TabPages.Add(ruleTab);
            mappings.AllowUserToAddRows = false;
            mappings.Columns.Add("Source", "Αρχική λέξη");
            mappings.Columns[0].ReadOnly = true;
            mappings.Columns.Add("Target", "Σωστή λέξη ή φράση");
            foreach (var pair in lexicon.Mappings)
            {
                int row = mappings.Rows.Add(Lexicon.Render(pair.Key.Substring(3), pair.Key.StartsWith("el\t")), pair.Value);
                mappings.Rows[row].Tag = pair.Key;
            }
            var mapTab = new TabPage("Αντιστοιχίσεις Ctrl+F9");
            mapTab.Controls.Add(mappings);
            tabs.TabPages.Add(mapTab);
            layout.Controls.Add(tabs);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, AutoSize = true };
            var save = new Button { Text = "Αποθήκευση", AutoSize = true };
            var cancel = new Button { Text = "Άκυρο", DialogResult = DialogResult.Cancel, AutoSize = true };
            var remove = new Button { Text = "Αφαίρεση", AutoSize = true };
            var import = new Button { Text = "Εισαγωγή CSV…", AutoSize = true };
            save.Click += (s, e) => Save();
            remove.Click += (s, e) =>
            {
                DataGridView grid = tabs.SelectedIndex == 0 ? words : tabs.SelectedIndex == 1 ? rules : mappings;
                if (grid.CurrentRow != null && !grid.CurrentRow.IsNewRow) grid.Rows.Remove(grid.CurrentRow);
            };
            import.Click += (s, e) => Import();
            actions.Controls.AddRange(new Control[] { save, cancel, remove, import });
            layout.Controls.Add(actions);
            AcceptButton = save;
            CancelButton = cancel;
        }

        private static DataGridView Grid()
        {
            return new DataGridView
            {
                Dock = DockStyle.Fill, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                RowHeadersVisible = false, MultiSelect = false, AllowUserToResizeRows = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = System.Drawing.SystemColors.Window
            };
        }

        private void Import()
        {
            try
            {
                Dictionary<string, PersonalWord> entries = ReadGrid();
                using (var picker = new OpenFileDialog { Filter = "Αρχεία CSV (*.csv)|*.csv", CheckFileExists = true })
                {
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    foreach (PersonalWord word in ReadCsv(picker.FileName))
                        entries[word.Language + "\t" + word.Keys] = word;
                }
                words.Rows.Clear();
                foreach (PersonalWord word in entries.Values) words.Rows.Add(word.Language.ToUpperInvariant(), word.Display);
                tabs.SelectedIndex = 0;
            }
            catch (Exception ex) { ShowError(ex.Message); }
        }

        internal static List<PersonalWord> ReadCsv(string path)
        {
            string first = null;
            foreach (string line in File.ReadLines(path))
            {
                if (String.IsNullOrWhiteSpace(line)) continue;
                first = line;
                break;
            }
            var result = new List<PersonalWord>();
            if (first == null) return result;
            string delimiter = first.IndexOf(';') >= 0 ? ";" : first.IndexOf('\t') >= 0 ? "\t" : ",";

            using (var csv = new TextFieldParser(path))
            {
                csv.SetDelimiters(delimiter);
                csv.HasFieldsEnclosedInQuotes = true;
                bool firstRecord = true;
                while (!csv.EndOfData)
                {
                    long line = csv.LineNumber;
                    string[] fields = csv.ReadFields();
                    bool header = fields.Length == 2 && fields[0].Equals("language", StringComparison.OrdinalIgnoreCase) &&
                        fields[1].Equals("word", StringComparison.OrdinalIgnoreCase);
                    if (firstRecord && header)
                    {
                        firstRecord = false;
                        continue;
                    }
                    firstRecord = false;

                    PersonalWord word;
                    if (fields.Length != 2 || !Lexicon.TryPersonalWord(fields[0].Trim().ToLowerInvariant(), fields[1], out word))
                        throw new FormatException("Μη έγκυρη καταχώριση στη γραμμή " + line + ". Χρησιμοποίησε el ή en και μία λέξη.");
                    result.Add(word);
                }
            }
            return result;
        }

        private Dictionary<string, PersonalWord> ReadGrid()
        {
            if (!words.EndEdit()) throw new FormatException("Ολοκλήρωσε την επεξεργασία της τρέχουσας γραμμής.");
            var entries = new Dictionary<string, PersonalWord>();
            foreach (DataGridViewRow row in words.Rows)
            {
                if (row.IsNewRow) continue;
                string display = Convert.ToString(row.Cells[1].Value);
                if (String.IsNullOrWhiteSpace(display)) continue;
                PersonalWord word;
                if (!Lexicon.TryPersonalWord(Convert.ToString(row.Cells[0].Value).ToLowerInvariant(), display, out word))
                    throw new FormatException("Στη γραμμή " + (row.Index + 1) + " διάλεξε EL ή EN και γράψε μία λέξη.");
                entries[word.Language + "\t" + word.Keys] = word;
            }
            return entries;
        }

        private void Save()
        {
            try
            {
                var learned = new Dictionary<string, bool>();
                foreach (DataGridViewRow row in rules.Rows)
                {
                    var rule = (KeyValuePair<string, bool>)row.Tag;
                    learned.Add(rule.Key, rule.Value);
                }
                mappings.EndEdit();
                var next = new Dictionary<string, string>();
                foreach (DataGridViewRow row in mappings.Rows)
                {
                    string value = Convert.ToString(row.Cells[1].Value).Trim();
                    if (!Lexicon.ValidReplacement(value)) throw new FormatException("Έλεγξε την αντιστοίχιση στη γραμμή " + (row.Index + 1));
                    next.Add((string)row.Tag, value);
                }
                foreach (var pair in lexicon.Mappings)
                    if (!next.ContainsKey(pair.Key) || next[pair.Key] != pair.Value) learned.Remove(pair.Key);
                lexicon.ReplacePersonalData(new List<PersonalWord>(ReadGrid().Values), learned, next);
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { ShowError(ex.Message); }
        }

        private void ShowError(string message)
        {
            MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
