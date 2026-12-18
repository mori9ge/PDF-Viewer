using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using PdfViewer.Core.IO;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Limits;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Reads what is dragged onto the window from another application (phase O1): files (FileDrop) or image data without a
/// file (a picture dragged out of a browser: "PNG" or a bitmap, O1.4). Page drags of this application are never read
/// as files here before the drop (reading their FileDrop would create the export file). The file list is what
/// <see cref="Core.Documents.DropRouter"/> decides on. Image data is only copied here (OLE needs the UI thread), never
/// decoded: <see cref="DroppedItems.Resolve"/> checks and writes it in the background (decision 109).
/// </summary>
internal static class DroppedData
{
    /// <summary>Stand-in name for image data while dragging (routed like a PNG file).</summary>
    internal const string ImageDataName = "Bild.png";

    /// <summary>Stand-in name for pages dragged from another window (they arrive as a PDF on the drop).</summary>
    private const string PagesName = "Seiten.pdf";

    /// <summary>Whether anything droppable from outside is offered (files, pages of another window, image data).</summary>
    public static bool IsPresent(IDataObject data) =>
        Try(() => data.GetDataPresent(DataFormats.FileDrop) || RawImageData.IsPresent(data));

    /// <summary>
    /// The files for the decision while dragging: the FileDrop list (folders marked with a trailing backslash, so they
    /// count as unsupported), a stand-in for pages of another window or for image data; empty if nothing usable.
    /// </summary>
    public static IReadOnlyList<string> Peek(IDataObject data)
    {
        if (Try(() => data.GetDataPresent(PageDragData.Format)))
        {
            return new[] { PagesName };
        }

        if (ReadFileDrop(data) is { Length: > 0 } files)
        {
            return files;
        }

        return Try(() => RawImageData.IsPresent(data)) ? new[] { ImageDataName } : Array.Empty<string>();
    }

    /// <summary>
    /// What the drop delivers (UI thread, in the drop handler): the FileDrop list (for pages of another window this
    /// creates their export file), or the image data copied as offered; empty if nothing could be read.
    /// </summary>
    public static DroppedItems Materialize(IDataObject data)
    {
        if (ReadFileDrop(data) is { Length: > 0 } files)
        {
            return new DroppedItems(files, null);
        }

        return RawImageData.Read(data, "Gezogenes Bild") is { } image ? new DroppedItems(Array.Empty<string>(), image) : DroppedItems.Empty;
    }

    /// <summary>The FileDrop list (folders marked with a trailing backslash), or null.</summary>
    internal static string[]? ReadFileDrop(IDataObject data) =>
        Try(() => data.GetDataPresent(DataFormats.FileDrop) ? data.GetData(DataFormats.FileDrop) as string[] : null)
            ?.Select(f => Directory.Exists(f) ? f.TrimEnd('\\', '/') + "\\" : f).ToArray();

    internal static T? Try<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is COMException or ExternalException)
        {
            return default; // the source no longer provides the data
        }
    }
}

/// <summary>
/// What a drop or paste delivers: files, or image data without a file (<see cref="Image"/>), which becomes a file in the
/// background (<see cref="Resolve"/>).
/// </summary>
internal sealed record DroppedItems(IReadOnlyList<string> Files, RawImageData? Image)
{
    public static DroppedItems Empty { get; } = new(Array.Empty<string>(), null);

    public bool IsEmpty => Files.Count == 0 && Image is null;

    /// <summary>The names to route on before the image data is a file (a stand-in name for it).</summary>
    public IReadOnlyList<string> Names => Image is null ? Files : new[] { DroppedData.ImageDataName };

    /// <summary>
    /// Worker thread: the files to use. Image data is checked against the limits on its header and written to the app's
    /// temp folder as it is (PNG) or as a BMP file (DIB); <c>Error</c> says why it could not be used.
    /// </summary>
    public (IReadOnlyList<string> Files, string? Error) Resolve()
    {
        if (Image is null)
        {
            return (Files, null);
        }

        var (path, error) = Image.Save();
        return path is null ? (Array.Empty<string>(), error) : (new[] { path }, null);
    }
}

/// <summary>
/// Image data from the clipboard or a drop, copied as offered (decision 109): the "PNG" format (compressed, preferred),
/// a device-independent bitmap (DIB, uncompressed), or a bitmap object WPF already decoded (in-process data, last
/// resort). Nothing is decoded on the UI thread: the pixel size comes from the PNG header or the DIB header and is
/// checked against <see cref="ResourceLimits.CheckImage(long, long)"/> before anything is written; the file is then
/// imported like any other image (with the same checks before decoding).
/// </summary>
internal sealed class RawImageData
{
    private const string PngFormat = "PNG";
    private const int BitmapFileHeaderSize = 14;

    private static readonly byte[] PngSignature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly byte[]? _bytes;
    private readonly BitmapSource? _bitmap;

    private RawImageData(bool isPng, byte[]? bytes, BitmapSource? bitmap, string name)
    {
        IsPng = isPng;
        _bytes = bytes;
        _bitmap = bitmap;
        Name = name;
    }

    /// <summary>The data is a PNG file (else a DIB or a decoded bitmap).</summary>
    public bool IsPng { get; }

    /// <summary>The start of the temp file name ("Zwischenablage", "Gezogenes Bild").</summary>
    public string Name { get; }

    /// <summary>Copied bytes (0 for a decoded bitmap).</summary>
    public long Length => _bytes?.LongLength ?? 0;

    public static bool IsPresent(IDataObject data) =>
        data.GetDataPresent(PngFormat) || data.GetDataPresent(DataFormats.Dib) || data.GetDataPresent(DataFormats.Bitmap);

    /// <summary>For tests: PNG file bytes or a DIB (BITMAPINFOHEADER and pixels).</summary>
    internal static RawImageData FromBytes(byte[] bytes, bool isPng, string name) => new(isPng, bytes, null, name);

    /// <summary>
    /// UI thread: copies the image data of <paramref name="data"/> (PNG preferred, then DIB, then a bitmap object), or
    /// null if there is none or the source no longer provides it.
    /// </summary>
    public static RawImageData? Read(IDataObject data, string name)
    {
        try
        {
            if (data.GetDataPresent(PngFormat) && Bytes(data.GetData(PngFormat)) is { Length: > 0 } png)
            {
                return new RawImageData(true, png, null, name);
            }

            if (data.GetDataPresent(DataFormats.Dib) && Bytes(data.GetData(DataFormats.Dib)) is { Length: > 0 } dib)
            {
                return new RawImageData(false, dib, null, name);
            }

            // In-process data (or a source that offers neither): WPF has already decoded the bitmap.
            if (data.GetDataPresent(DataFormats.Bitmap) && data.GetData(DataFormats.Bitmap) is BitmapSource bitmap)
            {
                if (!bitmap.IsFrozen && bitmap.CanFreeze)
                {
                    bitmap.Freeze();
                }

                return bitmap.IsFrozen ? new RawImageData(false, null, bitmap, name) : null;
            }
        }
        catch (Exception ex) when (ex is COMException or ExternalException or IOException or OutOfMemoryException or ArgumentException)
        {
            AppLog.Warning(LogCategory.Exception, $"image data could not be read: {ex.Message}");
        }

        return null;
    }

    /// <summary>The pixel size from the PNG header (IHDR) or the DIB header, without decoding; null if damaged.</summary>
    public PixelSize? ReadSize()
    {
        if (_bitmap is not null)
        {
            return new PixelSize(_bitmap.PixelWidth, _bitmap.PixelHeight);
        }

        var bytes = _bytes!;
        if (IsPng)
        {
            // Signature, then the IHDR chunk: length (4), type (4), width (4), height (4), big-endian.
            return bytes.Length >= 24 && bytes.AsSpan(0, 8).SequenceEqual(PngSignature) && bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8)
                ? new PixelSize(BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16)), BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20)))
                : null;
        }

        return DibLayout(bytes) is { } layout ? layout.Size : null;
    }

    /// <summary>
    /// Worker thread: checks the size and writes the data into the app's temp folder (cleaned up at start and exit):
    /// a PNG as it is, a DIB as a BMP file, a decoded bitmap as PNG. Returns the path, or the reason it was not written.
    /// </summary>
    public (string? Path, string? Error) Save()
    {
        if (ReadSize() is not { } size)
        {
            return (null, "Die Bilddaten sind beschädigt oder haben ein unbekanntes Format.");
        }

        var verdict = ResourceLimits.CheckImage(size.Width, size.Height);
        if (verdict.IsRejected)
        {
            return (null, verdict.Reason);
        }

        try
        {
            var dir = AppTempFolder.Default.CreateSubfolder("clipboard");
            var path = Path.Combine(dir, $"{Name}_{DateTime.Now:yyyyMMdd_HHmmss_fff}{(IsPng || _bitmap is not null ? ".png" : ".bmp")}");
            using var file = File.Create(path);
            if (_bitmap is not null)
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(_bitmap));
                encoder.Save(file);
            }
            else if (IsPng)
            {
                file.Write(_bytes);
            }
            else
            {
                // BITMAPFILEHEADER in front of the DIB: "BM", file size, reserved, offset of the pixels.
                var header = new byte[BitmapFileHeaderSize];
                header[0] = (byte)'B';
                header[1] = (byte)'M';
                BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(2), (uint)Math.Min(uint.MaxValue, BitmapFileHeaderSize + _bytes!.LongLength));
                BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(10), (uint)(BitmapFileHeaderSize + DibLayout(_bytes)!.Value.PixelOffset));
                file.Write(header);
                file.Write(_bytes);
            }

            return (path, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or COMException or InvalidOperationException)
        {
            AppLog.Warning(LogCategory.Exception, $"image data could not be saved: {ex.Message}");
            return (null, $"Die Bilddaten konnten nicht gespeichert werden: {ex.Message}");
        }
    }

    /// <summary>
    /// Pixel size and the offset of the pixels in a DIB (header, bit masks, color table), or null if the header is
    /// damaged or does not fit into the data.
    /// </summary>
    internal static (PixelSize Size, long PixelOffset)? DibLayout(byte[] dib)
    {
        if (dib.Length < 12)
        {
            return null;
        }

        var span = dib.AsSpan();
        var headerSize = BinaryPrimitives.ReadUInt32LittleEndian(span);
        long width, height, colors;
        int bitCount;
        long masks = 0;
        if (headerSize == 12)
        {
            // BITMAPCOREHEADER: 16-bit size, color table of RGB triples.
            width = BinaryPrimitives.ReadUInt16LittleEndian(span[4..]);
            height = BinaryPrimitives.ReadUInt16LittleEndian(span[6..]);
            bitCount = BinaryPrimitives.ReadUInt16LittleEndian(span[10..]);
            colors = bitCount <= 8 ? (1L << bitCount) * 3 : 0;
        }
        else if (headerSize is >= 40 and <= 1024 && dib.Length >= 40)
        {
            // BITMAPINFOHEADER and its V4/V5 extensions; a negative height means top-down rows.
            width = BinaryPrimitives.ReadInt32LittleEndian(span[4..]);
            height = Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(span[8..]));
            bitCount = BinaryPrimitives.ReadUInt16LittleEndian(span[14..]);
            var compression = BinaryPrimitives.ReadUInt32LittleEndian(span[16..]);
            var used = BinaryPrimitives.ReadUInt32LittleEndian(span[32..]);
            if (headerSize == 40)
            {
                masks = compression switch { 3 => 12, 6 => 16, _ => 0 }; // BI_BITFIELDS, BI_ALPHABITFIELDS
            }

            colors = (used != 0 ? Math.Min(used, 256) : bitCount <= 8 ? 1L << bitCount : 0) * 4;
        }
        else
        {
            return null;
        }

        var offset = headerSize + masks + colors;
        return bitCount is > 0 and <= 32 && offset <= dib.Length ? (new PixelSize(width, height), offset) : null;
    }

    private static byte[]? Bytes(object? data) => data switch
    {
        MemoryStream stream => stream.ToArray(),
        byte[] bytes => bytes,
        Stream stream => Copy(stream),
        _ => null,
    };

    private static byte[] Copy(Stream stream)
    {
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
