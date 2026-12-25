using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace PdfViewer.IntegrationTests;

/// <summary>Helpers for the print tests: bitmaps of this process, comparison of two pictures.</summary>
internal static partial class PrintTestHelpers
{
    /// <summary>Runs <paramref name="action"/> on a new STA thread (WPF drawing) and returns its result.</summary>
    public static T OnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = action();
            }
#pragma warning disable CA1031 // rethrown on the test thread
            catch (Exception ex)
#pragma warning restore CA1031
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            throw new InvalidOperationException("STA action failed", error);
        }

        return result;
    }

    /// <summary>BGRA pixels of a WPF bitmap (any 32-bit format).</summary>
    public static byte[] PixelsOf(BitmapSource bitmap)
    {
        var converted = new FormatConvertedBitmap(bitmap, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4];
        converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);
        return pixels;
    }

    /// <summary>
    /// Compares two BGRA images of equal size in blocks of <paramref name="block"/> pixels (mean gray per block), so
    /// that anti-aliasing differences of single edge pixels do not count. Returns the largest and the mean block difference.
    /// </summary>
    public static (double Max, double Mean) CompareBlocks(byte[] a, byte[] b, int width, int height, int block)
    {
        var max = 0.0;
        var sum = 0.0;
        var count = 0;
        for (var by = 0; by + block <= height; by += block)
        {
            for (var bx = 0; bx + block <= width; bx += block)
            {
                double ga = 0, gb = 0;
                for (var y = by; y < by + block; y++)
                {
                    for (var x = bx; x < bx + block; x++)
                    {
                        var i = ((y * width) + x) * 4;
                        ga += a[i] + a[i + 1] + a[i + 2];
                        gb += b[i] + b[i + 1] + b[i + 2];
                    }
                }

                var diff = Math.Abs(ga - gb) / (3.0 * block * block);
                max = Math.Max(max, diff);
                sum += diff;
                count++;
            }
        }

        return (max, count == 0 ? 0 : sum / count);
    }

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr CreateCompatibleDC(IntPtr dc);

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfoHeader header, uint usage, out IntPtr bits, IntPtr section, uint offset);

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr SelectObject(IntPtr dc, IntPtr obj);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(IntPtr obj);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(IntPtr dc);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PatBlt(IntPtr dc, int x, int y, int width, int height, uint rop);

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
    }
}
