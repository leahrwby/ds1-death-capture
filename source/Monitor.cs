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
                    Watch(capture, new CaptureSession(settings, folder, replay));
            }
            catch (Exception ex)
            {
                Status = "捕获已停止。请关闭工具再启动。";
                Outcome = ex.Message;
            }
        }

        private void Watch(GameCapture capture, CaptureSession session)
        {
            var clock = Stopwatch.StartNew();
            IntPtr lastWindow = IntPtr.Zero;
            Size lastSize = Size.Empty;
            double previousFrame = double.NegativeInfinity;
            bool wasCapturing = false;
            try
            {
                while (!stopping.WaitOne(0))
                {
                    double frameStart = clock.Elapsed.TotalSeconds;
                    Bitmap bitmap;
                    IntPtr window;
                    if (!capture.TryGrab(out bitmap, out window))
                    {
                        if (wasCapturing)
                        {
                            session.Interrupt(false);
                            Outcome = session.Outcome;
                        }
                        wasCapturing = false;
                        Status = "等待处于前台的《黑暗之魂 1》游戏窗口。";
                        stopping.WaitOne(100);
                        continue;
                    }

                    double now = clock.Elapsed.TotalSeconds;
                    if (window != lastWindow || bitmap.Size != lastSize || now - previousFrame > MaximumGap)
                        session.Interrupt(window != lastWindow);
                    lastWindow = window;
                    lastSize = bitmap.Size;
                    previousFrame = now;
                    wasCapturing = true;
                    session.Observe(bitmap, now);
                    Outcome = session.Outcome;
                    Status = session.IsRecording
                        ? "正在录制死亡画面…"
                        : "游戏窗口已就绪。正在检测死亡提示。";

                    int wait = (int)Math.Round((frameStart + SamplePeriod - clock.Elapsed.TotalSeconds) * 1000);
                    if (wait > 0)
                        stopping.WaitOne(wait);
                }
            }
            finally
            {
                session.Interrupt(false);
                Outcome = session.Outcome;
            }
        }

        public void Dispose()
        {
            stopping.Set();
            if (worker.Join(2000))
                stopping.Dispose();
        }
    }

    internal sealed class CaptureSession
    {
        private const double MaximumBannerSeconds = 20;
        private const double FrameDuration = 1.0 / ReplayBuffer.FramesPerSecond;
        private readonly Settings settings;
        private readonly string folder;
        private readonly ReplayBuffer replay;
        private readonly DeathDetector detector = new DeathDetector();
        private readonly DeathTrigger trigger = new DeathTrigger();
        private string recordingPath;
        private double recordingStart;
        private double recordingDeadline;
        private double lastFrame;

        internal string Outcome { get; private set; }
        internal bool IsRecording { get { return recordingPath != null; } }

        internal CaptureSession(Settings settings, string folder, ReplayBuffer replay)
        {
            this.settings = settings;
            this.folder = folder;
            this.replay = replay;
            Outcome = "等待首次捕获。";
        }

        internal void Observe(Bitmap bitmap, double now)
        {
            bool banner = detector.IsDeathBanner(bitmap);
            if (replay != null && (settings.VideoUntilBannerEnds || !banner))
            {
                replay.Add(bitmap, now);
                lastFrame = now;
            }

            double bannerStart;
            if (trigger.Observe(banner, now, out bannerStart))
                StartCapture(bitmap, bannerStart);

            if (IsRecording && !trigger.IsActive)
                FinishRecording(string.Empty);
            else if (IsRecording && now >= recordingDeadline)
                FinishRecording("（已达到时长上限）");
        }

        internal void Interrupt(bool newWindow)
        {
            if (IsRecording)
                FinishRecording("（录制中断）");
            if (replay != null)
                replay.Clear();
            trigger.Interrupt(newWindow);
        }

        private void StartCapture(Bitmap bitmap, double bannerStart)
        {
            if (replay == null)
            {
                string path = NewPath(".png");
                try
                {
                    PublishedFile.SavePng(path, bitmap);
                    Outcome = "已保存截图 " + Path.GetFileName(path);
                }
                catch (Exception ex)
                {
                    Outcome = "保存失败。 " + ex.Message;
                }
            }
            else if (settings.VideoUntilBannerEnds)
            {
                recordingPath = NewPath(".avi");
                recordingStart = bannerStart - settings.VideoSeconds;
                recordingDeadline = bannerStart + MaximumBannerSeconds;
                replay.HoldFrom(recordingStart);
                Outcome = "已检测到死亡。等待画面结束后保存视频。";
            }
            else
            {
                SaveVideo(NewPath(".avi"), bannerStart - settings.EndOffset, settings.VideoSeconds, string.Empty);
            }
        }

        private void FinishRecording(string reason)
        {
            string path = recordingPath;
            recordingPath = null;
            double end = Math.Min(lastFrame + FrameDuration, recordingDeadline);
            try
            {
                SaveVideo(path, end, end - recordingStart, reason);
            }
            finally
            {
                replay.ReleaseHold();
            }
        }

        private void SaveVideo(string path, double end, double duration, string reason)
        {
            try
            {
                double stored = replay.Save(path, end, duration);
                if (stored == 0)
                    Outcome = "已检测死亡。当前前台画面还未积累到可保存的长度。";
                else
                    Outcome = string.Format(CultureInfo.InvariantCulture, "已保存 {0:0.##} 秒视频 {1}{2}",
                        stored, Path.GetFileName(path), reason);
            }
            catch (Exception ex)
            {
                Outcome = "保存失败。 " + ex.Message;
            }
        }

        private string NewPath(string extension)
        {
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture);
            string filename = "Death_" + stamp + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + extension;
            return Path.Combine(folder, filename);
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

        internal bool IsActive { get { return latched; } }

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
