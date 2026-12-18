using PdfViewer.Core.Documents;

namespace PdfViewer.Core.Links;

/// <summary>
/// Reads the links of source pages (implemented over PDFium in <c>PdfViewer.Pdfium</c>). Called from worker threads only,
/// never from the UI thread; implementations serialize their PDF library access themselves.
/// </summary>
public interface IPageLinkProvider
{
    /// <summary>
    /// Links of the source page in page coordinates (the page's own /Rotate and CropBox applied, the user rotation
    /// <see cref="PageRef.Rotation"/> ignored, like page texts): /Link annotations and URLs recognized in the text.
    /// </summary>
    IReadOnlyList<PageLink> GetPageLinks(PageRef page, CancellationToken cancellationToken);

    /// <summary>
    /// The target of an internal link of <paramref name="page"/>'s source document in page coordinates of the target
    /// page, or null if the target page does not exist.
    /// </summary>
    LinkJump? ResolveDestination(PageRef page, LinkDestination destination, CancellationToken cancellationToken);
}
