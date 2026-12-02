using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace DeathCapture
{
    internal sealed class GameCapture : IDisposable
    {
        private const int MaxWidth = 1280;
        private const int MaxHeight = 720;
        private const uint SourceCopy = 0x00CC0020;

        private IntPtr examinedWindow;
        private uint examinedProcess;
        private bool isGame;
        private IntPtr memoryDc;
        private IntPtr nativeBitmap;
        private IntPtr previousBitmap;
        private Bitmap bitmap;

        internal static void EnableDpiAwareness()
        {
            try
            {
                if (SetProcessDpiAwarenessContext(new IntPtr(-4)))
                    return;
            }
            catch (EntryPointNotFoundException)
            {
            }

            try
            {
                SetProcessDpiAwareness(2);
            }
            catch (DllNotFoundException)
            {
                SetProcessDPIAware();
            }
            catch (EntryPointNotFoundException)
            {
                SetProcessDPIAware();
            }
        }

        // The returned bitmap stays owned by this object and can change on the next call.
        internal bool TryGrab(out Bitmap reusedBitmap, out IntPtr window)
        {
            reusedBitmap = null;
            window = IntPtr.Zero;
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero || IsIconic(foreground))
                return false;

            uint processId;
            GetWindowThreadProcessId(foreground, out processId);
            if (foreground != examinedWindow || processId != examinedProcess)
            {
                examinedWindow = foreground;
                examinedProcess = processId;
                isGame = IsGameProcess(processId);
            }
            if (!isGame)
                return false;

            NativeRect screenArea;
            if (!TryGetScreenArea(foreground, out screenArea))
                return false;

            int width = screenArea.Right - screenArea.Left;
            int height = screenArea.Bottom - screenArea.Top;
            if (width < 2 || height < 2)
                return false;

            IntPtr monitor = MonitorFromRect(ref screenArea, 0);
            MonitorInfo monitorInfo = new MonitorInfo();
            monitorInfo.Size = Marshal.SizeOf(typeof(MonitorInfo));
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref monitorInfo))
                return false;
            // A game client extending off its monitor would contain clipped or unrelated pixels.
            if (screenArea.Left < monitorInfo.Bounds.Left || screenArea.Top < monitorInfo.Bounds.Top ||
                screenArea.Right > monitorInfo.Bounds.Right || screenArea.Bottom > monitorInfo.Bounds.Bottom)
                return false;

            double scale = Math.Min(1, Math.Min((double)MaxWidth / width, (double)MaxHeight / height));
            int targetWidth = Math.Max(2, (int)Math.Floor(width * scale) & ~1);
            int targetHeight = Math.Max(2, (int)Math.Floor(height * scale) & ~1);

            IntPtr screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero)
                return false;
            try
            {
                if (!EnsureBitmap(screenDc, targetWidth, targetHeight) || GetForegroundWindow() != foreground)
                    return false;

                bool captured = width == targetWidth && height == targetHeight
                    ? BitBlt(memoryDc, 0, 0, width, height, screenDc, screenArea.Left, screenArea.Top, SourceCopy)
                    : StretchBlt(memoryDc, 0, 0, targetWidth, targetHeight, screenDc, screenArea.Left, screenArea.Top,
                        width, height, SourceCopy);
                bool flushed = GdiFlush();
                // Discard the frame if the window moved, resized, or lost focus during the copy.
                NativeRect currentArea;
                if (!captured || !flushed || GetForegroundWindow() != foreground ||
                    !TryGetScreenArea(foreground, out currentArea) ||
                    currentArea.Left != screenArea.Left || currentArea.Top != screenArea.Top ||
                    currentArea.Right != screenArea.Right || currentArea.Bottom != screenArea.Bottom)
                    return false;
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screenDc);
            }

            reusedBitmap = bitmap;
            window = foreground;
            return true;
        }

        private static bool TryGetScreenArea(IntPtr window, out NativeRect area)
        {
            NativePoint origin = new NativePoint();
            if (!GetClientRect(window, out area) || !ClientToScreen(window, ref origin))
                return false;

            area.Left += origin.X;
            area.Top += origin.Y;
            area.Right += origin.X;
            area.Bottom += origin.Y;
            return true;
        }

        private bool IsGameProcess(uint processId)
        {
            if (processId == 0)
                return false;

            const uint queryLimitedInformation = 0x1000;
            IntPtr process = OpenProcess(queryLimitedInformation, false, processId);
            if (process == IntPtr.Zero)
                return false;
            string path;
            try
            {
                StringBuilder image = new StringBuilder(32768);
                int size = image.Capacity;
                if (!QueryFullProcessImageName(process, 0, image, ref size))
                    return false;
                path = image.ToString();
            }
            finally
            {
                CloseHandle(process);
            }

            string executable = Path.GetFileNameWithoutExtension(path);
            if (string.Equals(executable, "DarkSoulsRemastered", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(executable, "DARKSOULS", StringComparison.OrdinalIgnoreCase))
                return true;

            // The original Games for Windows Live build used the generic DATA.exe name.
            if (!string.Equals(executable, "DATA", StringComparison.OrdinalIgnoreCase))
                return false;
            try
            {
                FileVersionInfo version = FileVersionInfo.GetVersionInfo(path);
                string identity = version.ProductName + " " + version.FileDescription;
                return identity.IndexOf("DARK SOULS", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    identity.IndexOf("PREPARE TO DIE", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private bool EnsureBitmap(IntPtr screenDc, int width, int height)
        {
            if (bitmap != null && bitmap.Width == width && bitmap.Height == height)
                return true;

            FreeBitmap();
            memoryDc = CreateCompatibleDC(screenDc);
            if (memoryDc == IntPtr.Zero)
                return false;

            BitmapInfo info = new BitmapInfo
            {
                Size = (uint)Marshal.SizeOf(typeof(BitmapInfo)),
                Width = width,
                Height = -height,
                Planes = 1,
                BitsPerPixel = 32
            };
            IntPtr pixels;
            nativeBitmap = CreateDIBSection(screenDc, ref info, 0, out pixels, IntPtr.Zero, 0);
            if (nativeBitmap == IntPtr.Zero || pixels == IntPtr.Zero)
            {
                FreeBitmap();
                return false;
            }
            previousBitmap = SelectObject(memoryDc, nativeBitmap);
            if (previousBitmap == IntPtr.Zero || previousBitmap == new IntPtr(-1))
            {
                FreeBitmap();
                return false;
            }

            try
            {
                bitmap = new Bitmap(width, height, width * 4, PixelFormat.Format32bppRgb, pixels);
            }
            catch
            {
                FreeBitmap();
                throw;
            }
            const int halftone = 4;
            SetStretchBltMode(memoryDc, halftone);
            SetBrushOrgEx(memoryDc, 0, 0, IntPtr.Zero);
            return true;
        }

        private void FreeBitmap()
        {
            if (bitmap != null)
            {
                bitmap.Dispose();
                bitmap = null;
            }
            if (memoryDc != IntPtr.Zero && previousBitmap != IntPtr.Zero && previousBitmap != new IntPtr(-1))
                SelectObject(memoryDc, previousBitmap);
            previousBitmap = IntPtr.Zero;
            if (memoryDc != IntPtr.Zero)
            {
                DeleteDC(memoryDc);
                memoryDc = IntPtr.Zero;
            }
            if (nativeBitmap != IntPtr.Zero)
            {
                DeleteObject(nativeBitmap);
                nativeBitmap = IntPtr.Zero;
            }
        }

        public void Dispose()
        {
            FreeBitmap();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect Bounds;
            public NativeRect WorkArea;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfo
        {
            public uint Size;
            public int Width;
            public int Height;
            public ushort Planes;
            public ushort BitsPerPixel;
            public uint Compression;
            public uint ImageSize;
            public int PixelsPerMeterX;
            public int PixelsPerMeterY;
            public uint ColorsUsed;
            public uint ImportantColors;
        }

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr context);

        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(int awareness);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr window, out NativeRect rectangle);

        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr window, ref NativePoint point);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromRect(ref NativeRect rectangle, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo information);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr window);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr window, IntPtr dc);

        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, uint processId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder imageName,
            ref int size);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr pixels,
            IntPtr mapping, uint offset);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr value);

        [DllImport("gdi32.dll")]
        private static extern int SetStretchBltMode(IntPtr dc, int mode);

        [DllImport("gdi32.dll")]
        private static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr previousOrigin);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source,
            int sourceX, int sourceY, uint operation);

        [DllImport("gdi32.dll")]
        private static extern bool StretchBlt(IntPtr target, int x, int y, int width, int height, IntPtr source,
            int sourceX, int sourceY, int sourceWidth, int sourceHeight, uint operation);

        [DllImport("gdi32.dll")]
        private static extern bool GdiFlush();
    }
}
