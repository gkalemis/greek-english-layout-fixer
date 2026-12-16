using System;
using System.IO;
using System.Collections.Generic;

namespace LayoutFix
{
    internal static class SelfTest
    {
        internal static int Run()
        {
            string folder = Path.Combine(Path.GetTempPath(), "LayoutFix-test-" + Guid.NewGuid().ToString("N"));
            string settings = Path.Combine(folder, "preferences.tsv");
            try
            {
                var lexicon = new Lexicon(settings);
                Equal("παράδειγμα", lexicon.Suggest("par;adeigma", false));
                Equal("ένδειξη", lexicon.Suggest(";endeijh", false));
                Equal("αλλαγής", lexicon.Suggest("allag;hw", false));
                Equal("ένδεικη", Lexicon.Render(";endeikh", true));
                Equal(null, lexicon.Suggest(";endeikh", false));
                Equal(null, lexicon.Suggest("endeikh", false));
                Equal(null, lexicon.Suggest(";endeikh", false));
                Equal("παράδειγμα", lexicon.Suggest("paradeigma", false));
                Equal("Παράδειγμα", lexicon.Suggest("Paradeigma", false));
                Equal("Παράδειγμα", lexicon.Suggest("Par;adeigma", false));
                Equal("παραδείγματα", lexicon.Suggest("paradeigmata", false));
                Equal("παράδειγμα", lexicon.Convert("paradeigma", false));
                Equal(null, lexicon.Suggest("pote", false));
                Equal("πότε", lexicon.Suggest("p;ote", false));
                Equal("ποτέ", lexicon.Suggest("pot;e", false));
                Equal("παραδείγματα", lexicon.Suggest("parade;igmata", false));
                Equal("μεσσενγερ", Lexicon.Render("messenger", true));
                Equal("Messenger", lexicon.Suggest("messenger", true));
                Equal("Messenger", lexicon.Suggest("Messenger", true));

                Equal("Chrome", lexicon.Suggest("chrome", true));
                Equal("Firefox", lexicon.Suggest("firefox", true));
                Equal("FIREFOX", lexicon.Suggest("FIREFOX", true));
                Equal("LibreWolf", lexicon.Suggest("librewolf", true));
                Equal("Waterfox", lexicon.Suggest("waterfox", true));
                Equal("ChatGPT", lexicon.Suggest("chatgpt", true));
                Equal("GitHub", lexicon.Suggest("github", true));
                Equal("app", lexicon.Suggest("app", true));
                Equal("Γιώργος", lexicon.Suggest("givrgow", false));
                Equal(null, lexicon.Suggest("maria", false));
                Equal("Μαρία", lexicon.Suggest("mar;ia", false));
                Equal("George", lexicon.Suggest("george", true));
                Equal(null, lexicon.Suggest("firefox", false));
                Equal(null, lexicon.Suggest("app", false));
                Equal("ένα", Lexicon.Render(";ena", true));
                Equal(null, lexicon.Suggest("hello", false));
                Equal(null, lexicon.Suggest("and", false));
                Equal(null, lexicon.Suggest("ma", false));
                Equal(null, lexicon.Suggest("par;", false));
                Equal(null, lexicon.Suggest("foo.bar", false));

                Equal("Παράδειγμα!\r\nΓιώργος, Φιρεφοχ.", lexicon.ConvertSelection("Paradeigma!\r\ngivrgow, Firefox.", false));
                Equal("Chrome, Firefox!\napp", lexicon.ConvertSelection("ψηρομε, φιρεφοχ!\nαππ", true));

                Equal("παράδειγμα;\t🙂 123", lexicon.ConvertSelection("paradeigma;\t🙂 123", false));
                Equal("παράδειγμα και αγγλικά", lexicon.ConvertSelection("paradeigma και agglik;a", false));

                string reason;
                Equal(null, lexicon.Suggest("pote", false, out reason));
                Equal("Υπάρχουν περισσότεροι από ένας δυνατοί τονισμοί.", reason);
                Equal(null, lexicon.Suggest("hello", false, out reason));
                Equal("Η λέξη αναγνωρίζεται ήδη στην ενεργή γλώσσα.", reason);
                lexicon.Remember("paradeigma", false, false);
                Equal(null, lexicon.Suggest("paradeigma", false, out reason));
                Equal("Υπάρχει προσωπική εξαίρεση (F10).", reason);
                lexicon.Remember("paradeigma", false, true);

                var token = new TypingToken();
                foreach (char key in "paradeigma") token.Append(key);
                token.EndWith('.');
                Equal("paradeigma", token.Keys);
                Equal(".", token.Punctuation);
                if (token.Append('c') || !token.Blocked) throw new Exception("Dotted name was not protected.");
                token.FinishSpace();
                if (token.Previous != null) throw new Exception("Protected text was retained for F9.");
                foreach (char key in "paradeigma") token.Append(key);
                token.EndWith('.');
                token.FinishSpace();
                token.FinishSpace();
                Equal("paradeigma", token.Previous.Keys);
                Equal(".", token.Previous.Punctuation);
                if (token.Previous.Spaces != 2 || token.Current != null)
                    throw new Exception("Previous word and its spaces were not retained.");
                Equal("παράδειγμα", lexicon.Convert(token.Previous.Keys, false));
                token.Append('a');
                if (token.Previous != null) throw new Exception("Typing a new word did not clear the previous word.");
                token.FinishSpace();
                token.Clear(false);
                if (token.Previous != null) throw new Exception("Reset did not clear the previous word.");
                foreach (char key in "Paradeigma") token.Append(key);
                if (TypingToken.LooksLikeIdentifier(token.Keys) || TypingToken.LooksLikeIdentifier("PARADEIGMA") ||
                    !TypingToken.LooksLikeIdentifier("userName") || !TypingToken.LooksLikeIdentifier("EventHandler"))
                    throw new Exception("Unexpected identifier classification.");

                string optionsFile = Path.Combine(folder, "options.tsv");
                Options defaults = Options.Load(optionsFile);
                if (defaults.SwitchLayout || !defaults.ShowLanguage ||
                    defaults.ForProcess("chrome") != CorrectionMode.Automatic)
                    throw new Exception("Invalid default options.");
                var configured = new Options(true, new Dictionary<string, CorrectionMode>
                {
                    { "Chrome", CorrectionMode.Manual },
                    { "Code", CorrectionMode.Disabled }
                }, false);
                configured.Save(optionsFile);
                Options loaded = Options.Load(optionsFile);
                if (!loaded.SwitchLayout || loaded.ShowLanguage || loaded.ForProcess("chrome") != CorrectionMode.Manual ||
                    loaded.ForProcess("CODE") != CorrectionMode.Disabled ||
                    loaded.ForProcess("notepad") != CorrectionMode.Automatic)
                    throw new Exception("Options did not round-trip.");
                defaults.Save(optionsFile);
                if (Options.Load(optionsFile).SwitchLayout) throw new Exception("Options replacement failed.");
                File.Delete(optionsFile);

                bool greek;
                if (!Native.TryLanguage(new IntPtr(0x04080408), out greek) || !greek ||
                    !Native.TryLanguage(new IntPtr(0x04090809), out greek) || greek ||
                    Native.TryLanguage(new IntPtr(0x04190419), out greek))
                    throw new Exception("Unexpected keyboard layout classification.");

                int count = lexicon.AutomaticCount;
                if (count < 30000)
                    throw new Exception("Unexpected automatic mapping count: " + count);

                lexicon.Remember("par;adeigma", false, false);
                lexicon.Remember("paradeigma", false, false);
                Equal(null, lexicon.Suggest("par;adeigma", false));
                lexicon.Save();
                lexicon = new Lexicon(settings);
                Equal(null, lexicon.Suggest("Par;adeigma", false));
                Equal(null, lexicon.Suggest("Paradeigma", false));
                lexicon.Remember("par;adeigma", false, true);
                lexicon.Remember("paradeigma", false, true);
                lexicon.Remember("zzzz", false, true);
                lexicon.Save();
                lexicon = new Lexicon(settings);
                Equal("παράδειγμα", lexicon.Suggest("par;adeigma", false));
                Equal("ζζζζ", lexicon.Suggest("zzzz", false));
                Equal("παράδειγμα", lexicon.Suggest("paradeigma", false));
                Equal(null, lexicon.Suggest("zzzz", true));

                string csv = Path.Combine(folder, "personal.csv");
                File.WriteAllText(csv, "language;word\r\nen;\"HelioNimbus\"\r\nel;Νεφοκώδικας\r\n");
                var personal = PersonalDictionaryForm.ReadCsv(csv);
                if (personal.Count != 2) throw new Exception("CSV words were not read.");
                lexicon.ReplacePersonalData(personal, new Dictionary<string, bool>());
                Equal("HelioNimbus", lexicon.Suggest("helionimbus", true));
                Equal("Νεφοκώδικας", lexicon.Suggest("nefokvdikaw", false));
                Equal(null, lexicon.Suggest("helionimbus", false));
                lexicon = new Lexicon(settings);
                Equal("Νεφοκώδικας", lexicon.Suggest("nefokvdikaw", false));
                Equal(null, lexicon.Suggest("zzzz", false));
                lexicon.ReplacePersonalData(new List<PersonalWord>(), new Dictionary<string, bool>());
                Equal(null, new Lexicon(settings).Suggest("helionimbus", true));
                lexicon.SetMapping("gkalemis", false, "Γεώργιος Καλέμης");
                lexicon.SetMapping("gemini", true, "Gemini");
                lexicon.ReplacePersonalData(personal, new Dictionary<string, bool>());
                lexicon = new Lexicon(settings);
                Equal("Γεώργιος Καλέμης", lexicon.Suggest("GKALEMIS", false));
                Equal("Gemini", lexicon.Convert("gemini", true));
                Equal(null, lexicon.Mapping("gemini", false));
                Equal("HelioNimbus", lexicon.Suggest("helionimbus", true));
                lexicon.Remember("gemini", true, false);
                Equal(null, lexicon.Suggest("gemini", true));
                lexicon.SetMapping("gemini", true, "Google Gemini");
                Equal("Google Gemini", lexicon.Suggest("gemini", true));
                lexicon.SetMapping("gemini", true, null);
                Equal(null, new Lexicon(settings).Mapping("gemini", true));
                if (Lexicon.ValidReplacement("bad\trow") || Lexicon.ValidReplacement("bad\nrow") ||
                    Lexicon.ValidReplacement(" ") || Lexicon.ValidReplacement(new string('a', 121)))
                    throw new Exception("Invalid replacement accepted.");
                lexicon.ReplacePersonalData(new List<PersonalWord>(), new Dictionary<string, bool>());
                File.Delete(csv);

                Console.WriteLine("{0} words, {1} automatic mappings. All checks passed.", lexicon.WordCount, count);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    if (File.Exists(settings)) File.Delete(settings);
                    if (File.Exists(settings + ".tmp")) File.Delete(settings + ".tmp");
                    foreach (string options in Directory.GetFiles(folder, "options.tsv*")) File.Delete(options);
                    if (File.Exists(Path.Combine(folder, "personal.csv"))) File.Delete(Path.Combine(folder, "personal.csv"));
                    Directory.Delete(folder);
                }
            }
        }

        private static void Equal(string expected, string actual)
        {
            if (expected != actual)
                throw new Exception(String.Format("Expected [{0}], received [{1}].", expected, actual));
        }
    }
}





