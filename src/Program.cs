using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("ScreenRecoder")]
[assembly: AssemblyProduct("ScreenRecoder")]
[assembly: AssemblyDescription("Window and region screen recorder")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0")]

namespace ScreenRecoder
{
    internal static class Program
    {
        internal static readonly string DataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScreenRecoder");

        [STAThread]
        private static void Main()
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolveEmbeddedAssembly;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            RunRecorder();
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void RunRecorder()
        {
            using (var window = new RecorderWindow())
                Application.Run(window);
        }

        private static Assembly ResolveEmbeddedAssembly(object sender, ResolveEventArgs args)
        {
            var name = new AssemblyName(args.Name).Name;
            if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.WinForms")
                return null;
            return Assembly.Load(ReadResource(name + ".dll"));
        }

        internal static byte[] ReadResource(string name)
        {
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (input == null) throw new InvalidOperationException("Missing embedded resource: " + name);
                using (var output = new MemoryStream())
                {
                    input.CopyTo(output);
                    return output.ToArray();
                }
            }
        }

        internal static string PrepareLoader()
        {
            var bytes = ReadResource("WebView2Loader.dll");
            using (var hash = SHA256.Create())
            {
                var expected = BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "");
                var folder = Path.Combine(DataFolder, "loader", "x64", expected);
                var target = Path.Combine(folder, "WebView2Loader.dll");
                Directory.CreateDirectory(folder);
                if (!File.Exists(target))
                {
                    var staged = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
                    try
                    {
                        File.WriteAllBytes(staged, bytes);
                        try { File.Move(staged, target); }
                        catch (IOException) { if (!File.Exists(target)) throw; }
                    }
                    finally { File.Delete(staged); }
                }
                using (var input = File.OpenRead(target))
                {
                    var actual = BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "");
                    if (actual != expected)
                        throw new IOException("WebView2 加载器校验失败。请检查 ScreenRecoder 的本地应用数据目录。");
                }
                return folder;
            }
        }
    }

    internal sealed class RecorderWindow : Form
    {
        private const string Home = "https://screenrecoder.invalid/index.html";
        private const string BlobPrefix = "blob:https://screenrecoder.invalid/";
        private readonly string folderConfig = Path.Combine(Program.DataFolder, "recording-folder.txt");
        private readonly string defaultFolder = GetDefaultFolder();
        private DesktopCapture desktop;
        private int desktopId;
        private readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill };
        private readonly Label loading = new Label
        {
            Dock = DockStyle.Fill,
            Text = "正在启动 ScreenRecoder…",
            TextAlign = ContentAlignment.MiddleCenter
        };

        internal RecorderWindow()
        {
            Text = "ScreenRecoder";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(860, 795);
            MinimumSize = new Size(640, 560);
            view.Visible = false;
            Controls.Add(view);
            Controls.Add(loading);
            Shown += InitializeView;
            FormClosed += (s, e) => StopDesktop();
        }

        private async void InitializeView(object sender, EventArgs args)
        {
            try
            {
                CoreWebView2Environment.SetLoaderDllFolderPath(Program.PrepareLoader());
                var environment = await CoreWebView2Environment.CreateAsync(
                    null, Path.Combine(Program.DataFolder, "WebView2"));
                if (IsDisposed) return;
                await view.EnsureCoreWebView2Async(environment);
                if (IsDisposed) return;
                var web = view.CoreWebView2;
                var document = Program.ReadResource("ScreenRecoder.html");
                web.Settings.AreDefaultContextMenusEnabled = false;
                web.Settings.AreBrowserAcceleratorKeysEnabled = false;
                web.Settings.AreDevToolsEnabled = false;
                web.NavigationStarting += (s, e) =>
                    e.Cancel = e.Uri != Home && !e.Uri.StartsWith(BlobPrefix, StringComparison.Ordinal);
                web.NewWindowRequested += (s, e) => e.Handled = true;
                web.AddWebResourceRequestedFilter("https://screenrecoder.invalid/*",
                    CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
                web.WebResourceRequested += (s, e) =>
                {
                    var rootRequest = e.Request.Uri == Home;
                    e.Response = environment.CreateWebResourceResponse(
                        rootRequest ? new MemoryStream(document, false) : null,
                        rootRequest ? 200 : 404, rootRequest ? "OK" : "Not Found",
                        "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
                };
                web.WebMessageReceived += OnWebMessage;
                web.DownloadStarting += OnDownloadStarting;
                web.NavigationCompleted += (s, e) =>
                {
                    if (!e.IsSuccess && !view.Visible)
                        loading.Text = "无法加载录制界面（" + e.WebErrorStatus + "）。";
                    else if (e.IsSuccess)
                    {
                        loading.Visible = false;
                        view.Visible = true;
                    }
                };
                web.Navigate(Home);
            }
            catch (Exception error)
            {
                if (!IsDisposed)
                    loading.Text = "ScreenRecoder 无法启动。请确认已安装 Microsoft Edge WebView2 Runtime。\n\n" + error.Message;
            }
        }

        private static string GetDefaultFolder()
        {
            var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            return string.IsNullOrWhiteSpace(videos)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Videos")
                : videos;
        }

        private string ReadFolder()
        {
            if (!File.Exists(folderConfig)) return defaultFolder;
            var saved = File.ReadAllText(folderConfig).Trim();
            if (string.IsNullOrWhiteSpace(saved) || !Path.IsPathRooted(saved)) return defaultFolder;
            return Path.GetFullPath(saved);
        }

        private void RememberFolder(string folder)
        {
            Directory.CreateDirectory(Program.DataFolder);
            var staged = Path.Combine(Program.DataFolder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(staged, folder);
                if (File.Exists(folderConfig)) File.Replace(staged, folderConfig, null);
                else File.Move(staged, folderConfig);
            }
            finally { File.Delete(staged); }
        }

        private void SendToPage(string kind, string message)
        {
            if (!IsDisposed && view.CoreWebView2 != null && view.CoreWebView2.Source == Home)
                view.CoreWebView2.PostWebMessageAsString(kind + ":" + message);
        }

        [DllImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetDiskFreeSpace(
            string directory, out ulong availableBytes, IntPtr totalBytes, IntPtr totalFreeBytes);

        private void SendFolderInfo(string folder)
        {
            SendToPage("folder", folder);
            SendDiskSpace(folder);
        }

        private void SendDiskSpace(string folder)
        {
            var directory = folder;
            // The default Videos directory may be created only when the first recording is saved.
            if (string.Equals(folder, defaultFolder, StringComparison.OrdinalIgnoreCase) && !Directory.Exists(folder))
                directory = Path.GetPathRoot(folder);

            ulong available;
            bool received = GetDiskFreeSpace(
                directory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                out available, IntPtr.Zero, IntPtr.Zero);
            SendToPage("disk-space", received
                ? "磁盘剩余空间 " + (available / 1000000000m).ToString("N1") + " GB"
                : "无法读取磁盘剩余空间");
        }

        private void ChooseDesktop(int fps)
        {
            if (IsDisposed) return;
            StopDesktop();
            try
            {
                var screen = DesktopCapture.ChooseDisplay(this);
                if (screen == null)
                {
                    SendToPage("desktop-cancel", "");
                    return;
                }

                var id = ++desktopId;
                var web = view.CoreWebView2;
                desktop = new DesktopCapture(screen.Bounds, fps, web.Environment,
                    () => SendDesktopMessage(id, "desktop-frame", id.ToString()),
                    error => SendDesktopMessage(id, "desktop-error", error));
                desktop.Share(web, id);
            }
            catch (Exception error)
            {
                StopDesktop();
                SendToPage("desktop-error", error.Message);
            }
        }

        private void SendDesktopMessage(int id, string kind, string message)
        {
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed && desktop != null && desktopId == id)
                        SendToPage(kind, message);
                }));
            }
            catch (InvalidOperationException) { /* The window is closing. */ }
        }

        private void StopDesktop()
        {
            var previous = desktop;
            desktop = null;
            if (previous != null) previous.Dispose();
        }

        private bool HandleDesktopMessage(string message)
        {
            if (!message.StartsWith("desktop-", StringComparison.Ordinal)) return false;
            var split = message.IndexOf(':');
            int value;
            if (split < 0 || !int.TryParse(message.Substring(split + 1), out value)) return true;
            var command = message.Substring(0, split);
            if (command == "desktop-choose")
            {
                if (value == 15 || value == 24 || value == 30 || value == 60)
                    BeginInvoke(new Action(() => ChooseDesktop(value)));
                return true;
            }
            if (desktop == null || value != desktopId) return true;
            if (command == "desktop-ready") desktop.Start();
            else if (command == "desktop-read") desktop.Acknowledge();
            else if (command == "desktop-stop") StopDesktop();
            return true;
        }

        private void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            if (args.Source != Home) return;
            var message = args.TryGetWebMessageAsString();
            if (HandleDesktopMessage(message)) return;
            if (message == "get-folder")
            {
                try { SendFolderInfo(ReadFolder()); }
                catch (Exception) { SendFolderInfo(defaultFolder); }
                return;
            }
            if (message != "choose-folder") return;

            BeginInvoke(new Action(() =>
            {
                if (IsDisposed) return;
                try
                {
                    using (var dialog = new FolderBrowserDialog())
                    {
                        dialog.Description = "选择 ScreenRecoder 保存录像的文件夹";
                        var saved = ReadFolder();
                        dialog.SelectedPath = Directory.Exists(saved) ? saved : defaultFolder;
                        if (dialog.ShowDialog(this) != DialogResult.OK) return;
                        RememberFolder(dialog.SelectedPath);
                        SendFolderInfo(dialog.SelectedPath);
                    }
                }
                catch (Exception error)
                {
                    SendToPage("save-error", "无法设置保存文件夹。" + error.Message);
                }
            }));
        }

        private static string UniqueVideoPath(string folder, string fileName)
        {
            var name = Path.GetFileNameWithoutExtension(fileName);
            var extension = Path.GetExtension(fileName);
            var path = Path.Combine(folder, fileName);
            for (var n = 1; File.Exists(path) || Directory.Exists(path); n++)
                path = Path.Combine(folder, name + "-" + n + extension);
            return path;
        }

        private void OnDownloadStarting(object sender, CoreWebView2DownloadStartingEventArgs args)
        {
            args.Handled = true;
            var download = args.DownloadOperation;
            var fileName = Path.GetFileName(args.ResultFilePath);
            var extension = Path.GetExtension(fileName).ToLowerInvariant();
            if (!download.Uri.StartsWith(BlobPrefix, StringComparison.Ordinal)
                || (extension != ".mp4" && extension != ".webm"))
            {
                args.Cancel = true;
                SendToPage("save-error", "无法保存此视频文件。");
                return;
            }

            try
            {
                var folder = ReadFolder();
                if (string.Equals(folder, defaultFolder, StringComparison.OrdinalIgnoreCase))
                    Directory.CreateDirectory(folder);
                if (!Directory.Exists(folder))
                    throw new DirectoryNotFoundException("保存文件夹已不存在，请重新选择。");

                var target = UniqueVideoPath(folder, fileName);
                args.ResultFilePath = target;

                EventHandler<object> report = null;
                report = (s, e) =>
                {
                    if (download.State == CoreWebView2DownloadState.InProgress) return;
                    download.StateChanged -= report;
                    if (download.State == CoreWebView2DownloadState.Completed)
                        SendToPage("saved", target);
                    else
                        SendToPage("save-error", "未能写入保存文件夹（" + download.InterruptReason + "）。");
                    try { SendDiskSpace(ReadFolder()); }
                    catch (IOException) { SendToPage("disk-space", "无法读取磁盘剩余空间"); }
                };
                download.StateChanged += report;
            }
            catch (Exception error)
            {
                args.Cancel = true;
                SendToPage("save-error", "保存失败。" + error.Message);
            }
        }
    }
}
