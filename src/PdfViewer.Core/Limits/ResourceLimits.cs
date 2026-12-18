using System.Globalization;

namespace PdfViewer.Core.Limits;

/// <summary>Pixel size of one image or frame, as the decoder reports it before decoding.</summary>
public readonly record struct PixelSize(long Width, long Height);

/// <summary>
/// The limits for files before they are unpacked (decisions 107, 108): pure logic on metadata (pixel size, frame and
/// page count, file size, page size in points), no decoding. Every check returns a <see cref="ResourceVerdict"/>:
/// allowed, ask (with the reason and the expected cost), or rejected (with the reason). Products and sums are computed
/// in <c>long</c> with <c>checked</c>; an overflow means "too large", never a wrong small number.
/// </summary>
public static class ResourceLimits
{
    /// <summary>Largest image or TIFF frame: 100 megapixels (10.000 × 10.000; measured: 1,2 GB while importing).</summary>
    public const long MaxImagePixels = 100_000_000;

    /// <summary>Most frames of one image import (multi-page TIFF): one page per frame.</summary>
    public const int MaxImageFrames = 500;

    /// <summary>Above this sum of pixels over all frames the import asks (about 1 GB, see <see cref="ImportBytesPerPixel"/>).</summary>
    public const long AskImportPixels = 250_000_000;

    /// <summary>Above this sum of pixels over all frames the import is rejected (about 4 GB).</summary>
    public const long MaxImportPixels = 1_000_000_000;

    /// <summary>Working memory of the image import per pixel (measured: decoded frame, BGRA array, RGB copy in PDFium).</summary>
    public const long ImportBytesPerPixel = 4;

    /// <summary>From this file size on, opening asks: the whole file is held in memory.</summary>
    public const long AskFileBytes = 512L * 1024 * 1024;

    /// <summary>Files larger than this are rejected.</summary>
    public const long MaxFileBytes = 4L * 1024 * 1024 * 1024;

    /// <summary>Above this page count opening asks (measured: 100.000 pages 250 MB, 1,4 s).</summary>
    public const long AskPageCount = 100_000;

    /// <summary>Above this page count opening is rejected (measured: 1.000.000 pages 2,3 GB, 15 s).</summary>
    public const long MaxPageCount = 1_000_000;

    /// <summary>Memory PDFium needs per page while opening (measured: 2,3–2,5 KB).</summary>
    public const long BytesPerPage = 2_500;

    /// <summary>Pages smaller than this (1 pt = 1/72 inch) on one side are asked about: nothing on them is visible.</summary>
    public const double MinPageSide = 1;

    /// <summary>Largest regular page side: 14.400 pt (200 inch, 5,08 m), the limit of the PDF format (ISO 32000, Annex C).</summary>
    public const double MaxRegularPageSide = 14_400;

    /// <summary>
    /// Largest page side at all: 200.000 pt (about 70,6 m). At the highest zoom (800 %) and 300 % display scaling this is
    /// 6,4 million device pixels, safely within <c>int</c> and within the 24-bit precision of WPF's <c>float</c>
    /// composition (16,7 million). Larger pages are rejected.
    /// </summary>
    public const double MaxPageSide = 200_000;

    private const long MiB = 1024 * 1024;

    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>The size of a file before it is read.</summary>
    public static ResourceVerdict CheckFileSize(long bytes)
    {
        if (bytes < 0)
        {
            return ResourceVerdict.Reject("Die Dateigröße ist ungültig.");
        }

        if (bytes > MaxFileBytes)
        {
            return ResourceVerdict.Reject(Format($"Die Datei ist {Size(bytes)} groß. Dateien über {Size(MaxFileBytes)} werden nicht geöffnet."));
        }

        return bytes >= AskFileBytes
            ? ResourceVerdict.Ask(Format($"Die Datei ist {Size(bytes)} groß und wird vollständig in den Arbeitsspeicher geladen."))
            : ResourceVerdict.Allowed;
    }

    /// <summary>A single image (one frame).</summary>
    public static ResourceVerdict CheckImage(long width, long height) => CheckImage(new[] { new PixelSize(width, height) });

    /// <summary>
    /// An image import: every frame within <see cref="MaxImagePixels"/>, at most <see cref="MaxImageFrames"/> frames, and
    /// the sum of all pixels against <see cref="AskImportPixels"/> and <see cref="MaxImportPixels"/>.
    /// </summary>
    public static ResourceVerdict CheckImage(IReadOnlyList<PixelSize> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        return CheckImage(frames.Count, frames);
    }

    /// <summary>
    /// Like <see cref="CheckImage(IReadOnlyList{PixelSize})"/>, with the frame count known before the frames are read
    /// (a TIFF with a million frames is rejected without reading any of them; <paramref name="frames"/> is then not
    /// enumerated).
    /// </summary>
    public static ResourceVerdict CheckImage(long frameCount, IEnumerable<PixelSize> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        if (frameCount <= 0)
        {
            return ResourceVerdict.Reject("Das Bild enthält keine Bilddaten.");
        }

        if (frameCount > MaxImageFrames)
        {
            return ResourceVerdict.Reject(Format($"Das Bild hat {frameCount:N0} Seiten. Höchstens {MaxImageFrames:N0} Seiten pro Bild werden eingefügt."));
        }

        long total = 0;
        var index = 0;
        foreach (var frame in frames)
        {
            index++;
            var page = frameCount > 1 ? Format($" (Seite {index:N0})") : string.Empty;
            if (frame.Width <= 0 || frame.Height <= 0)
            {
                return ResourceVerdict.Reject($"Das Bild hat ungültige Maße{page}.");
            }

            var pixels = Multiply(frame.Width, frame.Height);
            if (pixels is null or > MaxImagePixels)
            {
                return ResourceVerdict.Reject(Format($"Das Bild ist {frame.Width:N0} × {frame.Height:N0} Pixel groß{page}. Höchstens {MaxImagePixels / 1_000_000:N0} Megapixel pro Bild werden geöffnet."));
            }

            total += pixels.Value; // at most 500 × 10^8: no overflow
        }

        if (total > MaxImportPixels)
        {
            return ResourceVerdict.Reject(Format($"Die {frameCount:N0} Seiten des Bilds haben zusammen {Megapixels(total)} Megapixel und bräuchten rund {Size(total * ImportBytesPerPixel)} Arbeitsspeicher. Höchstens {MaxImportPixels / 1_000_000:N0} Megapixel pro Bild werden eingefügt."));
        }

        return total > AskImportPixels
            ? ResourceVerdict.Ask(Format($"Die {frameCount:N0} Seiten des Bilds haben zusammen {Megapixels(total)} Megapixel. Das Einfügen braucht rund {Size(total * ImportBytesPerPixel)} Arbeitsspeicher."))
            : ResourceVerdict.Allowed;
    }

    /// <summary>The page count of a PDF, before the pages are read.</summary>
    public static ResourceVerdict CheckPageCount(long pages)
    {
        if (pages < 0)
        {
            return ResourceVerdict.Reject("Die Seitenzahl des Dokuments ist ungültig.");
        }

        if (pages > MaxPageCount)
        {
            return ResourceVerdict.Reject(Format($"Das Dokument hat {pages:N0} Seiten. Dokumente mit mehr als {MaxPageCount:N0} Seiten werden nicht geöffnet."));
        }

        return pages > AskPageCount
            ? ResourceVerdict.Ask(Format($"Das Dokument hat {pages:N0} Seiten. Das Öffnen braucht rund {Size(pages * BytesPerPage)} Arbeitsspeicher und kann einige Sekunden dauern."))
            : ResourceVerdict.Allowed;
    }

    /// <summary>One page size in points (after /Rotate and CropBox).</summary>
    public static ResourceVerdict CheckPageSize(double width, double height) => CheckPageSize(width, height, null);

    /// <summary>
    /// All page sizes of a document: the strictest verdict, naming the first page that causes it and how many pages
    /// share it.
    /// </summary>
    public static ResourceVerdict CheckPageSizes(IReadOnlyList<SizeD> sizes)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        var worst = ResourceVerdict.Allowed;
        var count = 0;
        for (var i = 0; i < sizes.Count; i++)
        {
            var verdict = CheckPageSize(sizes[i].Width, sizes[i].Height, sizes.Count > 1 ? i + 1 : null);
            if (verdict.Kind > worst.Kind)
            {
                (worst, count) = (verdict, 1);
            }
            else if (verdict.Kind == worst.Kind && !verdict.IsAllowed)
            {
                count++;
            }
        }

        return count > 1 ? worst with { Reason = worst.Reason + Format($" Das betrifft {count:N0} Seiten.") } : worst;
    }

    private static ResourceVerdict CheckPageSize(double width, double height, int? pageNumber)
    {
        var page = pageNumber is { } n ? Format($"Seite {n:N0}") : "Die Seite";
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
        {
            return ResourceVerdict.Reject($"{page} hat eine ungültige Größe.");
        }

        var size = Format($"{width:N0} × {height:N0} pt ({Meters(width)} × {Meters(height)} m)");
        if (width > MaxPageSide || height > MaxPageSide)
        {
            return ResourceVerdict.Reject(Format($"{page} ist {size} groß. Seiten über {MaxPageSide:N0} pt ({Meters(MaxPageSide)} m) werden nicht geöffnet."));
        }

        if (width > MaxRegularPageSide || height > MaxRegularPageSide)
        {
            return ResourceVerdict.Ask(Format($"{page} ist {size} groß, größer als im PDF-Format vorgesehen ({MaxRegularPageSide:N0} pt)."));
        }

        return width < MinPageSide || height < MinPageSide
            ? ResourceVerdict.Ask(Format($"{page} ist nur {width:N3} × {height:N3} pt groß; darauf ist nichts zu erkennen."))
            : ResourceVerdict.Allowed;
    }

    /// <summary>width × height, or null if it does not fit into a <c>long</c>.</summary>
    private static long? Multiply(long width, long height)
    {
        try
        {
            return checked(width * height);
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    private static string Size(long bytes) => bytes >= 1024 * MiB
        ? (bytes / (1024.0 * MiB)).ToString("N1", German) + " GB"
        : (bytes / (double)MiB).ToString("N0", German) + " MB";

    private static string Megapixels(long pixels) => (pixels / 1_000_000.0).ToString("N0", German);

    private static string Meters(double points) => (points / 72 * 0.0254).ToString("N2", German);

    private static string Format(FormattableString text) => text.ToString(German);
}
