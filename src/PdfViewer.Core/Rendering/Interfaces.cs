using PdfViewer.Core.Documents;
using PdfViewer.Core.Text;

namespace PdfViewer.Core.Rendering;

/// <summary>
/// An opened PDF document. All sizes are in PDF points (1/72 inch) in display orientation:
/// page rotation (/Rotate) and CropBox are already applied, origin is top-left, Y grows downwards.
/// </summary>
public interface IPdfDocument : IDisposable
{
    int PageCount { get; }

    /// <summary>Display size of the page in points. Cheap: must not parse page content.</summary>
    SizeD GetPageSize(int pageIndex);

    /// <summary>Page rotation in degrees (0, 90, 180, 270). May load the page lazily.</summary>
    int GetPageRotation(int pageIndex);
}

/// <summary>Renders arbitrary page regions. Called from worker threads, never from the UI thread.</summary>
public interface IPageRenderer
{
    /// <summary>
    /// Renders <paramref name="sourceRect"/> (page points, display orientation including the page's
    /// <see cref="PageRef.Rotation"/>) into a bitmap of <paramref name="targetWidth"/> x <paramref name="targetHeight"/> pixels.
    /// </summary>
    PixelBuffer RenderTile(PageRef page, RectD sourceRect, int targetWidth, int targetHeight, CancellationToken cancellationToken);
}

/// <summary>Extracts text with per-character boxes. Called from worker threads, never from the UI thread.</summary>
public interface IPageTextProvider
{
    /// <summary>Text of the page; boxes in display orientation including <see cref="PageRef.Rotation"/>.</summary>
    PageText GetPageText(PageRef page, CancellationToken cancellationToken);
}

/// <summary>All pages of all source documents: sizes, rendering and text, addressed by <see cref="PageRef"/>.</summary>
public interface IPageSource : IPageRenderer, IPageTextProvider
{
    /// <summary>Display size in points including <see cref="PageRef.Rotation"/>. Cheap (no page parsing).</summary>
    SizeD GetPageSize(PageRef page);
}
