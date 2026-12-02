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
            "# 0 = save a PNG screenshot; 1 = save an AVI video.\r\n" +
            "SaveVideo=0\r\n" +
            "# Replay length in seconds. Use a decimal point for fractions such as 3.5.\r\n" +
            "VideoSeconds=3\r\n" +
            "# Move the end of the video this many seconds earlier than the death banner.\r\n" +
            "VideoEndBeforeBannerSeconds=0\r\n";

        internal readonly bool SaveVideo;
        internal readonly double VideoSeconds;
        internal readonly double EndOffset;

        private Settings(bool saveVideo, double videoSeconds, double endOffset)
        {
            SaveVideo = saveVideo;
            VideoSeconds = videoSeconds;
            EndOffset = endOffset;
        }

        internal static Settings Load(string file)
        {
            if (!File.Exists(file))
            {
                File.WriteAllText(file, Defaults, new UTF8Encoding(false));
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool saveVideo = false;
            double seconds = 3;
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
                        if (value != "0" && value != "1")
                            throw Invalid(i, "SaveVideo 只能填 0 或 1。");
                        saveVideo = value == "1";
                        break;
                    case "VIDEOSECONDS":
                        seconds = ReadNumber(i, value, 0.5, 30, key);
                        break;
                    case "VIDEOENDBEFOREBANNERSECONDS":
                        endOffset = ReadNumber(i, value, 0, 5, key);
                        break;
                    default:
                        throw Invalid(i, "未知配置项 " + key + "。");
                }
            }
            return new Settings(saveVideo, seconds, endOffset);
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
