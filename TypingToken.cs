using System;
using System.Text;

namespace LayoutFix
{
    internal sealed class TypingToken
    {
        private readonly StringBuilder keys = new StringBuilder(48);
        private readonly StringBuilder punctuation = new StringBuilder(3);

        internal string Keys { get { return keys.ToString(); } }
        internal string Punctuation { get { return punctuation.ToString(); } }
        internal bool HasWord { get { return keys.Length != 0; } }
        internal bool Blocked { get; private set; }
        internal WordCandidate Previous { get; private set; }
        internal WordCandidate Current
        {
            get { return !Blocked && HasWord ? new WordCandidate(Keys, Punctuation, 0) : null; }
        }

        internal void FinishSpace()
        {
            WordCandidate word = Current ?? (Blocked ? null : Previous);
            Clear(false);
            if (word != null && word.Spaces < 16)
                Previous = new WordCandidate(word.Keys, word.Punctuation, word.Spaces + 1);
        }

        internal bool Append(char key)
        {
            Previous = null;
            if (Blocked || keys.Length >= 48 || punctuation.Length != 0)
            {
                Clear(true);
                return false;
            }
            keys.Append(key);
            return true;
        }

        internal void EndWith(char mark)
        {
            Previous = null;
            if (Blocked || !HasWord || punctuation.Length >= 3)
            {
                Clear(true);
                return;
            }
            punctuation.Append(mark);
        }

        internal void Clear(bool blocked)
        {
            keys.Clear();
            punctuation.Clear();
            Blocked = blocked;
            Previous = null;
        }

        internal static bool LooksLikeIdentifier(string word)
        {
            bool internalCapital = false;
            bool lowercase = false;
            int letters = 0;
            foreach (char letter in word)
            {
                if (!Char.IsLetter(letter)) continue;
                if (letters > 0 && Char.IsUpper(letter)) internalCapital = true;
                if (Char.IsLower(letter)) lowercase = true;
                letters++;
            }
            return internalCapital && lowercase;
        }
    }

    internal sealed class WordCandidate
    {
        internal readonly string Keys, Punctuation;
        internal readonly int Spaces;

        internal WordCandidate(string keys, string punctuation, int spaces)
        {
            Keys = keys;
            Punctuation = punctuation;
            Spaces = spaces;
        }

    }
}
