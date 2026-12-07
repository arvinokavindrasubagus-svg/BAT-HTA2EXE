using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace BatHta2Exe
{
    internal sealed class BuildOptions
    {
        public string InputPath;
        public string OutputPath;
        public string Kind;
        public string IconPath;
        public bool Admin;
        public bool Console;
        public bool Frameless;
        public string Title;
        public string Publisher;
        public string Version;
        public string Description;
    }

    internal sealed class BuildResult
    {
        public bool Ok;
        public string ExePath;
        public long Size;
        public int DurationMs;
        public string Log;
        public string Error;
    }

    internal static class Converter
    {
        private static readonly Regex HtaTagRegex = new Regex(@"(?is)<hta:application\b[^>]*>", RegexOptions.Compiled);
        private static readonly Regex HeadRegex = new Regex(@"(?is)<head\b[^>]*>", RegexOptions.Compiled);
        private static readonly Regex HtmlRegex = new Regex(@"(?is)<html\b[^>]*>", RegexOptions.Compiled);
        private static readonly Regex EdgeModeRegex = new Regex("(?is)<meta\\b[^>]*http-equiv\\s*=\\s*[\"']?x-ua-compatible[^>]*>", RegexOptions.Compiled);
        private static readonly Regex VbScriptRegex = new Regex("(?is)<script\\b[^>]*\\b(?:language\\s*=\\s*[\"']?\\s*vbscript|type\\s*=\\s*[\"']?\\s*(?:text|application)/vbscript)", RegexOptions.Compiled);

        public static string FindCsc()
        {
            try
            {
                string runtime = RuntimeEnvironment.GetRuntimeDirectory();
                string candidate = Path.Combine(runtime, "csc.exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch
            {
            }

            string windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string[] paths = new string[]
            {
                Path.Combine(windir, "Microsoft.NET", "Framework64", "v4.0.30319", "csc.exe"),
                Path.Combine(windir, "Microsoft.NET", "Framework", "v4.0.30319", "csc.exe")
            };

            for (int i = 0; i < paths.Length; i++)
            {
                if (File.Exists(paths[i]))
                {
                    return paths[i];
                }
            }

            return null;
        }

        public static BuildResult Build(BuildOptions options, Action<string, int> progress, string defaultIcon)
        {
            Stopwatch watch = Stopwatch.StartNew();
            StringBuilder log = new StringBuilder();
            Action<string, int> report = delegate(string message, int percent)
            {
                log.AppendLine(message);
                if (progress != null)
                {
                    progress(message, percent);
                }
            };

            string tempDir = null;
            try
            {
                if (options == null)
                {
                    throw new ArgumentNullException("options");
                }

                string kind = (options.Kind ?? "").Trim().ToLowerInvariant();
                if (kind != "bat" && kind != "hta")
                {
                    throw new Exception("Choose a batch or HTA source file first.");
                }

                if (string.IsNullOrEmpty(options.InputPath) || !File.Exists(options.InputPath))
                {
                    throw new Exception("The source file could not be found.");
                }

                if (string.IsNullOrEmpty(options.OutputPath))
                {
                    throw new Exception("Choose where the executable should be saved.");
                }

                string outputPath = Path.GetFullPath(options.OutputPath);
                if (!outputPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    outputPath += ".exe";
                }

                string inputPath = Path.GetFullPath(options.InputPath);
                if (string.Equals(inputPath, outputPath, StringComparison.OrdinalIgnoreCase))
                {
                    throw new Exception("The output executable cannot replace the source file.");
                }

                string csc = FindCsc();
                if (string.IsNullOrEmpty(csc))
                {
                    throw new Exception("The Windows C# compiler (csc.exe) was not found. BAT&HTA2EXE needs .NET Framework 4.x.");
                }

                string outputDir = Path.GetDirectoryName(outputPath);
                if (string.IsNullOrEmpty(outputDir))
                {
                    outputDir = Environment.CurrentDirectory;
                }
                Directory.CreateDirectory(outputDir);

                if (File.Exists(outputPath))
                {
                    try
                    {
                        File.SetAttributes(outputPath, FileAttributes.Normal);
                    }
                    catch
                    {
                    }
                }

                report("Reading source file", 10);
                byte[] payload = File.ReadAllBytes(inputPath);
                if (payload.Length == 0)
                {
                    throw new Exception("The source file is empty.");
                }

                if (kind == "hta")
                {
                    report(options.Frameless ? "Preparing frameless HTA" : "Preparing HTA runtime", 24);
                    payload = PrepareHta(payload, options.Frameless);
                }

                string title = Clean(options.Title);
                if (title.Length == 0)
                {
                    title = Path.GetFileNameWithoutExtension(inputPath);
                }

                string publisher = Clean(options.Publisher);
                if (publisher.Length == 0)
                {
                    publisher = BuildInfo.AuthorName;
                }

                string description = Clean(options.Description);
                if (description.Length == 0)
                {
                    description = "Packaged with " + BuildInfo.AppName;
                }

                string version = NormalizeVersion(options.Version);

                tempDir = Path.Combine(Path.GetTempPath(), "BATHTA2EXE", "build_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempDir);

                report("Generating launcher", 38);
                string launcherPath = Path.Combine(tempDir, "Launcher.cs");
                string launcher = GenerateLauncher(options, payload, title, publisher, description, version);
                File.WriteAllText(launcherPath, launcher, new UTF8Encoding(true));

                report("Preparing application manifest", 50);
                string manifestPath = Path.Combine(tempDir, "app.manifest");
                File.WriteAllText(manifestPath, GenerateManifest(options.Admin), new UTF8Encoding(false));

                string iconPath = Clean(options.IconPath);
                if (iconPath.Length == 0 || !File.Exists(iconPath))
                {
                    iconPath = defaultIcon;
                }

                string target = (kind == "hta" || !options.Console) ? "winexe" : "exe";
                string cscArgs = BuildCscArguments(target, outputPath, iconPath, manifestPath, launcherPath);

                report("Compiling with csc", 64);
                ProcessStartInfo psi = new ProcessStartInfo(csc);
                psi.Arguments = cscArgs;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WorkingDirectory = tempDir;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;

                StringBuilder compilerOutput = new StringBuilder();
                DataReceivedEventHandler collect = delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data != null)
                    {
                        lock (compilerOutput)
                        {
                            compilerOutput.AppendLine(e.Data);
                        }
                    }
                };

                using (Process process = new Process())
                {
                    process.StartInfo = psi;
                    process.OutputDataReceived += collect;
                    process.ErrorDataReceived += collect;
                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();

                    if (!process.WaitForExit(120000))
                    {
                        try { process.Kill(); } catch { }
                        throw new Exception("Compilation timed out after two minutes.");
                    }
                    process.WaitForExit();

                    if (process.ExitCode != 0 || !File.Exists(outputPath))
                    {
                        string details = compilerOutput.ToString().Trim();
                        if (details.Length > 2400)
                        {
                            details = details.Substring(details.Length - 2400);
                        }
                        throw new Exception("The C# compiler reported an error.\n\n" + details);
                    }
                }

                FileInfo info = new FileInfo(outputPath);
                watch.Stop();
                report("Executable created", 100);

                BuildResult result = new BuildResult();
                result.Ok = true;
                result.ExePath = outputPath;
                result.Size = info.Length;
                result.DurationMs = (int)watch.ElapsedMilliseconds;
                result.Log = log.ToString();
                return result;
            }
            catch (Exception ex)
            {
                watch.Stop();
                BuildResult result = new BuildResult();
                result.Ok = false;
                result.Error = ex.Message;
                result.DurationMs = (int)watch.ElapsedMilliseconds;
                result.Log = log.ToString();
                return result;
            }
            finally
            {
                if (tempDir != null)
                {
                    try { Directory.Delete(tempDir, true); } catch { }
                }
            }
        }

        private static string BuildCscArguments(string target, string outputPath, string iconPath, string manifestPath, string launcherPath)
        {
            StringBuilder args = new StringBuilder();
            args.Append("/nologo /optimize+ /platform:anycpu ");
            args.Append("/target:").Append(target).Append(' ');
            args.Append("/out:").Append(Quote(outputPath)).Append(' ');
            args.Append("/reference:System.dll ");
            args.Append("/win32manifest:").Append(Quote(manifestPath)).Append(' ');
            if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
            {
                args.Append("/win32icon:").Append(Quote(iconPath)).Append(' ');
            }
            args.Append(Quote(launcherPath));
            return args.ToString();
        }

        private static string GenerateLauncher(BuildOptions options, byte[] payload, string title, string publisher, string description, string version)
        {
            bool hta = string.Equals(options.Kind, "hta", StringComparison.OrdinalIgnoreCase);
            string extension = hta ? ".hta" : ".bat";
            string base64 = Convert.ToBase64String(payload);
            string copyright = "Copyright (c) " + DateTime.Now.Year + " " + publisher;

            StringBuilder sb = new StringBuilder(payload.Length / 3 * 4 + 4096);
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Diagnostics;");
            sb.AppendLine("using System.IO;");
            sb.AppendLine("using System.Reflection;");
            sb.AppendLine("using System.Runtime.InteropServices;");
            sb.AppendLine("using System.Text;");
            sb.AppendLine();
            sb.AppendLine("[assembly: AssemblyTitle(" + Literal(title) + ")]");
            sb.AppendLine("[assembly: AssemblyDescription(" + Literal(description) + ")]");
            sb.AppendLine("[assembly: AssemblyCompany(" + Literal(publisher) + ")]");
            sb.AppendLine("[assembly: AssemblyProduct(" + Literal(title) + ")]");
            sb.AppendLine("[assembly: AssemblyCopyright(" + Literal(copyright) + ")]");
            sb.AppendLine("[assembly: AssemblyVersion(" + Literal(version) + ")]");
            sb.AppendLine("[assembly: AssemblyFileVersion(" + Literal(version) + ")]");
            sb.AppendLine();
            sb.AppendLine("internal static class Program");
            sb.AppendLine("{");
            sb.AppendLine("    private const string Payload = @\"" + base64 + "\";");
            sb.AppendLine();
            sb.AppendLine("    private static int Main(string[] args)");
            sb.AppendLine("    {");
            sb.AppendLine("        string dir = AppDomain.CurrentDomain.BaseDirectory;");
            sb.AppendLine("        string fileName = \".b2e_\" + Guid.NewGuid().ToString(\"N\") + \"" + extension + "\";");
            sb.AppendLine("        string path = Path.Combine(dir, fileName);");
            sb.AppendLine("        try");
            sb.AppendLine("        {");
            sb.AppendLine("            File.WriteAllBytes(path, Convert.FromBase64String(Payload));");
            sb.AppendLine("            try { File.SetAttributes(path, FileAttributes.Hidden); } catch { }");
            sb.AppendLine("        }");
            sb.AppendLine("        catch");
            sb.AppendLine("        {");
            sb.AppendLine("            path = Path.Combine(Path.GetTempPath(), fileName);");
            sb.AppendLine("            File.WriteAllBytes(path, Convert.FromBase64String(Payload));");
            sb.AppendLine("            try { File.SetAttributes(path, FileAttributes.Hidden); } catch { }");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        try");
            sb.AppendLine("        {");
            if (hta)
            {
                sb.AppendLine("            string mshta = Path.Combine(Environment.SystemDirectory, \"mshta.exe\");");
                sb.AppendLine("            if (!File.Exists(mshta)) mshta = \"mshta.exe\";");
                sb.AppendLine("            ProcessStartInfo psi = new ProcessStartInfo(mshta, \"\\\"\" + path + \"\\\"\");");
                sb.AppendLine("            psi.UseShellExecute = false;");
                sb.AppendLine("            psi.CreateNoWindow = true;");
                sb.AppendLine("            psi.WorkingDirectory = dir;");
                sb.AppendLine("            Process process = Process.Start(psi);");
                sb.AppendLine("            if (process == null) return 1;");
                sb.AppendLine("            Chrome.Remove(process.Id);");
                sb.AppendLine("            process.WaitForExit();");
                sb.AppendLine("            return process.ExitCode;");
            }
            else
            {
                sb.AppendLine("            string cmdArgs = \"/c \\\"\\\"\" + path + \"\\\"\";");
                sb.AppendLine("            for (int i = 0; i < args.Length; i++)");
                sb.AppendLine("            {");
                sb.AppendLine("                cmdArgs += \" \\\"\" + args[i].Replace(\"\\\"\", \"\\\\\\\"\") + \"\\\"\";");
                sb.AppendLine("            }");
                sb.AppendLine("            cmdArgs += \"\\\"\";");
                sb.AppendLine("            ProcessStartInfo psi = new ProcessStartInfo(\"cmd.exe\", cmdArgs);");
                sb.AppendLine("            psi.UseShellExecute = false;");
                sb.AppendLine("            psi.CreateNoWindow = " + (options.Console ? "false" : "true") + ";");
                sb.AppendLine("            psi.WorkingDirectory = dir;");
                sb.AppendLine("            Process process = Process.Start(psi);");
                sb.AppendLine("            if (process == null) return 1;");
                sb.AppendLine("            process.WaitForExit();");
                sb.AppendLine("            return process.ExitCode;");
            }
            sb.AppendLine("        }");
            sb.AppendLine("        finally");
            sb.AppendLine("        {");
            sb.AppendLine("            try { File.Delete(path); } catch { }");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            if (hta)
            {
                AppendChromeHelper(sb);
            }
            return sb.ToString();
        }

        private static void AppendChromeHelper(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine("internal static class Chrome");
            sb.AppendLine("{");
            sb.AppendLine("    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);");
            sb.AppendLine();
            sb.AppendLine("    private const int GWL_STYLE = -16;");
            sb.AppendLine("    private const int GWL_EXSTYLE = -20;");
            sb.AppendLine("    private const long WS_CAPTION = 0x00C00000L;");
            sb.AppendLine("    private const long WS_THICKFRAME = 0x00040000L;");
            sb.AppendLine("    private const long WS_MINIMIZEBOX = 0x00020000L;");
            sb.AppendLine("    private const long WS_MAXIMIZEBOX = 0x00010000L;");
            sb.AppendLine("    private const long WS_SYSMENU = 0x00080000L;");
            sb.AppendLine("    private const long WS_BORDER = 0x00800000L;");
            sb.AppendLine("    private const long WS_DLGFRAME = 0x00400000L;");
            sb.AppendLine("    private const long WS_EX_DLGMODALFRAME = 0x00000001L;");
            sb.AppendLine("    private const long WS_EX_CLIENTEDGE = 0x00000200L;");
            sb.AppendLine("    private const long WS_EX_WINDOWEDGE = 0x00000100L;");
            sb.AppendLine("    private const uint SWP_NOSIZE = 0x0001;");
            sb.AppendLine("    private const uint SWP_NOMOVE = 0x0002;");
            sb.AppendLine("    private const uint SWP_NOZORDER = 0x0004;");
            sb.AppendLine("    private const uint SWP_NOACTIVATE = 0x0010;");
            sb.AppendLine("    private const uint SWP_FRAMECHANGED = 0x0020;");
            sb.AppendLine();
            sb.AppendLine("    [StructLayout(LayoutKind.Sequential)]");
            sb.AppendLine("    private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }");
            sb.AppendLine();
            sb.AppendLine("    [DllImport(\"user32.dll\")]");
            sb.AppendLine("    private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);");
            sb.AppendLine();
            sb.AppendLine("    [DllImport(\"user32.dll\")]");
            sb.AppendLine("    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);");
            sb.AppendLine();
            sb.AppendLine("    [DllImport(\"user32.dll\")]");
            sb.AppendLine("    private static extern bool IsWindowVisible(IntPtr hWnd);");
            sb.AppendLine();
            sb.AppendLine("    [DllImport(\"user32.dll\")]");
            sb.AppendLine("    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);");
            sb.AppendLine();
            sb.AppendLine("    [DllImport(\"user32.dll\", EntryPoint = \"GetWindowLongPtrW\")]");
            sb.AppendLine("    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int index);");
            sb.AppendLine();
            sb.AppendLine("    [DllImport(\"user32.dll\", EntryPoint = \"GetWindowLongW\")]");
            sb.AppendLine("    private static extern IntPtr GetWindowLongPtr32(IntPtr hWnd, int index);");
            sb.AppendLine();
            sb.AppendLine("    [DllImport(\"user32.dll\", EntryPoint = \"SetWindowLongPtrW\")]");
            sb.AppendLine("    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int index, IntPtr value);");
            sb.AppendLine();
            sb.AppendLine("    [DllImport(\"user32.dll\", EntryPoint = \"SetWindowLongW\")]");
            sb.AppendLine("    private static extern IntPtr SetWindowLongPtr32(IntPtr hWnd, int index, IntPtr value);");
            sb.AppendLine();
            sb.AppendLine("    [DllImport(\"user32.dll\")]");
            sb.AppendLine("    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);");
            sb.AppendLine();
            sb.AppendLine("    private static IntPtr GetWindowLongPtr(IntPtr hWnd, int index)");
            sb.AppendLine("    {");
            sb.AppendLine("        return IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, index) : GetWindowLongPtr32(hWnd, index);");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    private static IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value)");
            sb.AppendLine("    {");
            sb.AppendLine("        return IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, index, value) : SetWindowLongPtr32(hWnd, index, value);");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    public static void Remove(int processId)");
            sb.AppendLine("    {");
            sb.AppendLine("        IntPtr hwnd = IntPtr.Zero;");
            sb.AppendLine("        for (int i = 0; i < 400; i++)");
            sb.AppendLine("        {");
            sb.AppendLine("            hwnd = Find((uint)processId);");
            sb.AppendLine("            if (hwnd != IntPtr.Zero) break;");
            sb.AppendLine("            System.Threading.Thread.Sleep(25);");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        if (hwnd == IntPtr.Zero) return;");
            sb.AppendLine();
            sb.AppendLine("        long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();");
            sb.AppendLine("        style &= ~(WS_CAPTION | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU | WS_BORDER | WS_DLGFRAME);");
            sb.AppendLine("        SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(style));");
            sb.AppendLine();
            sb.AppendLine("        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();");
            sb.AppendLine("        exStyle &= ~(WS_EX_DLGMODALFRAME | WS_EX_CLIENTEDGE | WS_EX_WINDOWEDGE);");
            sb.AppendLine("        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));");
            sb.AppendLine();
            sb.AppendLine("        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,");
            sb.AppendLine("            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);");
            sb.AppendLine();
            sb.AppendLine("        RECT bounds;");
            sb.AppendLine("        if (GetWindowRect(hwnd, out bounds))");
            sb.AppendLine("        {");
            sb.AppendLine("            int width = bounds.Right - bounds.Left;");
            sb.AppendLine("            int height = bounds.Bottom - bounds.Top;");
            sb.AppendLine("            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, width + 1, height + 1,");
            sb.AppendLine("                SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);");
            sb.AppendLine("            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, width, height,");
            sb.AppendLine("                SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    private static IntPtr Find(uint processId)");
            sb.AppendLine("    {");
            sb.AppendLine("        IntPtr best = IntPtr.Zero;");
            sb.AppendLine("        int bestArea = 0;");
            sb.AppendLine("        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)");
            sb.AppendLine("        {");
            sb.AppendLine("            uint pid;");
            sb.AppendLine("            GetWindowThreadProcessId(hWnd, out pid);");
            sb.AppendLine("            if (pid != processId || !IsWindowVisible(hWnd)) return true;");
            sb.AppendLine();
            sb.AppendLine("            RECT rect;");
            sb.AppendLine("            if (!GetWindowRect(hWnd, out rect)) return true;");
            sb.AppendLine();
            sb.AppendLine("            int area = (rect.Right - rect.Left) * (rect.Bottom - rect.Top);");
            sb.AppendLine("            if (area > bestArea)");
            sb.AppendLine("            {");
            sb.AppendLine("                bestArea = area;");
            sb.AppendLine("                best = hWnd;");
            sb.AppendLine("            }");
            sb.AppendLine("            return true;");
            sb.AppendLine("        }, IntPtr.Zero);");
            sb.AppendLine("        return best;");
            sb.AppendLine("    }");
            sb.AppendLine("}");
        }

        private static string GenerateManifest(bool admin)
        {
            string level = admin ? "requireAdministrator" : "asInvoker";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            sb.AppendLine("<assembly manifestVersion=\"1.0\" xmlns=\"urn:schemas-microsoft-com:asm.v1\">");
            sb.AppendLine("  <assemblyIdentity version=\"1.0.0.0\" name=\"B2E.Generated.App\" />");
            sb.AppendLine("  <trustInfo xmlns=\"urn:schemas-microsoft-com:asm.v2\">");
            sb.AppendLine("    <security>");
            sb.AppendLine("      <requestedPrivileges xmlns=\"urn:schemas-microsoft-com:asm.v3\">");
            sb.AppendLine("        <requestedExecutionLevel level=\"" + level + "\" uiAccess=\"false\" />");
            sb.AppendLine("      </requestedPrivileges>");
            sb.AppendLine("    </security>");
            sb.AppendLine("  </trustInfo>");
            sb.AppendLine("  <compatibility xmlns=\"urn:schemas-microsoft-com:compatibility.v1\">");
            sb.AppendLine("    <application>");
            sb.AppendLine("      <supportedOS Id=\"{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}\" />");
            sb.AppendLine("      <supportedOS Id=\"{1f676c76-80e1-4239-95bb-83d0f6d0da78}\" />");
            sb.AppendLine("    </application>");
            sb.AppendLine("  </compatibility>");
            sb.AppendLine("  <application xmlns=\"urn:schemas-microsoft-com:asm.v3\">");
            sb.AppendLine("    <windowsSettings>");
            sb.AppendLine("      <dpiAware xmlns=\"http://schemas.microsoft.com/SMI/2005/WindowsSettings\">true/pm</dpiAware>");
            sb.AppendLine("      <dpiAwareness xmlns=\"http://schemas.microsoft.com/SMI/2016/WindowsSettings\">PerMonitorV2, PerMonitor</dpiAwareness>");
            sb.AppendLine("      <longPathAware xmlns=\"http://schemas.microsoft.com/SMI/2016/WindowsSettings\">true</longPathAware>");
            sb.AppendLine("    </windowsSettings>");
            sb.AppendLine("  </application>");
            sb.AppendLine("</assembly>");
            return sb.ToString();
        }

        private static byte[] PrepareHta(byte[] bytes, bool frameless)
        {
            Encoding encoding;
            int offset;
            string text = DecodeText(bytes, out encoding, out offset);
            string patched = text;
            if (frameless)
            {
                patched = ApplyFramelessChrome(patched);
            }
            patched = EnsureEdgeMode(patched);
            byte[] body = encoding.GetBytes(patched);
            byte[] preamble = encoding.GetPreamble();
            if (preamble == null || preamble.Length == 0)
            {
                return body;
            }

            byte[] result = new byte[preamble.Length + body.Length];
            Buffer.BlockCopy(preamble, 0, result, 0, preamble.Length);
            Buffer.BlockCopy(body, 0, result, preamble.Length, body.Length);
            return result;
        }

        private static string EnsureEdgeMode(string text)
        {
            Match existing = EdgeModeRegex.Match(text);
            string meta;
            if (existing.Success)
            {
                meta = existing.Value;
                text = text.Remove(existing.Index, existing.Length);
            }
            else
            {
                // IE 11 document mode disables VBScript inside HTAs. Use IE 10 when
                // the source leans on VBScript, and the newest engine otherwise.
                string mode = VbScriptRegex.IsMatch(text) ? "IE=10" : "IE=edge";
                meta = "<meta http-equiv=\"X-UA-Compatible\" content=\"" + mode + "\" />";
            }

            // The HTA:APPLICATION tag only takes effect when it comes before the
            // compatibility meta, so place the meta directly after that tag.
            Match hta = HtaTagRegex.Match(text);
            if (hta.Success)
            {
                return text.Insert(hta.Index + hta.Length, "\r\n" + meta);
            }

            Match head = HeadRegex.Match(text);
            if (head.Success)
            {
                return text.Insert(head.Index + head.Length, "\r\n" + meta);
            }

            Match html = HtmlRegex.Match(text);
            if (html.Success)
            {
                return text.Insert(html.Index + html.Length, "\r\n" + meta);
            }

            return meta + "\r\n" + text;
        }

        private static string ApplyFramelessChrome(string text)
        {
            Match match = HtaTagRegex.Match(text);
            string tag;
            if (match.Success)
            {
                tag = match.Value;
                text = text.Remove(match.Index, match.Length);
            }
            else
            {
                tag = "<hta:application />";
            }

            tag = SetAttribute(tag, "border", "none");
            tag = SetAttribute(tag, "caption", "no");
            tag = SetAttribute(tag, "maximizebutton", "no");
            tag = SetAttribute(tag, "minimizebutton", "no");
            tag = SetAttribute(tag, "sysmenu", "no");
            tag = SetAttribute(tag, "innerborder", "no");
            tag = SetAttribute(tag, "showintaskbar", "yes");

            // mshta only honours the HTA attributes (including border="none")
            // when the element is the first entry inside <head>. Move it there.
            Match head = HeadRegex.Match(text);
            if (head.Success)
            {
                return text.Insert(head.Index + head.Length, "\r\n" + tag);
            }

            Match html = HtmlRegex.Match(text);
            if (html.Success)
            {
                return text.Insert(html.Index + html.Length, "\r\n" + tag);
            }

            return tag + "\r\n" + text;
        }

        private static string SetAttribute(string tag, string name, string value)
        {
            string pattern = "(?i)\\b" + Regex.Escape(name) + "\\s*=\\s*(?:\"[^\"]*\"|'[^']*'|[^\\s>]+)";
            string replacement = name + "=\"" + value + "\"";
            Regex attribute = new Regex(pattern);
            if (attribute.IsMatch(tag))
            {
                return attribute.Replace(tag, replacement, 1);
            }

            int selfClose = tag.LastIndexOf("/>", StringComparison.Ordinal);
            if (selfClose >= 0)
            {
                return tag.Insert(selfClose, " " + replacement);
            }

            int close = tag.LastIndexOf('>');
            if (close >= 0)
            {
                return tag.Insert(close, " " + replacement);
            }

            return tag;
        }

        private static string DecodeText(byte[] bytes, out Encoding encoding, out int offset)
        {
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                encoding = new UTF8Encoding(true);
                offset = 3;
                return encoding.GetString(bytes, offset, bytes.Length - offset);
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                encoding = new UnicodeEncoding(false, true);
                offset = 2;
                return encoding.GetString(bytes, offset, bytes.Length - offset);
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                encoding = new UnicodeEncoding(true, true);
                offset = 2;
                return encoding.GetString(bytes, offset, bytes.Length - offset);
            }

            try
            {
                UTF8Encoding strict = new UTF8Encoding(false, true);
                string utf8 = strict.GetString(bytes);
                encoding = new UTF8Encoding(false);
                offset = 0;
                return utf8;
            }
            catch (DecoderFallbackException)
            {
                encoding = Encoding.Default;
                offset = 0;
                return encoding.GetString(bytes);
            }
        }

        private static string NormalizeVersion(string value)
        {
            string text = Clean(value);
            if (text.Length == 0)
            {
                text = "1.0.0.0";
            }

            try
            {
                Version version = new Version(text);
                int major = Math.Max(0, version.Major);
                int minor = Math.Max(0, version.Minor);
                int build = version.Build < 0 ? 0 : version.Build;
                int revision = version.Revision < 0 ? 0 : version.Revision;
                return major + "." + minor + "." + build + "." + revision;
            }
            catch
            {
                return "1.0.0.0";
            }
        }

        private static string Clean(string value)
        {
            return (value ?? "").Trim();
        }

        private static string Quote(string value)
        {
            return "\"" + (value ?? "").Replace("\"", "\\\"") + "\"";
        }

        private static string Literal(string value)
        {
            string text = value ?? "";
            return "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n") + "\"";
        }
    }
}
