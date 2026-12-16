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
                Console.WriteLine((fields.Length == 3 || (fields.Length == 4 && fields[0] == "map")) ? Process(lexicon, fields) : "");
            }
        }

        private static string Process(Lexicon lexicon, string[] fields)
        {
            bool fromGreek = fields[1] == "el";
            string keys = fromGreek ? Lexicon.EncodeGreek(fields[2]) : fields[2];
            if (!Lexicon.IsKeySequence(keys)) return "";
            switch (fields[0])
            {
                case "lookup":
                    return lexicon.Mapping(keys, fromGreek);
                case "map":
                case "remove":
                    if (fields[0] == "map" && fields.Length != 4) return "";
                    try
                    {
                        lexicon.SetMapping(keys, fromGreek, fields[0] == "remove" ? null : fields[3]);
                        return "ok";
                    }
                    catch (FormatException) { return "invalid"; }
                    catch (IOException) { return "error"; }
                    catch (UnauthorizedAccessException) { return "error"; }
                case "auto":
                    if (TypingToken.LooksLikeIdentifier(fields[2]) && lexicon.Mapping(keys, fromGreek) == null)
                        return "";
                    return lexicon.Suggest(keys, fromGreek);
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
