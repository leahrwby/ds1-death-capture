using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace DeathCapture
{
    internal sealed class ReplayBuffer : IDisposable
    {
        internal const int FramesPerSecond = 20;
        private const long MaxBytes = 192L * 1024 * 1024;
        private const double HoldSamplingMargin = 0.1;
        private const double TimestampTolerance = 0.000001;
        private readonly double retention;
        private readonly Queue<Frame> frames = new Queue<Frame>();
        private readonly MemoryStream encoded = new MemoryStream();
        private readonly ImageCodecInfo jpeg;
        private readonly EncoderParameters quality = new EncoderParameters(1);
        private long bytes;
        private double? holdCutoff;
        private int width;
        private int height;

        private sealed class Frame
        {
            internal double Time;
            internal byte[] Jpeg;
        }

        internal ReplayBuffer(double seconds, double offset)
        {
            retention = seconds + offset + 0.6;
            foreach (ImageCodecInfo codec in ImageCodecInfo.GetImageEncoders())
            {
                if (codec.FormatID == ImageFormat.Jpeg.Guid)
                {
                    jpeg = codec;
                    break;
                }
            }
            if (jpeg == null)
                throw new InvalidOperationException("Windows JPEG 编码器不可用。");
            quality.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 79L);
        }

        internal void Clear()
        {
            frames.Clear();
            bytes = 0;
            ReleaseHold();
        }

        internal void HoldFrom(double start)
        {
            holdCutoff = start - HoldSamplingMargin;
        }

        internal void ReleaseHold()
        {
            holdCutoff = null;
        }

        internal void Add(Bitmap bitmap, double time)
        {
            if (frames.Count > 0 && (bitmap.Width != width || bitmap.Height != height))
                Clear();
            width = bitmap.Width;
            height = bitmap.Height;

            encoded.SetLength(0);
            bitmap.Save(encoded, jpeg, quality);
            byte[] data = encoded.ToArray();
            frames.Enqueue(new Frame { Time = time, Jpeg = data });
            bytes += data.Length;

            double cutoff = time - retention;
            if (holdCutoff.HasValue)
                cutoff = Math.Min(cutoff, holdCutoff.Value);
            while (frames.Count > 1 && (frames.Peek().Time < cutoff || bytes > MaxBytes))
                bytes -= frames.Dequeue().Jpeg.Length;
        }

        internal double Save(string path, double end, double requestedSeconds)
        {
            Frame[] captured = frames.ToArray();
            if (captured.Length == 0)
                return 0;

            int count = Math.Min((int)Math.Round(requestedSeconds * FramesPerSecond),
                (int)Math.Floor((end - captured[0].Time) * FramesPerSecond + 0.0001));
            if (count < 1)
                return 0;

            // Sample the frame at or before each slot. The final slot starts one frame period before the endpoint.
            var images = new List<byte[]>(count);
            int index = 0;
            for (int slot = 0; slot < count; slot++)
            {
                double sample = end - (count - slot) / (double)FramesPerSecond;
                while (index + 1 < captured.Length && captured[index + 1].Time <= sample + TimestampTolerance)
                    index++;
                images.Add(captured[index].Jpeg);
            }

            AviWriter.Save(path, images, width, height, FramesPerSecond);
            return count / (double)FramesPerSecond;
        }

        public void Dispose()
        {
            quality.Dispose();
            encoded.Dispose();
            Clear();
        }
    }

    internal static class AviWriter
    {
        internal static void Save(string path, IList<byte[]> images, int width, int height, int fps)
        {
            PublishedFile.Write(path, delegate(string temporary)
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new BinaryWriter(stream))
                    Write(writer, images, width, height, fps);
            });
        }

        private static void Write(BinaryWriter writer, IList<byte[]> images, int width, int height, int fps)
        {
            int largest = 0;
            foreach (byte[] image in images)
                largest = Math.Max(largest, image.Length);

            long riff = Begin(writer, "RIFF");
            FourCc(writer, "AVI ");
            long headers = Begin(writer, "LIST");
            FourCc(writer, "hdrl");
            long avih = Begin(writer, "avih");
            writer.Write(1000000 / fps);
            writer.Write((largest + 9) * fps);
            writer.Write(0);          // Padding granularity
            writer.Write(0x10);       // AVIF_HASINDEX
            writer.Write(images.Count);
            writer.Write(0);          // Initial frames
            writer.Write(1);          // One stream
            writer.Write(largest);
            writer.Write(width);
            writer.Write(height);
            for (int i = 0; i < 4; i++)
                writer.Write(0);      // Reserved
            End(writer, avih);

            long streamList = Begin(writer, "LIST");
            FourCc(writer, "strl");
            long strh = Begin(writer, "strh");
            FourCc(writer, "vids");
            FourCc(writer, "MJPG");
            writer.Write(0);          // Stream flags
            writer.Write((short)0);   // Priority
            writer.Write((short)0);   // Language
            writer.Write(0);          // Initial frames
            writer.Write(1);          // Scale
            writer.Write(fps);        // Rate
            writer.Write(0);          // Start
            writer.Write(images.Count);
            writer.Write(largest);
            writer.Write(-1);         // Default quality
            writer.Write(0);          // Variable sample size
            writer.Write((short)0);   // Left
            writer.Write((short)0);   // Top
            writer.Write((short)width);
            writer.Write((short)height);
            End(writer, strh);

            long strf = Begin(writer, "strf");
            writer.Write(40);         // BITMAPINFOHEADER size
            writer.Write(width);
            writer.Write(height);
            writer.Write((short)1);   // Planes
            writer.Write((short)24);  // Bit count
            FourCc(writer, "MJPG");
            writer.Write(((width * 3 + 3) & ~3) * height);
            for (int i = 0; i < 4; i++)
                writer.Write(0);      // Pixel density and palette fields
            End(writer, strf);
            End(writer, streamList);
            End(writer, headers);

            long movie = Begin(writer, "LIST");
            long movieType = writer.BaseStream.Position;
            FourCc(writer, "movi");
            var offsets = new List<int>(images.Count);
            foreach (byte[] image in images)
            {
                offsets.Add((int)(writer.BaseStream.Position - movieType));
                FourCc(writer, "00dc");
                writer.Write(image.Length);
                writer.Write(image);
                if ((image.Length & 1) != 0)
                    writer.Write((byte)0);
            }
            End(writer, movie);

            long index = Begin(writer, "idx1");
            for (int i = 0; i < images.Count; i++)
            {
                FourCc(writer, "00dc");
                writer.Write(0x10);    // Every MJPEG frame is a key frame
                writer.Write(offsets[i]);
                writer.Write(images[i].Length);
            }
            End(writer, index);
            End(writer, riff);
        }

        private static long Begin(BinaryWriter writer, string type)
        {
            FourCc(writer, type);
            long sizePosition = writer.BaseStream.Position;
            writer.Write(0);
            return sizePosition;
        }

        private static void End(BinaryWriter writer, long sizePosition)
        {
            long end = writer.BaseStream.Position;
            writer.BaseStream.Position = sizePosition;
            writer.Write((int)(end - sizePosition - 4));
            writer.BaseStream.Position = end;
        }

        private static void FourCc(BinaryWriter writer, string type)
        {
            writer.Write(Encoding.ASCII.GetBytes(type));
        }
    }

    internal static class PublishedFile
    {
        internal static void SavePng(string path, Bitmap bitmap)
        {
            Write(path, delegate(string temporary) { bitmap.Save(temporary, ImageFormat.Png); });
        }

        internal static void Write(string path, Action<string> write)
        {
            if (!Directory.Exists(Path.GetDirectoryName(path)))
                Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            try
            {
                write(temporary);
                File.Move(temporary, path);
            }
            finally
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
