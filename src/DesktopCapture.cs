using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace ScreenRecoder
{
    internal sealed class DesktopCapture : IDisposable
    {
        private readonly Rectangle bounds;
        private readonly CoreWebView2SharedBuffer buffer;
        private readonly IntPtr sharedAddress;
        private readonly object gate = new object();
        private readonly int frameInterval;
        private readonly Action frameReady;
        private readonly Action<string> reportError;
        private bool disposed;
        private bool pending;
        private bool running;

        internal DesktopCapture(Rectangle bounds, int fps, CoreWebView2Environment environment,
            Action frameReady, Action<string> reportError)
        {
            this.bounds = bounds;
            this.frameReady = frameReady;
            this.reportError = reportError;
            frameInterval = 1000 / fps;
            buffer = environment.CreateSharedBuffer(checked((ulong)bounds.Width * (ulong)bounds.Height * 4));
            sharedAddress = buffer.Buffer;
        }

        internal void Share(CoreWebView2 web, int id)
        {
            web.PostSharedBufferToScript(buffer, CoreWebView2SharedBufferAccess.ReadOnly,
                "{\"id\":" + id + ",\"width\":" + bounds.Width + ",\"height\":" + bounds.Height + "}");
        }

        internal void Start()
        {
            if (disposed || running) return;
            running = true;
            Task.Run((Func<Task>)Run);
        }

        internal void Acknowledge() { lock (gate) pending = false; }

        private async Task Run()
        {
            try
            {
                using (var image = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb))
                {
                    while (true)
                    {
                        var elapsed = Stopwatch.StartNew();
                        bool canCapture;
                        lock (gate)
                        {
                            if (disposed) return;
                            canCapture = !pending;
                        }
                        if (canCapture)
                        {
                            if (!StillOnDisplay())
                                throw new InvalidOperationException("显示器已断开或分辨率已改变。");
                            using (var graphics = Graphics.FromImage(image))
                                graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
                            lock (gate)
                            {
                                if (disposed) return;
                                CopyBitmap(image);
                                pending = true;
                            }
                            frameReady();
                        }
                        await Task.Delay(Math.Max(1, frameInterval - (int)elapsed.ElapsedMilliseconds));
                    }
                }
            }
            catch (Exception error)
            {
                lock (gate) { if (disposed) return; }
                reportError("屏幕截取失败。" + error.Message);
            }
        }

        private bool StillOnDisplay()
        {
            foreach (var screen in Screen.AllScreens)
                if (screen.Bounds == bounds) return true;
            return false;
        }

        private void CopyBitmap(Bitmap image)
        {
            var locked = image.LockBits(new Rectangle(Point.Empty, image.Size),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                var pitch = image.Width * 4;
                if (locked.Stride == pitch)
                    CopyMemory(sharedAddress, locked.Scan0, new UIntPtr((uint)(pitch * image.Height)));
                else
                    for (var row = 0; row < image.Height; row++)
                        CopyMemory(IntPtr.Add(sharedAddress, row * pitch),
                            IntPtr.Add(locked.Scan0, row * locked.Stride), new UIntPtr((uint)pitch));
            }
            finally { image.UnlockBits(locked); }
        }

        internal static Screen ChooseDisplay(Form owner)
        {
            var screens = Screen.AllScreens;
            if (screens.Length <= 1) return screens.Length == 1 ? screens[0] : null;
            using (var dialog = new Form())
            using (var list = new ComboBox())
            using (var buttons = new FlowLayoutPanel())
            using (var ok = new Button())
            using (var cancel = new Button())
            {
                dialog.Text = "选择要截取的显示器";
                dialog.ClientSize = new Size(420, 100);
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.ShowInTaskbar = false;
                dialog.MinimizeBox = dialog.MaximizeBox = false;
                list.Dock = DockStyle.Top;
                list.DropDownStyle = ComboBoxStyle.DropDownList;
                var selected = Screen.FromControl(owner);
                foreach (var screen in screens)
                {
                    list.Items.Add(screen.DeviceName + "  " + screen.Bounds.Width + " × " + screen.Bounds.Height);
                    if (screen.DeviceName == selected.DeviceName) list.SelectedIndex = list.Items.Count - 1;
                }
                if (list.SelectedIndex == -1) list.SelectedIndex = 0;
                buttons.Dock = DockStyle.Bottom;
                buttons.Height = 40;
                buttons.FlowDirection = FlowDirection.RightToLeft;
                ok.Text = "选择";
                ok.DialogResult = DialogResult.OK;
                cancel.Text = "取消";
                cancel.DialogResult = DialogResult.Cancel;
                buttons.Controls.Add(ok);
                buttons.Controls.Add(cancel);
                dialog.Controls.Add(list);
                dialog.Controls.Add(buttons);
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;
                return dialog.ShowDialog(owner) == DialogResult.OK ? screens[list.SelectedIndex] : null;
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                buffer.Dispose();
            }
        }

        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
        private static extern void CopyMemory(IntPtr destination, IntPtr source, UIntPtr length);
    }
}
