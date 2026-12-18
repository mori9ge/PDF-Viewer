using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Synthetic files that are small on disk but expensive to open (decision 107): images with huge pixel dimensions,
/// TIFFs with many frames, PDFs with a huge MediaBox, very many pages or a large file size. All content is generated
/// here (zeros, white pixels, one line of ASCII text), nothing is taken from elsewhere.
/// </summary>
internal static class OversizedFiles
{
    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>
    /// A grayscale PNG (bit depth 1 or 8) of the given size, all black: every row is zeros, so the deflated data stays
    /// tiny (about a thousandth of the pixel data) however large the image is.
    /// </summary>
    public static byte[] Png(int width, int height, int bitDepth = 8)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (bitDepth is not (1 or 8))
        {
            throw new ArgumentOutOfRangeException(nameof(bitDepth));
        }

        var rowBytes = 1 + (int)(((long)width * bitDepth + 7) / 8); // filter byte + pixels
        using var idat = new MemoryStream();
        using (var zlib = new ZLibStream(idat, CompressionLevel.Fastest, leaveOpen: true))
        {
            var row = new byte[rowBytes];
            for (var y = 0; y < height; y++)
            {
                zlib.Write(row);
            }
        }

        using var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        WriteBigEndian(header, 0, (uint)width);
        WriteBigEndian(header, 4, (uint)height);
        header[8] = (byte)bitDepth;
        header[9] = 0; // grayscale
        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", idat.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    /// <summary>A multi-page TIFF: <paramref name="frames"/> white 1-bit pages, CCITT G4 (a few hundred bytes each).</summary>
    public static void WriteTiff(string path, int frames, int width, int height)
    {
        var stride = (width + 7) / 8;
        var pixels = new byte[stride * height];
        Array.Fill(pixels, (byte)0xFF); // BlackWhite: 1 = white
        var page = BitmapSource.Create(width, height, 300, 300, PixelFormats.BlackWhite, null, pixels, stride);
        page.Freeze();
        var encoder = new TiffBitmapEncoder { Compression = TiffCompressOption.Ccitt4 };
        var frame = BitmapFrame.Create(page);
        for (var i = 0; i < frames; i++)
        {
            encoder.Frames.Add(frame);
        }

        using var file = File.Create(path);
        encoder.Save(file);
    }

    /// <summary>One page with the given MediaBox size in points (any value, also beyond the PDF limits) and a line of text.</summary>
    public static byte[] PdfWithPageSize(double width, double height)
    {
        var w = new TestPdfWriter();
        var catalog = w.Reserve();
        var pages = w.Reserve();
        var font = w.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        var content = w.Stream("BT /F1 12 Tf 20 20 Td (Oversized page) Tj ET");
        // PDF numbers have no exponent: "0.######" writes 1e9 as 1000000000 and 3e38 with all its digits.
        var box = string.Create(CultureInfo.InvariantCulture, $"[0 0 {width:0.######} {height:0.######}]");
        var page = w.Add($"<< /Type /Page /Parent {pages} 0 R /MediaBox {box} /Resources << /Font << /F1 {font} 0 R >> >> /Contents {content} 0 R >>");
        w.Set(pages, $"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>");
        w.Set(catalog, $"<< /Type /Catalog /Pages {pages} 0 R >>");
        return w.Build(catalog);
    }

    /// <summary>
    /// An A4 page showing one black grayscale image XObject of the given pixel size (Flate-compressed zeros, so the file
    /// stays small): PDFium decodes it when the page is rendered.
    /// </summary>
    public static byte[] PdfWithImage(int width, int height, int bitsPerComponent = 8)
    {
        var rowBytes = (int)(((long)width * bitsPerComponent + 7) / 8);
        using var data = new MemoryStream();
        using (var zlib = new ZLibStream(data, CompressionLevel.Fastest, leaveOpen: true))
        {
            var row = new byte[rowBytes];
            for (var y = 0; y < height; y++)
            {
                zlib.Write(row);
            }
        }

        var w = new TestPdfWriter();
        var catalog = w.Reserve();
        var pages = w.Reserve();
        var image = w.Stream(data.ToArray(), string.Create(CultureInfo.InvariantCulture,
            $"/Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceGray /BitsPerComponent {bitsPerComponent} /Filter /FlateDecode "));
        var content = w.Stream("q 500 0 0 700 47 71 cm /Im0 Do Q");
        var page = w.Add($"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 595 842] /Resources << /XObject << /Im0 {image} 0 R >> >> /Contents {content} 0 R >>");
        w.Set(pages, $"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>");
        w.Set(catalog, $"<< /Type /Catalog /Pages {pages} 0 R >>");
        return w.Build(catalog);
    }

    /// <summary>
    /// A PDF with <paramref name="pageCount"/> A4 pages that share one content stream and font, written straight to
    /// the file (a million pages are about 60 MB). The page tree has two levels of at most 1000 kids.
    /// </summary>
    public static void WritePdfWithPages(string path, int pageCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageCount);
        const int Fanout = 1000;
        var groups = (pageCount + Fanout - 1) / Fanout;

        // Numbers: 1 catalog, 2 root, 3 font, 4 content, 5.. intermediate nodes, then the pages.
        const int Root = 2;
        var firstGroup = 5;
        var firstPage = firstGroup + groups;
        var count = firstPage + pageCount - 1;
        var offsets = new long[count + 1];
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
        using var writer = new StreamWriter(file, Encoding.Latin1, 1 << 20) { NewLine = "\n" };
        void Obj(int number, string body)
        {
            writer.Flush();
            offsets[number] = file.Position;
            writer.Write(string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n"));
        }

        writer.Write("%PDF-1.7\n");
        Obj(1, $"<< /Type /Catalog /Pages {Root} 0 R >>");
        Obj(Root, $"<< /Type /Pages /Count {pageCount} /Kids [{string.Join(' ', Enumerable.Range(firstGroup, groups).Select(g => $"{g} 0 R"))}] >>");
        Obj(3, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        const string Text = "BT /F1 24 Tf 72 720 Td (Many pages) Tj ET";
        Obj(4, $"<< /Length {Text.Length} >>\nstream\n{Text}\nendstream");
        for (var g = 0; g < groups; g++)
        {
            var first = firstPage + (g * Fanout);
            var kids = Math.Min(Fanout, pageCount - (g * Fanout));
            Obj(firstGroup + g, $"<< /Type /Pages /Parent {Root} 0 R /Count {kids} /Kids [{string.Join(' ', Enumerable.Range(first, kids).Select(p => $"{p} 0 R"))}] >>");
        }

        for (var p = 0; p < pageCount; p++)
        {
            Obj(firstPage + p, $"<< /Type /Page /Parent {firstGroup + (p / Fanout)} 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >> >> /Contents 4 0 R >>");
        }

        WriteXref(writer, file, offsets);
    }

    /// <summary>
    /// A one-page PDF of at least <paramref name="minimumBytes"/>: the page plus an unused stream object of zeros (no
    /// filter), so the file is large without being expensive to parse.
    /// </summary>
    public static void WriteLargePdf(string path, long minimumBytes)
    {
        var offsets = new long[6];
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
        using var writer = new StreamWriter(file, Encoding.Latin1, 1 << 20) { NewLine = "\n" };
        void Obj(int number, string body)
        {
            writer.Flush();
            offsets[number] = file.Position;
            writer.Write(string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n"));
        }

        writer.Write("%PDF-1.7\n");
        Obj(1, "<< /Type /Catalog /Pages 2 0 R >>");
        Obj(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Obj(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> >>");
        Obj(4, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        writer.Flush();
        offsets[5] = file.Position;
        var length = Math.Max(0, minimumBytes);
        writer.Write(string.Create(CultureInfo.InvariantCulture, $"5 0 obj\n<< /Length {length} >>\nstream\n"));
        writer.Flush();
        var zeros = new byte[1 << 20];
        for (var left = length; left > 0; left -= zeros.Length)
        {
            file.Write(zeros, 0, (int)Math.Min(zeros.Length, left));
        }

        writer.Write("\nendstream\nendobj\n");
        WriteXref(writer, file, offsets);
    }

    private static void WriteXref(StreamWriter writer, FileStream file, long[] offsets)
    {
        writer.Flush();
        var xref = file.Position;
        writer.Write(string.Create(CultureInfo.InvariantCulture, $"xref\n0 {offsets.Length}\n0000000000 65535 f \n"));
        for (var i = 1; i < offsets.Length; i++)
        {
            writer.Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        }

        writer.Write(string.Create(CultureInfo.InvariantCulture, $"trailer\n<< /Size {offsets.Length} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
    }

    private static void WriteChunk(Stream png, string type, byte[] data)
    {
        var buffer = new byte[4];
        WriteBigEndian(buffer, 0, (uint)data.Length);
        png.Write(buffer);
        var typeBytes = Encoding.ASCII.GetBytes(type);
        png.Write(typeBytes);
        png.Write(data);
        var crc = Crc32(Crc32(0xFFFFFFFF, typeBytes), data) ^ 0xFFFFFFFF;
        WriteBigEndian(buffer, 0, crc);
        png.Write(buffer);
    }

    private static void WriteBigEndian(byte[] target, int offset, uint value)
    {
        target[offset] = (byte)(value >> 24);
        target[offset + 1] = (byte)(value >> 16);
        target[offset + 2] = (byte)(value >> 8);
        target[offset + 3] = (byte)value;
    }

    private static uint Crc32(uint crc, byte[] data)
    {
        foreach (var b in data)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
