using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Links;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Sandbox;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.Pdfium;

/// <summary>
/// An opened source document as the viewer reads it (decision 167). Files of the user are a
/// <see cref="Sandbox.SandboxedDocument"/>: PDFium parses them in a process of its own with minimal rights, this process only
/// gets checked answers. <see cref="PdfiumDocument"/> is PDFium in this process: inside the worker, for pages the app makes from
/// images, and in tests. All members may be called from any thread; those that render or read page content block and belong on
/// worker threads.
/// </summary>
public interface ISourceDocument : IDisposable
{
    int PageCount { get; }

    FormKind FormKind { get; }

    /// <summary>The document has a form: widgets are drawn and may have edited values.</summary>
    bool HasForm { get; }

    bool IsEncrypted { get; }

    bool HasOwnerRights { get; }

    /// <summary>Opened with a password that can protect a copy again (decision 114).</summary>
    bool HasOpenPassword { get; }

    bool OpenPasswordTooLong { get; }

    /// <summary>The password the document was opened with: never log, store or show it (decision 114).</summary>
    internal string? OpenPassword { get; }

    /// <summary>Display size in points (own /Rotate and CropBox applied). Never blocks.</summary>
    SizeD GetPageSize(int pageIndex);

    /// <summary>Display size including an additional clockwise rotation. Never blocks.</summary>
    SizeD GetPageSize(int pageIndex, int rotation);

    /// <summary>
    /// Renders <paramref name="sourceRect"/> (points, in the display orientation after an additional clockwise
    /// <paramref name="rotation"/>) into a pooled BGRA buffer, with the form fields in the state <paramref name="forms"/>.
    /// </summary>
    PixelBuffer RenderTile(int pageIndex, int rotation, RectD sourceRect, int targetWidth, int targetHeight, FormRenderState? forms, TileRenderMode mode, WorkPriority priority, CancellationToken cancellationToken);

    /// <summary>The characters of a page without layout (see <see cref="PdfiumDocument.GetRawPageText"/>).</summary>
    RawPageText GetRawPageText(int pageIndex, int rotation, bool keepPageOpen, WorkPriority priority, CancellationToken cancellationToken);

    IReadOnlyList<PageLink> GetPageLinks(int pageIndex, CancellationToken cancellationToken);

    LinkJump? ResolveDestination(LinkDestination destination, CancellationToken cancellationToken);

    DocumentOutline ReadOutline(int sourceId, CancellationToken cancellationToken);

    /// <summary>Reads the form fields of all pages, one page after another, so rendering goes on in between.</summary>
    FormModel ReadFormModel(int sourceId, CancellationToken cancellationToken);

    /// <summary>Whether <paramref name="ownerPassword"/> opens the file with owner rights.</summary>
    bool VerifyOwnerPassword(string ownerPassword);

    /// <summary>
    /// Raised when the Highlight, Ink or text box annotations of a page were read from the file. Handlers only post work; they
    /// never call back into the document.
    /// </summary>
    event Action<int>? AnnotationsImported;

    /// <summary>Annotations taken over from the file, or null if the page was not loaded yet. Never blocks.</summary>
    PageAnnotations? TryGetImportedAnnotations(int pageIndex);

    /// <summary>Like <see cref="TryGetImportedAnnotations"/>, but loads the page if necessary.</summary>
    PageAnnotations GetImportedAnnotations(int pageIndex);

    /// <summary>
    /// Like <see cref="GetImportedAnnotations"/> for walking through all pages in the background (list of comments): gives way to
    /// everything the user looks at, and leaves the pages kept open for rendering alone.
    /// </summary>
    PageAnnotations ReadAnnotations(int pageIndex, CancellationToken cancellationToken);

    /// <summary>Closes the pages kept open for rendering (the tab was left).</summary>
    void ReleaseOpenPages();

    // For the writing worker (decision 171). Only SandboxedAssembly calls these.

    /// <summary>The form fields as the worker gets them: what <see cref="ReadFormModel"/> read, or null while it has not run.</summary>
    internal IReadOnlyList<FormWidgetData>? FormWidgets { get; }

    /// <summary>The bytes of the file as it was opened, kept alive also if this document is closed meanwhile. The caller disposes them.</summary>
    internal SharedMemory ShareFile();
}
