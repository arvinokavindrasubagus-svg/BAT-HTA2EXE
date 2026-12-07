using System;
using System.IO;

namespace BatHta2Exe
{
    internal static class BuildOne
    {
        private static int Main(string[] args)
        {
            if (args.Length < 3)
            {
                Console.WriteLine("usage: BuildOne <root> <input> <output>");
                return 2;
            }

            string root = args[0];
            string input = Path.GetFullPath(args[1]);
            string output = Path.GetFullPath(args[2]);
            string kind = Path.GetExtension(input).ToLowerInvariant() == ".hta" ? "hta" : "bat";

            BuildOptions options = new BuildOptions();
            options.InputPath = input;
            options.OutputPath = output;
            options.Kind = kind;
            options.Console = kind == "bat";
            options.Frameless = true;
            options.Title = Path.GetFileNameWithoutExtension(input);
            options.Publisher = "Test Publisher";
            options.Version = "1.0.0.0";
            options.Description = "Test build";

            BuildResult result = Converter.Build(options, delegate(string message, int percent)
            {
                Console.WriteLine("[" + percent + "%] " + message);
            }, Path.Combine(root, "assets", "script.ico"));

            if (!result.Ok)
            {
                Console.WriteLine("FAILED: " + result.Error);
                return 1;
            }

            Console.WriteLine("OK: " + result.ExePath);
            return 0;
        }
    }
}
