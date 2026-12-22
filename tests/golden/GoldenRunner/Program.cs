using System;
using System.IO;
using System.Linq;
using System.Text;
using EQL_CSharp;

// Runs every tests/golden/inputs/*.eql through the legacy EQL parser and either
// writes (generate) or compares (verify) tests/golden/outputs/<name>.xml|.err.
// Parser output only: no triple store is involved.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length != 2 || (args[0] != "generate" && args[0] != "verify"))
        {
            Console.Error.WriteLine("usage: GoldenRunner generate|verify <path to tests/golden>");
            return 2;
        }

        var generate = args[0] == "generate";
        var root = args[1];
        var outDir = Path.Combine(root, "outputs");
        Directory.CreateDirectory(outDir);
        var utf8 = new UTF8Encoding(false);
        var failures = 0;
        var realOut = Console.Out;

        foreach (var file in Directory.GetFiles(Path.Combine(root, "inputs"), "*.eql").OrderBy(f => f, StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var input = File.ReadAllText(file, utf8).TrimEnd('\r', '\n');
            string result;
            string ext;
            try
            {
                // The parser writes "Yes"/"no" and the XML to the console; discard that.
                Console.SetOut(TextWriter.Null);
                result = EqlParser.ParseEql(input);
                ext = result != null && result.StartsWith("<?xml") ? ".xml" : ".err";
            }
            catch (Exception ex)
            {
                result = "EXCEPTION " + ex.GetType().Name + ": " + ex.Message;
                ext = ".err";
            }
            finally
            {
                Console.SetOut(realOut);
            }

            // Remove a stale file of the other extension.
            var other = Path.Combine(outDir, name + (ext == ".xml" ? ".err" : ".xml"));
            var path = Path.Combine(outDir, name + ext);
            if (generate)
            {
                if (File.Exists(other)) File.Delete(other);
                File.WriteAllText(path, result ?? "", utf8);
                Console.WriteLine("wrote  " + name + ext);
            }
            else if (!File.Exists(path) || File.ReadAllText(path, utf8) != (result ?? ""))
            {
                Console.WriteLine("DIFF   " + name);
                failures++;
            }
            else
            {
                Console.WriteLine("ok     " + name);
            }
        }

        return failures == 0 ? 0 : 1;
    }
}
