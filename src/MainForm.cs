using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace BatHta2Exe
{
    internal sealed class MainForm : Form
    {
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private WebView2 _webView;
        private bool _ready;
        private volatile bool _building;
        private string _pendingFile;

        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HTCAPTION = 0x2;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;

        public MainForm(string[] args)
        {
            _json.MaxJsonLength = int.MaxValue;
            _json.RecursionLimit = 200;

            Text = BuildInfo.AppName;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(1000, 660);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.FromArgb(10, 14, 22);
            DoubleBuffered = true;
            ShowInTaskbar = true;
            AllowDrop = true;
            KeyPreview = true;

            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int width = Math.Min(1260, Math.Max(1020, area.Width - 120));
            int height = Math.Min(880, Math.Max(680, area.Height - 100));
            Size = new Size(width, height);

            _pendingFile = FindFileArgument(args);

            _webView = new WebView2();
            _webView.Dock = DockStyle.Fill;
            _webView.DefaultBackgroundColor = Color.FromArgb(10, 14, 22);
            _webView.AllowExternalDrop = true;
            Controls.Add(_webView);

            Load += OnLoad;
            Resize += OnResize;
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            _webView.DragEnter += OnDragEnter;
            _webView.DragDrop += OnDragDrop;
            FormClosing += OnFormClosing;
        }

        private async void OnLoad(object sender, EventArgs e)
        {
            try
            {
                ApplyWindowAppearance();

                string userData = Path.Combine(Bootstrap.DataDir, "WebView2");
                Directory.CreateDirectory(userData);
                CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(null, userData, null);
                await _webView.EnsureCoreWebView2Async(environment);

                CoreWebView2 core = _webView.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.SetVirtualHostNameToFolderMapping("bathta2exe.local", Bootstrap.UiDir, CoreWebView2HostResourceAccessKind.Allow);
                core.WebMessageReceived += OnWebMessage;
                core.NavigationCompleted += OnNavigationCompleted;
                core.Navigate("https://bathta2exe.local/index.html");
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    "The interface could not be loaded. The Microsoft Edge WebView2 runtime may be missing.\n\n" + ex.Message,
                    BuildInfo.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                Close();
            }
        }

        private void ApplyWindowAppearance()
        {
            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(Handle, 19, ref dark, sizeof(int));
                }
                int round = 2;
                DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
            }
            catch
            {
            }
        }

        private void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (!e.IsSuccess)
            {
                return;
            }

            _ready = true;
            PostEvent("app.ready", BuildAppInfo());
            if (!string.IsNullOrEmpty(_pendingFile))
            {
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["path"] = _pendingFile;
                PostEvent("file.dropped", payload);
                _pendingFile = null;
            }
        }

        private void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            Dictionary<string, object> message;
            try
            {
                message = _json.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson);
            }
            catch
            {
                return;
            }

            if (message == null)
            {
                return;
            }

            int id = GetInt(message, "id", 0);
            string command = GetString(message, "cmd", "");
            Dictionary<string, object> args = null;
            if (message.ContainsKey("args"))
            {
                args = message["args"] as Dictionary<string, object>;
            }

            try
            {
                if (command == "file.drop")
                {
                    string dropped = GetDroppedFilePath(e);
                    if (!string.IsNullOrEmpty(dropped) && IsSupported(dropped))
                    {
                        Dictionary<string, object> payload = new Dictionary<string, object>();
                        payload["path"] = dropped;
                        PostEvent("file.dropped", payload);
                    }
                    return;
                }

                if (command == "build.start")
                {
                    StartBuild(id, args);
                    return;
                }

                object data = HandleCommand(command, args);
                Reply(id, true, data, null);
            }
            catch (Exception ex)
            {
                Reply(id, false, null, ex.Message);
            }
        }

        private object HandleCommand(string command, Dictionary<string, object> args)
        {
            switch (command)
            {
                case "app.info":
                    return BuildAppInfo();
                case "dialog.openSource":
                    return OpenSourceDialog(GetString(args, "kind", "bat"));
                case "dialog.saveExe":
                    return SaveExeDialog(args);
                case "dialog.pickFolder":
                    return PickFolder(args);
                case "dialog.pickIcon":
                    return PickIcon();
                case "file.inspect":
                    return InspectFile(GetString(args, "path", ""));
                case "icon.preview":
                    return PreviewIcon(GetString(args, "path", ""));
                case "shell.openFolder":
                    OpenFolder(GetString(args, "path", ""));
                    return null;
                case "shell.run":
                    RunFile(GetString(args, "path", ""));
                    return null;
                case "shell.openUrl":
                    OpenUrl(GetString(args, "url", ""));
                    return null;
                case "clipboard.write":
                    Clipboard.SetText(GetString(args, "text", ""));
                    return null;
                case "window.minimize":
                    WindowState = FormWindowState.Minimized;
                    return null;
                case "window.toggleMax":
                    ToggleMaximized();
                    return WindowState == FormWindowState.Maximized;
                case "window.close":
                    Close();
                    return null;
                case "window.drag":
                    StartWindowDrag();
                    return null;
                case "window.resize":
                    StartWindowResize(GetString(args, "direction", ""));
                    return null;
                case "window.state":
                    return WindowState == FormWindowState.Maximized;
                default:
                    throw new Exception("Unknown command: " + command);
            }
        }

        private Dictionary<string, object> BuildAppInfo()
        {
            string csc = Converter.FindCsc();
            string cscVersion = "";
            if (!string.IsNullOrEmpty(csc))
            {
                try
                {
                    cscVersion = FileVersionInfo.GetVersionInfo(csc).FileVersion;
                }
                catch
                {
                }
            }

            string webViewVersion = "";
            try
            {
                if (_webView.CoreWebView2 != null)
                {
                    webViewVersion = _webView.CoreWebView2.Environment.BrowserVersionString;
                }
            }
            catch
            {
            }

            Dictionary<string, object> info = new Dictionary<string, object>();
            info["name"] = BuildInfo.AppName;
            info["productName"] = BuildInfo.ProductName;
            info["version"] = BuildInfo.Version;
            info["author"] = BuildInfo.AuthorName;
            info["email"] = BuildInfo.AuthorEmail;
            info["authorUrl"] = BuildInfo.AuthorUrl;
            info["description"] = BuildInfo.Description;
            info["copyright"] = BuildInfo.Copyright;
            info["homepage"] = BuildInfo.Homepage;
            info["appId"] = BuildInfo.AppId;
            info["csc"] = csc ?? "";
            info["cscVersion"] = cscVersion;
            info["webview"] = webViewVersion;
            info["os"] = Environment.OSVersion.VersionString;
            info["arch"] = IntPtr.Size == 8 ? "x64" : "x86";
            info["defaultPublisher"] = BuildInfo.AuthorName;
            return info;
        }

        private string OpenSourceDialog(string kind)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                bool hta = string.Equals(kind, "hta", StringComparison.OrdinalIgnoreCase);
                dialog.Title = hta ? "Choose an HTA source" : "Choose a batch script";
                dialog.CheckFileExists = true;
                dialog.Multiselect = false;
                // Always list every supported source type so an HTA or HTML file can
                // be chosen even when the Batch script tab is active.
                dialog.Filter =
                    "Supported sources (*.bat;*.cmd;*.hta;*.html;*.htm)|*.bat;*.cmd;*.hta;*.html;*.htm|" +
                    "Batch scripts (*.bat;*.cmd)|*.bat;*.cmd|" +
                    "HTA apps (*.hta;*.html;*.htm)|*.hta;*.html;*.htm|" +
                    "All files (*.*)|*.*";
                dialog.FilterIndex = hta ? 3 : 1;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    Activate();
                    return dialog.FileName;
                }
            }
            return null;
        }

        private string SaveExeDialog(Dictionary<string, object> args)
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Save executable";
                dialog.Filter = "Windows executable (*.exe)|*.exe";
                dialog.DefaultExt = "exe";
                dialog.AddExtension = true;
                dialog.OverwritePrompt = true;
                dialog.FileName = GetString(args, "fileName", "app.exe");
                string initial = GetString(args, "directory", "");
                if (!string.IsNullOrEmpty(initial) && Directory.Exists(initial))
                {
                    dialog.InitialDirectory = initial;
                }
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    Activate();
                    return dialog.FileName;
                }
            }
            return null;
        }

        private string PickFolder(Dictionary<string, object> args)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Choose a destination folder";
                dialog.ShowNewFolderButton = true;
                string initial = GetString(args, "initial", "");
                if (!string.IsNullOrEmpty(initial) && Directory.Exists(initial))
                {
                    dialog.SelectedPath = initial;
                }
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    Activate();
                    return dialog.SelectedPath;
                }
            }
            return null;
        }

        private string PickIcon()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Choose an icon";
                dialog.CheckFileExists = true;
                dialog.Multiselect = false;
                dialog.Filter = "Icon files (*.ico)|*.ico|All files (*.*)|*.*";
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    Activate();
                    return dialog.FileName;
                }
            }
            return null;
        }

        private Dictionary<string, object> InspectFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                throw new Exception("That file no longer exists.");
            }

            string fullPath = Path.GetFullPath(path);
            FileInfo info = new FileInfo(fullPath);
            string extension = info.Extension.ToLowerInvariant();
            string kind = "bat";
            if (extension == ".hta" || extension == ".html" || extension == ".htm")
            {
                kind = "hta";
            }

            Dictionary<string, object> result = new Dictionary<string, object>();
            result["path"] = fullPath;
            result["name"] = info.Name;
            result["directory"] = info.DirectoryName;
            result["size"] = info.Length;
            result["modified"] = info.LastWriteTime.ToString("yyyy-MM-dd HH:mm");
            result["kind"] = kind;
            result["extension"] = extension;
            result["preview"] = ReadPreview(fullPath);
            return result;
        }

        private string ReadPreview(string path)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                int length = Math.Min(bytes.Length, 24000);
                byte[] slice = new byte[length];
                Buffer.BlockCopy(bytes, 0, slice, 0, length);

                Encoding encoding = Encoding.Default;
                int offset = 0;
                if (length >= 3 && slice[0] == 0xEF && slice[1] == 0xBB && slice[2] == 0xBF)
                {
                    encoding = new UTF8Encoding(false);
                    offset = 3;
                }
                else
                {
                    try
                    {
                        UTF8Encoding strict = new UTF8Encoding(false, true);
                        strict.GetString(slice);
                        encoding = new UTF8Encoding(false);
                    }
                    catch
                    {
                        encoding = Encoding.Default;
                    }
                }

                string text = encoding.GetString(slice, offset, slice.Length - offset);
                text = text.Replace("\r\n", "\n").Replace('\r', '\n');
                if (text.Length > 1600)
                {
                    text = text.Substring(0, 1600) + "\n...";
                }
                return text;
            }
            catch
            {
                return "";
            }
        }

        private string PreviewIcon(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return null;
            }

            FileInfo info = new FileInfo(path);
            if (info.Length > 2 * 1024 * 1024)
            {
                throw new Exception("That icon is larger than 2 MB.");
            }

            byte[] bytes = File.ReadAllBytes(path);
            string mime = info.Extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/x-icon";
            return "data:" + mime + ";base64," + Convert.ToBase64String(bytes);
        }

        private void StartBuild(int id, Dictionary<string, object> args)
        {
            if (_building)
            {
                Reply(id, false, null, "A build is already running.");
                return;
            }

            BuildOptions options = new BuildOptions();
            options.InputPath = GetString(args, "input", "");
            options.OutputPath = GetString(args, "output", "");
            options.Kind = GetString(args, "kind", "");
            options.IconPath = GetString(args, "icon", "");
            options.Admin = GetBool(args, "admin", false);
            options.Console = GetBool(args, "console", false);
            options.Frameless = GetBool(args, "frameless", true);
            options.Title = GetString(args, "title", "");
            options.Publisher = GetString(args, "publisher", "");
            options.Version = GetString(args, "version", "1.0.0.0");
            options.Description = GetString(args, "description", "");

            if (!Path.IsPathRooted(options.OutputPath) && !string.IsNullOrEmpty(options.InputPath))
            {
                string directory = Path.GetDirectoryName(Path.GetFullPath(options.InputPath));
                options.OutputPath = Path.Combine(directory, options.OutputPath);
            }

            _building = true;
            Task.Factory.StartNew(delegate
            {
                BuildResult result = null;
                try
                {
                    result = Converter.Build(options, delegate(string line, int percent)
                    {
                        Dictionary<string, object> progress = new Dictionary<string, object>();
                        progress["line"] = line;
                        progress["percent"] = percent;
                        PostEvent("build.progress", progress);
                    }, Bootstrap.ScriptIconPath);
                }
                catch (Exception ex)
                {
                    result = new BuildResult();
                    result.Ok = false;
                    result.Error = ex.Message;
                }
                finally
                {
                    _building = false;
                }

                if (result.Ok)
                {
                    Dictionary<string, object> data = new Dictionary<string, object>();
                    data["exePath"] = result.ExePath;
                    data["size"] = result.Size;
                    data["durationMs"] = result.DurationMs;
                    data["log"] = result.Log;
                    Reply(id, true, data, null);
                }
                else
                {
                    Reply(id, false, null, result.Error);
                }
            });
        }

        private void StartWindowDrag()
        {
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
        }

        private void StartWindowResize(string direction)
        {
            int hit = 0;
            switch ((direction ?? "").ToLowerInvariant())
            {
                case "n": hit = HTTOP; break;
                case "s": hit = HTBOTTOM; break;
                case "e": hit = HTRIGHT; break;
                case "w": hit = HTLEFT; break;
                case "ne": hit = HTTOPRIGHT; break;
                case "nw": hit = HTTOPLEFT; break;
                case "se": hit = HTBOTTOMRIGHT; break;
                case "sw": hit = HTBOTTOMLEFT; break;
            }

            if (hit != 0 && WindowState == FormWindowState.Normal)
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)hit, IntPtr.Zero);
            }
        }

        private void ToggleMaximized()
        {
            if (WindowState == FormWindowState.Maximized)
            {
                WindowState = FormWindowState.Normal;
            }
            else
            {
                MaximizedBounds = Screen.FromControl(this).WorkingArea;
                WindowState = FormWindowState.Maximized;
            }
        }

        private void OpenFolder(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new Exception("No path was provided.");
            }

            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
                return;
            }

            if (Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                return;
            }

            throw new Exception("That path no longer exists.");
        }

        private void RunFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                throw new Exception("That executable no longer exists.");
            }

            ProcessStartInfo psi = new ProcessStartInfo(path);
            psi.UseShellExecute = true;
            psi.WorkingDirectory = Path.GetDirectoryName(path);
            Process.Start(psi);
        }

        private void OpenUrl(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri))
            {
                throw new Exception("That link is not valid.");
            }

            if (uri.Scheme != "http" && uri.Scheme != "https")
            {
                throw new Exception("Only web links can be opened.");
            }

            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }

        private void OnResize(object sender, EventArgs e)
        {
            PostWindowState();
        }

        private void PostWindowState()
        {
            if (!_ready)
            {
                return;
            }

            Dictionary<string, object> state = new Dictionary<string, object>();
            state["maximized"] = WindowState == FormWindowState.Maximized;
            PostEvent("window.state", state);
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0 && IsSupported(files[0]))
                {
                    e.Effect = DragDropEffects.Copy;
                    return;
                }
            }
            e.Effect = DragDropEffects.None;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                return;
            }

            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null)
            {
                return;
            }

            for (int i = 0; i < files.Length; i++)
            {
                if (IsSupported(files[i]))
                {
                    Dictionary<string, object> payload = new Dictionary<string, object>();
                    payload["path"] = files[i];
                    PostEvent("file.dropped", payload);
                    Activate();
                    break;
                }
            }
        }

        private static string GetDroppedFilePath(CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                if (e.AdditionalObjects == null || e.AdditionalObjects.Count == 0)
                {
                    return null;
                }

                object item = e.AdditionalObjects[0];
                if (item == null)
                {
                    return null;
                }

                FileInfo file = item as FileInfo;
                if (file != null)
                {
                    return file.FullName;
                }

                CoreWebView2File webFile = item as CoreWebView2File;
                if (webFile != null)
                {
                    return webFile.Path;
                }

                string text = item as string;
                if (!string.IsNullOrEmpty(text))
                {
                    return text;
                }

                if (File.Exists(item.ToString()))
                {
                    return item.ToString();
                }
            }
            catch
            {
            }

            return null;
        }

        private static bool IsSupported(string path)
        {
            string extension = Path.GetExtension(path ?? "").ToLowerInvariant();
            return extension == ".bat" || extension == ".cmd" || extension == ".hta" || extension == ".html" || extension == ".htm";
        }

        private static string FindFileArgument(string[] args)
        {
            if (args == null)
            {
                return null;
            }

            for (int i = 0; i < args.Length; i++)
            {
                if (!string.IsNullOrEmpty(args[i]) && File.Exists(args[i]) && IsSupported(args[i]))
                {
                    return Path.GetFullPath(args[i]);
                }
            }
            return null;
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_building)
            {
                DialogResult answer = MessageBox.Show(
                    this,
                    "A build is still running. Close anyway?",
                    BuildInfo.AppName,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (answer != DialogResult.Yes)
                {
                    e.Cancel = true;
                }
            }
        }

        private void Reply(int id, bool ok, object data, string error)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["id"] = id;
            payload["ok"] = ok;
            payload["data"] = data;
            payload["error"] = error;
            PostJson(payload);
        }

        private void PostEvent(string name, object data)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["event"] = name;
            payload["data"] = data;
            PostJson(payload);
        }

        private void PostJson(Dictionary<string, object> payload)
        {
            if (IsDisposed || Disposing)
            {
                return;
            }

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<Dictionary<string, object>>(PostJson), payload);
                }
                catch
                {
                }
                return;
            }

            if (_webView == null || _webView.CoreWebView2 == null)
            {
                return;
            }

            try
            {
                _webView.CoreWebView2.PostWebMessageAsJson(_json.Serialize(payload));
            }
            catch
            {
            }
        }

        private static string GetString(Dictionary<string, object> values, string key, string fallback)
        {
            if (values == null || !values.ContainsKey(key) || values[key] == null)
            {
                return fallback;
            }
            return Convert.ToString(values[key]);
        }

        private static bool GetBool(Dictionary<string, object> values, string key, bool fallback)
        {
            if (values == null || !values.ContainsKey(key) || values[key] == null)
            {
                return fallback;
            }
            try
            {
                return Convert.ToBoolean(values[key]);
            }
            catch
            {
                return fallback;
            }
        }

        private static int GetInt(Dictionary<string, object> values, string key, int fallback)
        {
            if (values == null || !values.ContainsKey(key) || values[key] == null)
            {
                return fallback;
            }
            try
            {
                return Convert.ToInt32(values[key]);
            }
            catch
            {
                return fallback;
            }
        }

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }
}
