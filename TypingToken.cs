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

        internal bool Append(char key)
        {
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
}
