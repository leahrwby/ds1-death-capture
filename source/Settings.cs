using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace DeathCapture
{
    internal sealed class Settings
    {
        private const string Defaults =
            "# 0 = PNG screenshot, 1 = AVI video.\r\n" +
            "SaveVideo=1\r\n" +
            "# Seconds before the death banner (0.5-30).\r\n" +
            "VideoSeconds=10\r\n" +
            "# 1 = include the death screen and fade, 0 = save only the lead-in.\r\n" +
            "VideoUntilBannerEnds=1\r\n" +
            "# Optional earlier cut when VideoUntilBannerEnds=0 (0-5 seconds).\r\n" +
            "VideoEndBeforeBannerSeconds=0\r\n";

        internal readonly bool SaveVideo;
        internal readonly double VideoSeconds;
        internal readonly bool VideoUntilBannerEnds;
        internal readonly double EndOffset;

        private Settings(bool saveVideo, double videoSeconds, bool videoUntilBannerEnds, double endOffset)
        {
            SaveVideo = saveVideo;
            VideoSeconds = videoSeconds;
            VideoUntilBannerEnds = videoUntilBannerEnds;
            EndOffset = videoUntilBannerEnds ? 0 : endOffset;
        }

        internal static Settings Load(string file)
        {
            if (!File.Exists(file))
            {
                File.WriteAllText(file, Defaults, new UTF8Encoding(false));
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool saveVideo = true;
            double seconds = 10;
            bool? untilBannerEnds = null;
            double endOffset = 0;
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                int comment = line.IndexOf('#');
                if (comment >= 0)
                    line = line.Substring(0, comment);
                line = line.Trim();
                if (line.Length == 0)
                    continue;

                int equals = line.IndexOf('=');
                if (equals <= 0)
                    throw Invalid(i, "请使用 键=值 的格式。");
                string key = line.Substring(0, equals).Trim();
                string value = line.Substring(equals + 1).Trim();
                if (!seen.Add(key))
                    throw Invalid(i, "配置项重复。");

                switch (key.ToUpperInvariant())
                {
                    case "SAVEVIDEO":
                        saveVideo = ReadSwitch(i, value, key);
                        break;
                    case "VIDEOSECONDS":
                        seconds = ReadNumber(i, value, 0.5, 30, key);
                        break;
                    case "VIDEOUNTILBANNERENDS":
                        untilBannerEnds = ReadSwitch(i, value, key);
                        break;
                    case "VIDEOENDBEFOREBANNERSECONDS":
                        endOffset = ReadNumber(i, value, 0, 5, key);
                        break;
                    default:
                        throw Invalid(i, "未知配置项 " + key + "。");
                }
            }
            return new Settings(saveVideo, seconds, untilBannerEnds ?? (endOffset == 0), endOffset);
        }

        private static bool ReadSwitch(int line, string value, string key)
        {
            if (value != "0" && value != "1")
                throw Invalid(line, key + " 只能填 0 或 1。");
            return value == "1";
        }

        private static double ReadNumber(int line, string value, double min, double max, string key)
        {
            double number;
            if (!double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number)
                || double.IsNaN(number) || number < min || number > max)
            {
                throw Invalid(line, string.Format(CultureInfo.InvariantCulture,
                    "{0} 的范围是 {1} 到 {2}。小数请用英文句点。", key, min, max));
            }
            return number;
        }

        private static FormatException Invalid(int line, string message)
        {
            return new FormatException(string.Format("config.txt 第 {0} 行。{1}", line + 1, message));
        }
    }
}
