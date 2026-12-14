using System;
using System.IO;
using System.Text;

namespace LayoutFix
{
    internal static class Worker
    {
        private static void Main(string[] args)
        {
            Console.InputEncoding = new UTF8Encoding(false);
            Console.OutputEncoding = new UTF8Encoding(false);
            var lexicon = new Lexicon(args[0]);

            string line;
            while ((line = Console.ReadLine()) != null)
            {
                string[] fields = line.Split('\t');
                Console.WriteLine(fields.Length == 3 ? Process(lexicon, fields) : "");
            }
        }

        private static string Process(Lexicon lexicon, string[] fields)
        {
            bool fromGreek = fields[1] == "el";
            string keys = fromGreek ? Lexicon.EncodeGreek(fields[2]) : fields[2];
            if (!Lexicon.IsKeySequence(keys)) return "";
            switch (fields[0])
            {
                case "auto":
                    return TypingToken.LooksLikeIdentifier(fields[2]) ? "" : lexicon.Suggest(keys, fromGreek);
                case "manual":
                    return lexicon.Convert(keys, fromGreek);
                case "allow":
                case "block":
                    lexicon.Remember(keys, fromGreek, fields[0] == "allow");
                    try
                    {
                        lexicon.Save();
                    }
                    catch (IOException error)
                    {
                        Console.Error.WriteLine(error.Message);
                    }
                    catch (UnauthorizedAccessException error)
                    {
                        Console.Error.WriteLine(error.Message);
                    }
                    return "";
                default:
                    return "";
            }
        }
    }
}
