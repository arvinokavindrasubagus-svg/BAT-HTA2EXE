using System;
using System.IO;

namespace BatHta2Exe
{
    internal static class TestBuild
    {
        private static int Main(string[] args)
        {
            string root = args[0];
            string outDir = Path.Combine(root, "out");
            Directory.CreateDirectory(outDir);
            string icon = Path.Combine(root, "assets", "script.ico");
            int failures = 0;

            BuildOptions bat = new BuildOptions();
            bat.InputPath = Path.Combine(root, "tests", "hello.bat");
            bat.OutputPath = Path.Combine(outDir, "hello.exe");
            bat.Kind = "bat";
            bat.Console = true;
            bat.Frameless = true;
            bat.Title = "Hello Batch";
            bat.Publisher = "Test Publisher";
            bat.Version = "1.2.3.4";
            bat.Description = "Batch test build";
            failures += Run(bat, icon);

            BuildOptions hta = new BuildOptions();
            hta.InputPath = Path.Combine(root, "tests", "sample.hta");
            hta.OutputPath = Path.Combine(outDir, "sample.exe");
            hta.Kind = "hta";
            hta.Console = false;
            hta.Frameless = true;
            hta.Title = "Sample HTA";
            hta.Publisher = "Test Publisher";
            hta.Version = "1.2.3.4";
            hta.Description = "HTA test build";
            failures += Run(hta, icon);

            Console.WriteLine(failures == 0 ? "ALL TESTS PASSED" : failures + " TEST(S) FAILED");
            return failures;
        }

        private static int Run(BuildOptions options, string icon)
        {
            Console.WriteLine();
            Console.WriteLine("=== " + options.Kind.ToUpperInvariant() + " -> " + options.OutputPath);
            BuildResult result = Converter.Build(options, delegate(string line, int percent)
            {
                Console.WriteLine("[" + percent + "%] " + line);
            }, icon);

            if (!result.Ok)
            {
                Console.WriteLine("FAILED: " + result.Error);
                return 1;
            }

            Console.WriteLine("OK: " + result.ExePath + " (" + result.Size + " bytes, " + result.DurationMs + " ms)");
            return 0;
        }
    }
}
