using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.Core;
using PdfViewer.Core.Limits;
using PdfViewer.Core.Rendering;
using PdfViewer.Pdfium;

namespace PdfViewer.App.Documents;

/// <summary>
/// Turns an image file into a PDF so it can be inserted like any other source document.
/// <list type="bullet">
/// <item>Decoding: Windows Imaging Component through WPF (part of .NET/Windows, no extra library). PNG, JPEG, BMP,
/// TIFF and GIF are built in; WebP works when the Windows "WebP Image Extensions" codec is installed (preinstalled on
/// Windows 11), otherwise a clear error is reported.</item>
/// <item>Page size: the image size at its DPI (96 DPI if the file has none or an implausible value), scaled down
/// proportionally to fit A4 (portrait or landscape, matching the image) if it is larger.</item>
/// <item>EXIF orientation is applied. A JPEG that needs no rotation is embedded unchanged (no re-encoding, no quality
/// loss); everything else is embedded as pixels (transparency composited onto white), which PDFium compresses.</item>
/// <item>Multi-page TIFF: one page per frame; GIF: the first frame.</item>
/// <item>Limits (decisions 108, 109): the file size is checked before reading, the frame count and every frame's pixel
/// size before decoding (the decoder is created without a cache, so reading sizes and metadata decodes no pixels); each
/// frame is decoded only when its page is built. A question goes to the <see cref="ResourceConsent"/>.</item>
/// </list>
/// Runs on a background thread (WIC objects are only used on that thread).
/// </summary>
internal static class ImageImporter
{
    private const double A4Short = 595.28;
    private const double A4Long = 841.89;
    private const double DefaultDpi = 96;

    /// <exception cref="InvalidDataException">The image cannot be decoded (damaged, unsupported or missing codec).</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="PdfOpenException">Beyond the limits (<see cref="PdfOpenError.TooLarge"/>) or the user said no to the
    /// question (<see cref="PdfOpenError.Declined"/>).</exception>
    public static byte[] ConvertToPdf(string path, ResourceConsent consent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consent);
        Admit(consent, ResourceLimits.CheckFileSize(new FileInfo(path).Length));
        var bytes = File.ReadAllBytes(path);

        // No cache: sizes, DPI and metadata come from the decoder without decoding pixels; a frame's pixels are decoded
        // when they are copied (OnLoad decoded every TIFF frame up front, before any size could be checked).
        BitmapDecoder decoder;
        try
        {
            decoder = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or COMException or ArgumentException or InvalidOperationException)
        {
            var webp = string.Equals(Path.GetExtension(path), ".webp", StringComparison.OrdinalIgnoreCase);
            throw new InvalidDataException(
                webp
                    ? "WebP-Bilder benötigen die Windows-Erweiterung „WebP-Bilderweiterungen“ (Microsoft Store)."
                    : $"Das Bild kann nicht gelesen werden: {ex.Message}",
                ex);
        }

        var frames = ReadFrames(decoder);
        if (frames.Count == 0)
        {
            throw new InvalidDataException("Das Bild enthält keine Bilddaten.");
        }

        Admit(consent, ResourceLimits.CheckImage(frames.Count, frames.Select(f => new PixelSize(f.PixelWidth, f.PixelHeight))));

        using var builder = new PdfiumPdfBuilder();
        foreach (var frame in frames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var orientation = ReadOrientation(frame);
            var size = PageSize(frame, orientation);
            var page = builder.AddPage(size.Width, size.Height);
            var target = new RectD(0, 0, size.Width, size.Height);
            if (decoder is JpegBitmapDecoder && orientation == 1)
            {
                builder.AddJpeg(page, bytes, target);
            }
            else
            {
                using var pixels = ToOpaqueBgra(Orient(frame, orientation));
                builder.AddImage(page, pixels, target);
            }
        }

        return builder.ToArray();
    }

    /// <summary>
    /// The frames to import: every TIFF frame, of other formats (GIF) the first. The list is a view: a frame is created
    /// (still without decoding) only when it is read, so a TIFF with a huge frame count is rejected on its count alone.
    /// </summary>
    private static IReadOnlyList<BitmapFrame> ReadFrames(BitmapDecoder decoder)
    {
        try
        {
            var frames = decoder.Frames;
            return decoder is TiffBitmapDecoder || frames.Count == 0 ? frames : new[] { frames[0] };
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or COMException or ArgumentException or InvalidOperationException)
        {
            throw new InvalidDataException($"Das Bild kann nicht gelesen werden: {ex.Message}", ex);
        }
    }

    /// <summary>Goes on if <paramref name="verdict"/> allows it or the user agreed; otherwise throws.</summary>
    /// <exception cref="PdfOpenException">Rejected (<see cref="PdfOpenError.TooLarge"/>) or declined (<see cref="PdfOpenError.Declined"/>).</exception>
    private static void Admit(ResourceConsent consent, ResourceVerdict verdict)
    {
        switch (consent.Decide(verdict))
        {
            case ResourceDecision.Rejected:
                throw new PdfOpenException(PdfOpenError.TooLarge, verdict.Reason);
            case ResourceDecision.Declined:
                throw new PdfOpenException(PdfOpenError.Declined, "Das Einfügen wurde abgebrochen.");
        }
    }

    /// <summary>EXIF orientation 1..8 (1 = upright) or 1 when the image has none.</summary>
    private static int ReadOrientation(BitmapFrame frame)
    {
        try
        {
            if (frame.Metadata is BitmapMetadata metadata && metadata.ContainsQuery("System.Photo.Orientation") &&
                metadata.GetQuery("System.Photo.Orientation") is ushort value && value is >= 1 and <= 8)
            {
                return value;
            }
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException or COMException)
        {
            // Metadata of some formats (e.g. GIF, BMP) cannot be queried: treat as upright.
        }

        return 1;
    }

    /// <summary>Page size in points: pixels at the image DPI, displayed orientation, at most A4.</summary>
    private static SizeD PageSize(BitmapFrame frame, int orientation)
    {
        static double Dpi(double value) => value is >= 20 and <= 2400 ? value : DefaultDpi;

        var swap = orientation >= 5; // 5..8 turn the image by 90°
        var width = (swap ? frame.PixelHeight / Dpi(frame.DpiY) : frame.PixelWidth / Dpi(frame.DpiX)) * 72;
        var height = (swap ? frame.PixelWidth / Dpi(frame.DpiX) : frame.PixelHeight / Dpi(frame.DpiY)) * 72;
        var (maxW, maxH) = width > height ? (A4Long, A4Short) : (A4Short, A4Long);
        var scale = Math.Min(1, Math.Min(maxW / width, maxH / height));
        return new SizeD(Math.Max(1, width * scale), Math.Max(1, height * scale));
    }

    /// <summary>Applies EXIF orientation (rotation in 90° steps, mirroring) without resampling.</summary>
    private static BitmapSource Orient(BitmapSource source, int orientation)
    {
        Transform? transform = orientation switch
        {
            2 => new ScaleTransform(-1, 1),
            3 => new RotateTransform(180),
            4 => new ScaleTransform(1, -1),
            5 => new TransformGroup { Children = { new ScaleTransform(-1, 1), new RotateTransform(270) } },
            6 => new RotateTransform(90),
            7 => new TransformGroup { Children = { new ScaleTransform(-1, 1), new RotateTransform(90) } },
            8 => new RotateTransform(270),
            _ => null,
        };

        if (transform is null)
        {
            return source;
        }

        var transformed = new TransformedBitmap(source, transform);
        transformed.Freeze();
        return transformed;
    }

    /// <summary>Converts to BGRA and composites transparent pixels onto white (PDF pages have a white background).</summary>
    private static PixelBuffer ToOpaqueBgra(BitmapSource source)
    {
        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var width = converted.PixelWidth;
        var height = converted.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[(long)stride * height > int.MaxValue ? throw new InvalidDataException("Das Bild ist zu groß.") : stride * height];
        converted.CopyPixels(new Int32Rect(0, 0, width, height), pixels, stride, 0);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var a = pixels[i + 3];
            if (a == 255)
            {
                continue;
            }

            for (var c = 0; c < 3; c++)
            {
                pixels[i + c] = (byte)(((pixels[i + c] * a) + (255 * (255 - a)) + 127) / 255);
            }

            pixels[i + 3] = 255;
        }

        return new PixelBuffer(width, height, stride, pixels);
    }
}
