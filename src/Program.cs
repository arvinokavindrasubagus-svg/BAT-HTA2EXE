using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BatHta2Exe
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                Bootstrap.Initialize();
                Application.Run(new MainForm(args));
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "BAT&HTA2EXE could not start.\n\n" + ex.Message,
                    BuildInfo.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }

    internal static class Bootstrap
    {
        public static string DataDir { get; private set; }
        public static string RuntimeDir { get; private set; }
        public static string UiDir { get; private set; }
        public static string ScriptIconPath { get; private set; }

        private static bool _initialized;

        public static void Initialize()
        {
            if (_initialized)
            {
                return;
            }

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            DataDir = Path.Combine(local, "BAT&HTA2EXE");
            string stamp = BuildInfo.BuildStamp;
            if (string.IsNullOrEmpty(stamp))
            {
                stamp = "dev";
            }

            RuntimeDir = Path.Combine(DataDir, "runtime", stamp);
            UiDir = Path.Combine(DataDir, "ui", stamp);
            ScriptIconPath = Path.Combine(DataDir, "script.ico");

            Directory.CreateDirectory(RuntimeDir);
            Directory.CreateDirectory(UiDir);

            Extract("lib.Microsoft.Web.WebView2.Core.dll", Path.Combine(RuntimeDir, "Microsoft.Web.WebView2.Core.dll"));
            Extract("lib.Microsoft.Web.WebView2.WinForms.dll", Path.Combine(RuntimeDir, "Microsoft.Web.WebView2.WinForms.dll"));
            Extract("lib.WebView2Loader.dll", Path.Combine(RuntimeDir, "WebView2Loader.dll"));
            Extract("ui.index.html", Path.Combine(UiDir, "index.html"));
            Extract("ui.styles.css", Path.Combine(UiDir, "styles.css"));
            Extract("ui.app.js", Path.Combine(UiDir, "app.js"));
            Extract("app.script.ico", ScriptIconPath);

            AppDomain.CurrentDomain.AssemblyResolve += ResolveAssembly;
            SetDllDirectory(RuntimeDir);
            LoadLibrary(Path.Combine(RuntimeDir, "WebView2Loader.dll"));
            _initialized = true;
        }

        private static void Extract(string resourceName, string destination)
        {
            if (File.Exists(destination))
            {
                return;
            }

            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream input = asm.GetManifestResourceStream(resourceName))
            {
                if (input == null)
                {
                    throw new InvalidOperationException("Missing embedded resource: " + resourceName);
                }

                string tmp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (FileStream output = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    input.CopyTo(output);
                }

                try
                {
                    if (File.Exists(destination))
                    {
                        File.Delete(destination);
                    }
                    File.Move(tmp, destination);
                }
                catch
                {
                    try { File.Delete(tmp); } catch { }
                    if (!File.Exists(destination))
                    {
                        throw;
                    }
                }
            }
        }

        private static Assembly ResolveAssembly(object sender, ResolveEventArgs args)
        {
            try
            {
                AssemblyName name = new AssemblyName(args.Name);
                string path = Path.Combine(RuntimeDir, name.Name + ".dll");
                if (File.Exists(path))
                {
                    return Assembly.LoadFrom(path);
                }
            }
            catch
            {
            }
            return null;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string fileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string pathName);
    }
}
