using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;

namespace DeathCapture
{
    internal sealed class DeathMonitor : IDisposable
    {
        private const double SamplePeriod = 1.0 / ReplayBuffer.FramesPerSecond;
        private const double MaximumGap = 0.4;
        private readonly Settings settings;
        private readonly string folder;
        private readonly ManualResetEvent stopping = new ManualResetEvent(false);
        private readonly Thread worker;

        internal volatile string Status = "正在启动…";
        internal volatile string Outcome = "等待首次捕获。";

        internal DeathMonitor(Settings settings, string folder)
        {
            this.settings = settings;
            this.folder = folder;
            // Let an in-progress file write finish if the main window closes.
            worker = new Thread(Run) { Name = "Death capture" };
            worker.Start();
        }

        private void Run()
        {
            try
            {
                using (var capture = new GameCapture())
                using (var replay = settings.SaveVideo ? new ReplayBuffer(settings.VideoSeconds, settings.EndOffset) : null)
                    Watch(capture, replay);
            }
            catch (Exception ex)
            {
                Status = "捕获已停止。请关闭工具再启动。";
                Outcome = ex.Message;
            }
        }

        private void Watch(GameCapture capture, ReplayBuffer replay)
        {
            var detector = new DeathDetector();
            var trigger = new DeathTrigger();
            var clock = Stopwatch.StartNew();
            IntPtr lastWindow = IntPtr.Zero;
            double previousFrame = double.NegativeInfinity;
            bool wasCapturing = false;
            while (!stopping.WaitOne(0))
            {
                double frameStart = clock.Elapsed.TotalSeconds;
                Bitmap bitmap;
                IntPtr window;
                if (!capture.TryGrab(out bitmap, out window))
                {
                    if (wasCapturing && replay != null)
                        replay.Clear();
                    wasCapturing = false;
                    trigger.Interrupt(false);
                    Status = "等待处于前台的《黑暗之魂 1》游戏窗口。";
                    stopping.WaitOne(100);
                    continue;
                }

                double now = clock.Elapsed.TotalSeconds;
                if (window != lastWindow || now - previousFrame > MaximumGap)
                {
                    if (replay != null)
                        replay.Clear();
                    trigger.Interrupt(window != lastWindow);
                }
                lastWindow = window;
                previousFrame = now;
                wasCapturing = true;
                Status = "游戏窗口已就绪。正在检测死亡提示。";

                bool banner = detector.IsDeathBanner(bitmap);
                double bannerStart;
                if (trigger.Observe(banner, now, out bannerStart))
                    Store(bitmap, replay, bannerStart);
                if (!banner && replay != null)
                    replay.Add(bitmap, now);

                int wait = (int)Math.Round((frameStart + SamplePeriod - clock.Elapsed.TotalSeconds) * 1000);
                if (wait > 0)
                    stopping.WaitOne(wait);
            }
        }

        private void Store(Bitmap bitmap, ReplayBuffer replay, double bannerStart)
        {
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture);
            string extension = settings.SaveVideo ? ".avi" : ".png";
            string filename = "Death_" + stamp + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + extension;
            string path = Path.Combine(folder, filename);
            try
            {
                if (replay == null)
                {
                    PublishedFile.SavePng(path, bitmap);
                    Outcome = "已保存截图 " + filename;
                    return;
                }

                double stored = replay.Save(path, bannerStart - settings.EndOffset, settings.VideoSeconds);
                if (stored == 0)
                    Outcome = "已检测死亡。当前前台画面还未积累到可保存的长度。";
                else
                    Outcome = string.Format(CultureInfo.InvariantCulture, "已保存 {0:0.##} 秒视频 {1}", stored, filename);
            }
            catch (Exception ex)
            {
                Outcome = "保存失败。 " + ex.Message;
            }
        }

        public void Dispose()
        {
            stopping.Set();
            if (worker.Join(2000))
                stopping.Dispose();
        }
    }

    internal sealed class DeathTrigger
    {
        private const int ConfirmFrames = 3;
        private const double RearmSeconds = 1.0;
        private double start;
        private double absentSince = double.NaN;
        private bool latched;
        private int matches;

        internal void Interrupt(bool newWindow)
        {
            matches = 0;
            absentSince = double.NaN;
            if (newWindow)
                latched = false;
        }

        internal bool Observe(bool banner, double now, out double bannerStart)
        {
            bannerStart = 0;
            if (!banner)
            {
                matches = 0;
                if (latched)
                {
                    if (double.IsNaN(absentSince))
                        absentSince = now;
                    else if (now - absentSince >= RearmSeconds)
                        latched = false;
                }
                return false;
            }

            absentSince = double.NaN;
            if (latched)
                return false;
            if (matches == 0)
                start = now;
            if (++matches < ConfirmFrames)
                return false;
            latched = true;
            bannerStart = start;
            return true;
        }
    }
}
