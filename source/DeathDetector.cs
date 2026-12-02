using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace DeathCapture
{
    // The stock death overlay is a centered line of large, dark red glyphs.
    // Match its geometry as well as color so ordinary red scenery and the gold
    // victory banner do not satisfy the same test. No game textures are needed.
    internal sealed class DeathDetector
    {
        private struct Glyph
        {
            internal int Left, Right, Top, Bottom, Pixels, CorePixels;
        }

        private static readonly Comparison<Glyph> LeftToRight =
            delegate(Glyph a, Glyph b) { return a.Left.CompareTo(b.Left); };

        private byte[] mask = new byte[0];
        private int[] queueX = new int[0];
        private int[] queueY = new int[0];
        private readonly List<Glyph> glyphs = new List<Glyph>(24);

        internal bool IsDeathBanner(Bitmap bitmap)
        {
            int width = bitmap.Width;
            int height = bitmap.Height;
            if (width < 240 || height < 160)
                return false;

            int bytesPerPixel = Image.GetPixelFormatSize(bitmap.PixelFormat) / 8;
            if (bytesPerPixel != 3 && bytesPerPixel != 4)
                return false;

            int x = width * 8 / 100;
            int y = height * 40 / 100;
            Rectangle region = new Rectangle(x, y, width - x * 2, height * 24 / 100);
            int area = region.Width * region.Height;
            if (mask.Length < area)
            {
                mask = new byte[area];
                queueX = new int[area];
                queueY = new int[area];
            }

            if (MarkRedPixels(bitmap, region, bytesPerPixel) < width * height / 350)
                return false;

            FindGlyphs(region, height);
            if (glyphs.Count < 4)
                return false;

            glyphs.Sort(LeftToRight);
            foreach (Glyph anchor in glyphs)
            {
                if (HasAlignedWordLine(anchor, region, width, height))
                    return true;
            }
            return false;
        }

        private unsafe int MarkRedPixels(Bitmap bitmap, Rectangle region, int bytesPerPixel)
        {
            Rectangle fullFrame = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            BitmapData data = bitmap.LockBits(fullFrame, ImageLockMode.ReadOnly, bitmap.PixelFormat);
            int hits = 0;
            try
            {
                for (int y = 0; y < region.Height; y++)
                {
                    byte* pixel = (byte*)data.Scan0 + (region.Y + y) * data.Stride + region.X * bytesPerPixel;
                    int row = y * region.Width;
                    for (int x = 0; x < region.Width; x++, pixel += bytesPerPixel)
                    {
                        int b = pixel[0], g = pixel[1], r = pixel[2];
                        int redOverGreen = r - g;
                        int redOverBlue = r - b;
                        bool red = redOverGreen >= 17 && redOverBlue >= 15 && r >= 26 &&
                            r * 2 >= g * 3 && r * 5 >= b * 7 && g - b <= 14;
                        if (red)
                        {
                            bool core = redOverGreen >= 29 && redOverBlue >= 25;
                            mask[row + x] = core ? (byte)2 : (byte)1;
                            hits++;
                        }
                        else
                        {
                            mask[row + x] = 0;
                        }
                    }
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
            return hits;
        }

        private void FindGlyphs(Rectangle region, int frameHeight)
        {
            glyphs.Clear();
            for (int y = 0; y < region.Height; y++)
            {
                for (int x = 0; x < region.Width; x++)
                {
                    if (mask[y * region.Width + x] == 0)
                        continue;

                    Glyph glyph = TraceComponent(region, x, y);
                    int width = glyph.Right - glyph.Left;
                    int height = glyph.Bottom - glyph.Top;
                    int area = width * height;
                    if (height * 100 < frameHeight * 6 || height * 100 > frameHeight * 18 ||
                        width < Math.Max(2, height / 13) || width * 2 > height * 5 ||
                        glyph.Pixels * 100 < area * 11 || glyph.Pixels * 100 > area * 96 ||
                        glyph.Top + region.Y > frameHeight * 51 / 100 ||
                        glyph.Bottom + region.Y < frameHeight * 53 / 100)
                        continue;

                    glyphs.Add(glyph);
                }
            }
        }

        private Glyph TraceComponent(Rectangle region, int x, int y)
        {
            Glyph glyph = new Glyph { Left = x, Right = x + 1, Top = y, Bottom = y + 1 };
            int count = 0;
            Enqueue(region.Width, x, y, ref count, ref glyph);
            for (int i = 0; i < count; i++)
            {
                x = queueX[i];
                y = queueY[i];
                glyph.Left = Math.Min(glyph.Left, x);
                glyph.Right = Math.Max(glyph.Right, x + 1);
                glyph.Top = Math.Min(glyph.Top, y);
                glyph.Bottom = Math.Max(glyph.Bottom, y + 1);

                if (x != 0) Enqueue(region.Width, x - 1, y, ref count, ref glyph);
                if (x + 1 != region.Width) Enqueue(region.Width, x + 1, y, ref count, ref glyph);
                if (y != 0) Enqueue(region.Width, x, y - 1, ref count, ref glyph);
                if (y + 1 != region.Height) Enqueue(region.Width, x, y + 1, ref count, ref glyph);
            }
            glyph.Pixels = count;
            return glyph;
        }

        private void Enqueue(int rowWidth, int x, int y, ref int count, ref Glyph glyph)
        {
            int index = y * rowWidth + x;
            byte pixel = mask[index];
            if (pixel == 0)
                return;

            mask[index] = 0;
            queueX[count] = x;
            queueY[count] = y;
            count++;
            if (pixel == 2)
                glyph.CorePixels++;
        }

        private bool HasAlignedWordLine(Glyph anchor, Rectangle region, int frameWidth, int frameHeight)
        {
            int capHeight = anchor.Bottom - anchor.Top;
            int tolerance = Math.Max(2, capHeight / 7);
            int maxGap = Math.Max(frameWidth * 4 / 100, capHeight * 2 / 3);
            int start = 0, end = 0, letters = 0, pixels = 0, corePixels = 0, covered = 0;

            foreach (Glyph glyph in glyphs)
            {
                if (Math.Abs(glyph.Top - anchor.Top) > tolerance ||
                    Math.Abs(glyph.Bottom - anchor.Bottom) > tolerance)
                    continue;

                if (letters > 0 && glyph.Left - end > maxGap)
                {
                    if (FitsBanner(start, end, letters, pixels, corePixels, covered,
                        capHeight, region.X, frameWidth, frameHeight))
                        return true;
                    letters = pixels = corePixels = covered = 0;
                }
                if (letters == 0)
                {
                    start = glyph.Left;
                    end = start;
                }
                covered += Math.Max(0, glyph.Right - Math.Max(end, glyph.Left));
                end = Math.Max(end, glyph.Right);
                pixels += glyph.Pixels;
                corePixels += glyph.CorePixels;
                letters++;
            }

            return FitsBanner(start, end, letters, pixels, corePixels, covered,
                capHeight, region.X, frameWidth, frameHeight);
        }

        private static bool FitsBanner(int start, int end, int letters, int pixels, int corePixels,
            int covered, int capHeight, int xOffset, int frameWidth, int frameHeight)
        {
            int span = end - start;
            int bounds = span * capHeight;
            int centerOffset = Math.Abs(start + end + xOffset * 2 - frameWidth);
            return letters >= 4 && letters <= 20 &&
                span * 100 >= frameWidth * 21 && span * 100 <= frameWidth * 79 &&
                span * 10 >= capHeight * 33 && span <= capHeight * 16 &&
                centerOffset * 10 <= frameWidth &&
                covered * 100 >= span * 49 &&
                pixels * 100 >= bounds * 13 && pixels * 100 <= bounds * 65 &&
                corePixels * 100 >= pixels * 20 &&
                capHeight * 100 >= frameHeight * 7;
        }
    }
}
