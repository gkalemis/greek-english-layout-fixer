using System;
using System.Windows.Forms;

namespace LayoutFix
{
    internal sealed class MappingForm : Form
    {
        internal MappingForm(Lexicon lexicon, string keys, bool greek)
        {
            Text = "LayoutFix · Προσωπική αντιστοίχιση";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            var panel = new TableLayoutPanel { AutoSize = true, Padding = new Padding(16), ColumnCount = 1 };
            Controls.Add(panel);
            panel.Controls.Add(new Label { Text = "Αρχική λέξη (" + (greek ? "EL" : "EN") + ")", AutoSize = true });
            panel.Controls.Add(new TextBox { ReadOnly = true, Text = Lexicon.Render(keys, greek), Width = 430, TabStop = false });
            panel.Controls.Add(new Label { Text = "Σωστή λέξη ή φράση", AutoSize = true });
            var target = new TextBox { Text = lexicon.Convert(keys, greek), Width = 430 };
            panel.Controls.Add(target);
            panel.Controls.Add(new Label { AutoSize = true, Text = "Η αλλαγή θα ισχύει από την επόμενη πληκτρολόγηση." });
            var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right };
            var save = new Button { AutoSize = true, Text = "Αποθήκευση" };
            var cancel = new Button { AutoSize = true, Text = "Άκυρο", DialogResult = DialogResult.Cancel };
            var remove = new Button { AutoSize = true, Text = "Αφαίρεση", Visible = lexicon.Mapping(keys, greek) != null };
            buttons.Controls.AddRange(new Control[] { remove, cancel, save });
            panel.Controls.Add(buttons);
            AcceptButton = save;
            CancelButton = cancel;
            Shown += (s, e) => { target.Focus(); target.SelectAll(); };
            EventHandler apply = (sender, e) =>
            {
                try
                {
                    lexicon.SetMapping(keys, greek, sender == remove ? null : target.Text.Trim());
                    DialogResult = DialogResult.OK;
                }
                catch (Exception error) { MessageBox.Show(this, error.Message, Text); }
            };
            save.Click += apply;
            remove.Click += apply;
        }
    }
}
