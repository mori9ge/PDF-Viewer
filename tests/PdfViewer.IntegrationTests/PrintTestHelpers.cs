using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Print path without a printer: PDFium renders into an enhanced metafile DC, which it treats exactly like a printer DC
/// (GDI printer driver, EMF print mode; the spooler receives the same kind of records). The metafile is then played
/// back into a 32-bit DIB of the same pixel size, so its pixels can be compared with the preview.
/// </summary>
internal static partial class PrintTestHelpers
{
    private const int HorzSize = 4;
    private const int VertSize = 6;
    private const int HorzRes = 8;
    private const int VertRes = 10;

    /// <summary>EMR_BEGINPATH: glyph outlines and vector paths.</summary>
    public const int EmrBeginPath = 59;

    /// <summary>EMR_STRETCHDIBITS: bitmaps (rasterized transparency, images).</summary>
    public const int EmrStretchDiBits = 81;

    public sealed record EmfResult(byte[] Pixels, int Width, int Height, int EmfBytes, IReadOnlyDictionary<int, int> RecordCounts);

    /// <summary>
    /// Renders a page of the print document through the EMF (printer) path at <paramref name="width"/> x <paramref name="height"/> pixels.
    /// An EMF DC takes its device size from the reference DC (the screen), and PDFium clips to that size; on a printer
    /// DC the device is the page. So the page is rendered in tiles that fit the screen, each into its own metafile
    /// (shifted with negative start offsets, as the printer path does for the printer margins), and played back at its place.
    /// <para>
    /// Only for pages without clipped content: the playback of an EMF does not reproduce PDFium's clip regions exactly
    /// (form field texts and the right and bottom field borders disappear in the played-back image, while the same page
    /// printed through the spooler is complete). Complete pages are compared through the spooler (Microsoft Print to PDF).
    /// </para>
    /// </summary>
    public static EmfResult RenderViaEmf(PdfiumPrintDocument document, int pageIndex, int width, int height, PrintRenderOptions options, int quarterTurns = 0)
    {
        const int tile = 400;
        var screen = GetDC(IntPtr.Zero);
        var memory = CreateCompatibleDC(screen);
        var header = new BitmapInfoHeader { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        var dib = CreateDIBSection(memory, ref header, 0, out var bits, IntPtr.Zero, 0);
        var old = SelectObject(memory, dib);
        var counts = new Dictionary<int, int>();
        var emfBytes = 0;
        try
        {
            const uint whiteness = 0x00FF0062;
            PatBlt(memory, 0, 0, width, height, whiteness);
            using var page = document.LoadPage(pageIndex);
            for (var top = 0; top < height; top += tile)
            {
                for (var left = 0; left < width; left += tile)
                {
                    var w = Math.Min(tile, width - left);
                    var h = Math.Min(tile, height - top);

                    // Frame in 0.01 mm so that one logical unit is one reference pixel; playback maps the frame onto the tile.
                    var frame = new Rect
                    {
                        Left = 0,
                        Top = 0,
                        Right = (int)Math.Round(w * GetDeviceCaps(screen, HorzSize) * 100.0 / GetDeviceCaps(screen, HorzRes)),
                        Bottom = (int)Math.Round(h * GetDeviceCaps(screen, VertSize) * 100.0 / GetDeviceCaps(screen, VertRes)),
                    };
                    var emfDc = CreateEnhMetaFileW(screen, null, ref frame, null);
                    Assert.NotEqual(IntPtr.Zero, emfDc);
                    page.RenderToDevice(emfDc, -left, -top, width, height, quarterTurns, options);
                    var emf = CloseEnhMetaFile(emfDc);
                    try
                    {
                        emfBytes += Count(emf, counts);
                        var rect = new Rect { Left = left, Top = top, Right = left + w, Bottom = top + h };
                        Assert.True(PlayEnhMetaFile(memory, emf, ref rect));
                    }
                    finally
                    {
                        DeleteEnhMetaFile(emf);
                    }
                }
            }

            var pixels = new byte[width * height * 4];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            return new EmfResult(pixels, width, height, emfBytes, counts);
        }
        finally
        {
            SelectObject(memory, old);
            DeleteObject(dib);
            DeleteDC(memory);
            _ = ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>Adds the record types of a metafile to <paramref name="counts"/> and returns its size in bytes.</summary>
    private static int Count(IntPtr emf, Dictionary<int, int> counts)
    {
        var size = GetEnhMetaFileBits(emf, 0, null);
        var bits = new byte[size];
        _ = GetEnhMetaFileBits(emf, size, bits);
        for (var offset = 0; offset + 8 <= bits.Length;)
        {
            var type = BitConverter.ToInt32(bits, offset);
            var length = BitConverter.ToInt32(bits, offset + 4);
            counts[type] = counts.GetValueOrDefault(type) + 1;
            if (length <= 0)
            {
                break;
            }

            offset += length;
        }

        return (int)size;
    }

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

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetDC(IntPtr window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(IntPtr window, IntPtr dc);

    [LibraryImport("gdi32.dll")]
    private static partial int GetDeviceCaps(IntPtr dc, int index);

    [LibraryImport("gdi32.dll", EntryPoint = "CreateEnhMetaFileW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr CreateEnhMetaFileW(IntPtr referenceDc, string? fileName, ref Rect frame, string? description);

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr CloseEnhMetaFile(IntPtr dc);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteEnhMetaFile(IntPtr emf);

    [LibraryImport("gdi32.dll")]
    private static partial uint GetEnhMetaFileBits(IntPtr emf, uint size, [Out] byte[]? data);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PlayEnhMetaFile(IntPtr dc, IntPtr emf, ref Rect bounds);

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
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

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
