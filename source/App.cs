using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace DeathCapture
{
    internal static class App
    {
        internal const string Title = "黑暗之魂 1 · 死亡捕获";

        [STAThread]
        private static void Main()
        {
            GameCapture.EnableDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool owner;
            using (var single = new Mutex(true, @"Local\DS1DeathCapture_1", out owner))
            {
                if (!owner)
                {
                    MessageBox.Show("死亡捕获工具已在运行。", Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try
                {
                    string root = AppDomain.CurrentDomain.BaseDirectory;
                    string config = Path.Combine(root, "config.txt");
                    string folder = Path.Combine(root, "Captures");
                    Settings settings = Settings.Load(config);
                    using (var monitor = new DeathMonitor(settings, folder))
                    using (var form = new CaptureForm(monitor, settings, config, folder))
                        Application.Run(form);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }

    internal sealed class CaptureForm : Form
    {
        internal CaptureForm(DeathMonitor monitor, Settings settings, string config, string folder)
        {
            Text = App.Title;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            ClientSize = new Size(495, 208);

            string mode = "自动保存 PNG 截图";
            if (settings.SaveVideo)
            {
                string format = settings.VideoUntilBannerEnds
                    ? "自动保存 AVI 回放 · 总长 {0:0.##} 秒 · 录到死亡提示消失"
                    : "自动保存 AVI 回放 · 目标总长 {0:0.##} 秒 · 截止于死亡提示前";
                mode = string.Format(CultureInfo.InvariantCulture, format, settings.VideoSeconds);
            }
            Controls.Add(BuildLabel(mode, 18, 19, 456, 25));
            Label status = BuildLabel(monitor.Status, 18, 49, 456, 23);
            Label outcome = BuildLabel(monitor.Outcome, 18, 77, 456, 40);
            Controls.Add(status);
            Controls.Add(outcome);
            Controls.Add(BuildLabel("切回游戏后开始检测。修改配置后请重启工具。", 18, 125, 456, 23));
            Controls.Add(BuildButton("打开配置", 18, delegate { Open("notepad.exe", config); }));
            Controls.Add(BuildButton("打开保存文件夹", 141, delegate
            {
                try
                {
                    Directory.CreateDirectory(folder);
                    Open("explorer.exe", folder);
                }
                catch (Exception ex) { ShowError(ex); }
            }));

            var refresh = new System.Windows.Forms.Timer { Interval = 200 };
            refresh.Tick += delegate
            {
                status.Text = monitor.Status;
                outcome.Text = monitor.Outcome;
            };
            refresh.Start();
            FormClosed += delegate { refresh.Dispose(); };
        }

        private static Label BuildLabel(string text, int x, int y, int width, int height)
        {
            return new Label { Text = text, Location = new Point(x, y), Size = new Size(width, height) };
        }

        private static Button BuildButton(string text, int x, Action action)
        {
            var button = new Button { Text = text, Location = new Point(x, 158), Size = new Size(110, 31) };
            button.Click += delegate { action(); };
            return button;
        }

        private void Open(string exe, string target)
        {
            try
            {
                using (Process.Start(exe, "\"" + target + "\"")) { }
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private void ShowError(Exception ex)
        {
            MessageBox.Show(this, ex.Message, App.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
