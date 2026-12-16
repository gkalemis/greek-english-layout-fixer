using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace LayoutFix
{
    internal sealed class Lexicon
    {
        private static readonly Regex EnglishSelection = new Regex(
            @"(?<![A-Za-z])(?:;(?=[AaEeHhIiOoYyVv]))?[A-Za-z]+(?:;[AaEeHhIiOoYyVv][A-Za-z]*)*",
            RegexOptions.CultureInvariant);
        private static readonly Regex GreekSelection = new Regex(
            @"[Α-Ωα-ωΆΈΉΊΌΎΏάέήίόύώϊϋΐΰΪΫ]+", RegexOptions.CultureInvariant);

        private const string Latin = "abcdefghijklmnopqrstuvwxyz";
        private const string Greek = "αβψδεφγηιξκλμνοπ;ρστθωςχυζ";
        private const string PlainVowels = "αεηιουω";
        private const string AccentedVowels = "άέήίόύώ";
        private readonly Dictionary<string, string> baseEnglish = ReadWords("en", false);
        private readonly Dictionary<string, string> baseGreek = ReadWords("el", true);
        private volatile Vocabulary vocabulary;
        private List<PersonalWord> personalWords = new List<PersonalWord>();
        private Dictionary<string, bool> preferences = new Dictionary<string, bool>();
        private Dictionary<string, string> mappings = new Dictionary<string, string>();
        private readonly string preferencesPath;

        internal Lexicon(string preferencesPath)
        {
            this.preferencesPath = preferencesPath;
            if (preferencesPath != null && File.Exists(preferencesPath))
            {
                foreach (string line in File.ReadLines(preferencesPath))
                {
                    string[] fields = line.Split('\t');
                    if (fields.Length == 4 && fields[0] == "map" &&
                        (fields[1] == "en" || fields[1] == "el") && IsKeySequence(fields[2]) &&
                        ValidReplacement(fields[3]))
                        mappings[PreferenceKey(fields[2], fields[1] == "el")] = fields[3];
                    if (fields.Length != 3) continue;

                    PersonalWord word;
                    if (fields[0] == "word" && TryPersonalWord(fields[1], fields[2], out word))
                        personalWords.Add(word);
                    else if ((fields[0] == "el" || fields[0] == "en") &&
                        (fields[2] == "allow" || fields[2] == "block") && IsKeySequence(fields[1]))
                        preferences[fields[0] + "\t" + fields[1]] = fields[2] == "allow";
                }
            }
            vocabulary = new Vocabulary(baseEnglish, baseGreek, personalWords);
        }

        internal int WordCount { get { var words = vocabulary; return words.English.Count + words.Greek.Count; } }
        internal IEnumerable<PersonalWord> PersonalWords { get { return personalWords.ToArray(); } }
        internal IEnumerable<KeyValuePair<string, bool>> LearnedRules
        {
            get { return new Dictionary<string, bool>(preferences); }
        }

        internal int AutomaticCount
        {
            get
            {
                int count = 0;
                Vocabulary words = vocabulary;
                foreach (string key in words.Greek.Keys)
                    if (Suggest(key, false) != null) count++;
                foreach (string key in words.GreekWithoutAccent.Keys)
                    if (!words.Greek.ContainsKey(key) && Suggest(key, false) != null) count++;
                foreach (string key in words.English.Keys)
                    if (Suggest(key, true) != null) count++;
                return count;
            }
        }

        internal string Suggest(string keys, bool fromGreek)
        {
            string reason;
            return Suggest(keys, fromGreek, out reason);
        }

        internal string Suggest(string keys, bool fromGreek, out string reason)
        {
            reason = "Η λέξη δεν έχει υποστηριζόμενη ακολουθία πλήκτρων.";
            if (!IsKeySequence(keys)) return null;
            string key = keys.ToLowerInvariant();
            Vocabulary words = vocabulary;
            string target = TargetKeys(words, key, fromGreek);

            bool allowed;
            if (preferences.TryGetValue(PreferenceKey(key, fromGreek), out allowed))
            {
                reason = allowed ? "Εφαρμόστηκε προσωπικός κανόνας." : "Υπάρχει προσωπική εξαίρεση (F10).";
                return allowed ? Convert(keys, fromGreek) : null;
            }

            string custom = Mapping(keys, fromGreek);
            if (custom != null)
            {
                reason = "Εφαρμόστηκε προσωπική αντιστοίχιση.";
                return custom;
            }
            reason = "Η λέξη έχει λιγότερα από τρία γράμματα.";
            if (LetterCount(key) < 3) return null;
            bool validSource = fromGreek
                ? words.Greek.ContainsKey(key) || words.GreekWithoutAccent.ContainsKey(key)
                : words.English.ContainsKey(key);
            reason = "Η λέξη αναγνωρίζεται ήδη στην ενεργή γλώσσα.";
            if (validSource) return null;
            if (target == null)
            {
                reason = !fromGreek && key.IndexOf(';') < 0 &&
                    (words.PersonalGreekWithoutAccent.ContainsKey(key) || words.GreekWithoutAccent.ContainsKey(key))
                    ? "Υπάρχουν περισσότεροι από ένας δυνατοί τονισμοί."
                    : "Δεν βρέθηκε αντιστοίχιση στο λεξικό της άλλης γλώσσας.";
                return null;
            }
            reason = "Βρέθηκε αντιστοίχιση στο λεξικό.";
            return RenderTarget(words, keys, target, fromGreek);
        }

        internal string Convert(string keys, bool fromGreek)
        {
            Vocabulary words = vocabulary;
            string custom = Mapping(keys, fromGreek);
            if (custom != null) return custom;
            string target = TargetKeys(words, keys.ToLowerInvariant(), fromGreek);
            return target == null ? Render(keys, !fromGreek) : RenderTarget(words, keys, target, fromGreek);
        }

        internal static bool SelectionFromGreek(string input, bool activeGreek)
        {
            bool hasGreek = GreekSelection.IsMatch(input);
            bool hasEnglish = EnglishSelection.IsMatch(input);
            return hasGreek == hasEnglish ? activeGreek : hasGreek;
        }

        internal string ConvertSelection(string input, bool fromGreek)
        {
            return (fromGreek ? GreekSelection : EnglishSelection).Replace(input, match =>
            {
                string word = match.Value;
                string keys = fromGreek ? EncodeGreek(word) : word;
                return IsKeySequence(keys) ? Convert(keys, fromGreek) ?? word : word;
            });
        }

        private static string RenderTarget(Vocabulary words, string input, string target, bool fromGreek)
        {
            string spelling = (fromGreek ? words.English : words.Greek)[target];
            if (spelling != spelling.ToLowerInvariant() && HasStandardCase(input))
                return spelling;
            return RenderWithCase(input, target, !fromGreek);
        }

        private static bool HasStandardCase(string input)
        {
            bool firstLetter = true;
            foreach (char key in input)
            {
                if (key == ';') continue;
                if (!firstLetter && Char.IsUpper(key)) return false;
                firstLetter = false;
            }
            return true;
        }

        private static string TargetKeys(Vocabulary words, string key, bool fromGreek)
        {
            if (fromGreek) return words.English.ContainsKey(key) ? key : null;
            if (key.IndexOf(';') >= 0)
            {
                if (words.Greek.ContainsKey(key)) return key;
            }
            else
            {
                string matched;
                if (words.PersonalGreekWithoutAccent.TryGetValue(key, out matched) ||
                    words.GreekWithoutAccent.TryGetValue(key, out matched)) return matched;
            }

            return null;
        }

        private static string RenderWithCase(string input, string target, bool asGreek)
        {
            var cased = new StringBuilder(target.Length);
            int position = 0;
            foreach (char key in target)
            {
                if (key == ';')
                {
                    cased.Append(key);
                    continue;
                }
                while (input[position] == ';') position++;
                cased.Append(Char.IsUpper(input[position++]) ? Char.ToUpperInvariant(key) : key);
            }
            return Render(cased.ToString(), asGreek);
        }

        private static Dictionary<string, string> IndexWithoutAccent(IEnumerable<string> words)
        {
            var index = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string word in words)
            {
                string key = word.Replace(";", "");
                string previous;
                if (!index.TryGetValue(key, out previous)) index.Add(key, word);
                else if (previous != word) index[key] = null;
            }
            return index;
        }

        internal void Remember(string keys, bool fromGreek, bool allow)
        {
            string key = PreferenceKey(keys, fromGreek);
            preferences[key] = allow;
        }

        internal IEnumerable<KeyValuePair<string, string>> Mappings
        {
            get { return new Dictionary<string, string>(mappings); }
        }

        internal string Mapping(string keys, bool greek)
        {
            string value;
            return mappings.TryGetValue(PreferenceKey(keys, greek), out value) ? value : null;
        }

        internal static bool ValidReplacement(string value)
        {
            return !String.IsNullOrWhiteSpace(value) && value.Length <= 120 &&
                Regex.IsMatch(value, @"\A[\p{L}\p{Nd}][\p{L}\p{Nd} .,'’\-!?]*\z");
        }

        internal void SetMapping(string keys, bool greek, string value)
        {
            if (!IsKeySequence(keys) || Render(keys, greek) == null ||
                (value != null && !ValidReplacement(value)))
                throw new FormatException("Γράψε λέξη ή φράση έως 120 χαρακτήρες με γράμματα, αριθμούς και απλή στίξη.");
            var next = new Dictionary<string, string>(mappings);
            var rules = new Dictionary<string, bool>(preferences);
            string key = PreferenceKey(keys, greek);
            if (value == null) next.Remove(key);
            else next[key] = value;
            rules.Remove(key);
            Save(personalWords, rules, next);
            preferences = rules;
            mappings = next;
        }

        internal void Save()
        {
            Save(personalWords, preferences, mappings);
        }

        internal void ReplacePersonalData(List<PersonalWord> words, Dictionary<string, bool> rules)
        {
            ReplacePersonalData(words, rules, mappings);
        }

        internal void ReplacePersonalData(List<PersonalWord> words, Dictionary<string, bool> rules,
            Dictionary<string, string> nextMappings)
        {
            var next = new Vocabulary(baseEnglish, baseGreek, words);
            Save(words, rules, nextMappings);
            mappings = nextMappings;
            personalWords = words;
            preferences = rules;
            vocabulary = next;
        }

        private void Save(IEnumerable<PersonalWord> words, IDictionary<string, bool> rules, IDictionary<string, string> replacements)
        {
            if (preferencesPath == null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(preferencesPath));
            var lines = new List<string>();
            foreach (KeyValuePair<string, bool> entry in rules)
                lines.Add(entry.Key + "\t" + (entry.Value ? "allow" : "block"));
            foreach (PersonalWord word in words) lines.Add("word\t" + word.Language + "\t" + word.Display);
            foreach (var pair in replacements)
                lines.Add("map\t" + pair.Key + "\t" + pair.Value);
            string tempPath = preferencesPath + ".tmp";
            File.WriteAllLines(tempPath, lines, new UTF8Encoding(false));
            if (File.Exists(preferencesPath)) File.Replace(tempPath, preferencesPath, null);
            else File.Move(tempPath, preferencesPath);
        }

        internal static bool TryPersonalWord(string language, string display, out PersonalWord word)
        {
            word = null;
            string spelling = display.Trim().Normalize(NormalizationForm.FormC);
            string normalized = spelling.ToLowerInvariant();
            string keys = language == "el" ? EncodeGreek(normalized) : normalized;
            if ((language != "el" && language != "en") || !IsKeySequence(keys) ||
                (language == "en" && keys.IndexOf(';') >= 0)) return false;
            word = new PersonalWord(language, spelling, keys);
            return true;
        }

        internal static bool IsKeySequence(string keys)
        {
            if (String.IsNullOrEmpty(keys) || keys.Length > 48 ||
                keys[keys.Length - 1] == ';') return false;
            foreach (char key in keys)
                if (key != ';' && Latin.IndexOf(Char.ToLowerInvariant(key)) < 0) return false;
            return true;
        }

        internal static string Render(string keys, bool asGreek)
        {
            if (!asGreek) return keys;
            var word = new StringBuilder(keys.Length);
            bool accent = false;
            foreach (char typed in keys)
            {
                if (typed == ';')
                {
                    if (accent) return null;
                    accent = true;
                    continue;
                }
                int position = Latin.IndexOf(Char.ToLowerInvariant(typed));
                if (position < 0 || Greek[position] == ';') return null;
                char letter = Greek[position];
                if (accent)
                {
                    int vowel = PlainVowels.IndexOf(letter);
                    if (vowel < 0) return null;
                    letter = AccentedVowels[vowel];
                    accent = false;
                }
                word.Append(Char.IsUpper(typed) ? Char.ToUpperInvariant(letter) : letter);
            }
            return accent ? null : word.ToString();
        }

        private static int LetterCount(string keys)
        {
            int count = 0;
            foreach (char key in keys)
                if (key != ';') count++;
            return count;
        }

        private static string PreferenceKey(string keys, bool fromGreek)
        {
            return (fromGreek ? "el" : "en") + "\t" + keys.ToLowerInvariant();
        }

        private static Dictionary<string, string> ReadWords(string lang, bool asGreek)
        {
            var words = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string suffix in new[] { ".txt", "-extended.txt", "-curated.txt" })
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(lang + suffix))
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string word;
                    while ((word = reader.ReadLine()) != null)
                    {
                        string normalized = word.ToLowerInvariant();
                        string keys = asGreek ? EncodeGreek(normalized) : normalized;
                        if (IsKeySequence(keys)) words[keys] = word;
                    }
                }
            }
            return words;
        }

        internal static string EncodeGreek(string word)
        {
            var keys = new StringBuilder();
            foreach (char typed in word)
            {
                char letter = Char.ToLowerInvariant(typed);
                int accent = AccentedVowels.IndexOf(letter);
                if (accent >= 0)
                {
                    keys.Append(';');
                    letter = PlainVowels[accent];
                }
                int position = Greek.IndexOf(letter);
                if (position < 0 || letter == ';') return null;
                keys.Append(Char.IsUpper(typed) ? Char.ToUpperInvariant(Latin[position]) : Latin[position]);
            }
            return keys.ToString();
        }

        private sealed class Vocabulary
        {
            internal readonly Dictionary<string, string> English, Greek, GreekWithoutAccent, PersonalGreekWithoutAccent;

            internal Vocabulary(Dictionary<string, string> english, Dictionary<string, string> greek,
                IEnumerable<PersonalWord> personal)
            {
                English = new Dictionary<string, string>(english, StringComparer.Ordinal);
                Greek = new Dictionary<string, string>(greek, StringComparer.Ordinal);
                var personalGreek = new List<string>();
                foreach (PersonalWord word in personal)
                {
                    (word.Language == "el" ? Greek : English)[word.Keys] = word.Display;
                    if (word.Language == "el") personalGreek.Add(word.Keys);
                }
                GreekWithoutAccent = IndexWithoutAccent(Greek.Keys);
                PersonalGreekWithoutAccent = IndexWithoutAccent(personalGreek);
            }
        }
    }

    internal sealed class PersonalWord
    {
        internal readonly string Language, Display, Keys;

        internal PersonalWord(string language, string display, string keys)
        {
            Language = language;
            Display = display;
            Keys = keys;
        }
    }
}






