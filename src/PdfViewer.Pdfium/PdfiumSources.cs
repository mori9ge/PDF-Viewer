using System.Collections.Concurrent;
using System.Diagnostics;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Links;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Sandbox;
using PdfViewer.Core.Text;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.Pdfium;

/// <summary>An opened source document and where it came from.</summary>
/// <param name="Id">The <see cref="PageRef.SourceId"/> of its pages.</param>
/// <param name="Document">The document (its file stays unlocked): read in the PDF worker, except pages the app made from images (decision 167).</param>
/// <param name="DisplayName">File name for messages and export file names.</param>
/// <param name="FilePath">Original file, or null for generated sources (e.g. an image turned into a PDF page).</param>
public sealed record PdfSource(int Id, ISourceDocument Document, string DisplayName, string? FilePath);

/// <summary>
/// All source documents of an editing session. Every opened or inserted PDF (and every image converted to a PDF)
/// is a source with its own <see cref="PageRef.SourceId"/>. Resolves <see cref="PageRef"/>s for rendering and text.
/// <para>
/// Threading: PDFium calls stay serialized, per worker process for the user's files and by <see cref="PdfiumLibrary.Sync"/> in
/// this process. Sources may be added on the UI thread while workers render; a worker that
/// still holds a source being removed gets an <see cref="ObjectDisposedException"/>, which the schedulers ignore.
/// </para>
/// </summary>
public sealed class PdfiumSources : IPageSource, IAnnotationSource, IPageLinkProvider, IDisposable
{
    /// <summary>Source ids are unique in the whole process: the shared caches of all open documents are keyed by them.</summary>
    private static int _nextId;

    private readonly ConcurrentDictionary<int, PdfSource> _sources = new();
    private bool _disposed;

    public int Count => _sources.Count;

    public IEnumerable<PdfSource> All => _sources.Values.OrderBy(s => s.Id);

    /// <summary>Registers a document and returns its source.</summary>
    public PdfSource Add(ISourceDocument document, string displayName, string? filePath)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var source = new PdfSource(Interlocked.Increment(ref _nextId), document, displayName, filePath);
        _sources[source.Id] = source;
        document.AnnotationsImported += index => AnnotationsImported?.Invoke(new PageRef(source.Id, index));
        SourceAdded?.Invoke(source);
        return source;
    }

    /// <summary>Raised on the adding thread after a source was registered (the session reads its form fields).</summary>
    public event Action<PdfSource>? SourceAdded;

    /// <summary>Renders a tile with the form fields in the given state (see <see cref="ISourceDocument.RenderTile"/>).</summary>
    public PixelBuffer RenderTile(PageRef page, RectD sourceRect, int targetWidth, int targetHeight, Core.Forms.FormRenderState? forms, CancellationToken cancellationToken, WorkPriority priority = WorkPriority.Visible) =>
        RenderTile(page, sourceRect, targetWidth, targetHeight, forms, TileRenderMode.Display, cancellationToken, priority);

    /// <summary>Renders a tile for the print preview (see <see cref="TileRenderMode"/>).</summary>
    public PixelBuffer RenderTile(PageRef page, RectD sourceRect, int targetWidth, int targetHeight, Core.Forms.FormRenderState? forms, TileRenderMode mode, CancellationToken cancellationToken, WorkPriority priority = WorkPriority.Visible) =>
        Get(page.SourceId).Document.RenderTile(page.SourcePageIndex, page.Rotation, sourceRect, targetWidth, targetHeight, forms, mode, priority, cancellationToken);

    public PdfSource Get(int sourceId) =>
        _sources.TryGetValue(sourceId, out var s) ? s : throw new ObjectDisposedException($"source {sourceId}");

    public bool Contains(int sourceId) => _sources.ContainsKey(sourceId);

    /// <summary>All pages of a source in their order, unrotated.</summary>
    public IReadOnlyList<PageRef> PagesOf(int sourceId)
    {
        var doc = Get(sourceId).Document;
        return Enumerable.Range(0, doc.PageCount).Select(i => new PageRef(sourceId, i)).ToArray();
    }

    /// <summary>Removes and closes a source (off the calling thread: closing needs the PDFium lock).</summary>
    public void Remove(int sourceId)
    {
        if (_sources.TryRemove(sourceId, out var source))
        {
            BackgroundTasks.Run(source.Document.Dispose, "close source document");
        }
    }

    public SizeD GetPageSize(PageRef page) => Get(page.SourceId).Document.GetPageSize(page.SourcePageIndex, page.Rotation);

    /// <summary>Without form values, for the OCR, which reads a page in bands: behind everything the view needs.</summary>
    public PixelBuffer RenderTile(PageRef page, RectD sourceRect, int targetWidth, int targetHeight, CancellationToken cancellationToken) =>
        RenderTile(page, sourceRect, targetWidth, targetHeight, null, cancellationToken, WorkPriority.Background);

    /// <summary>The laid-out text for the view; the layout runs in this process, outside every lock (decision 69).</summary>
    public PageText GetPageText(PageRef page, CancellationToken cancellationToken)
    {
        var raw = Get(page.SourceId).Document.GetRawPageText(page.SourcePageIndex, page.Rotation, keepPageOpen: true, WorkPriority.Normal, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return raw.ToPageText();
    }

    /// <summary>Links of the source page in page coordinates (the user rotation does not apply, see <see cref="IPageLinkProvider"/>).</summary>
    public IReadOnlyList<PageLink> GetPageLinks(PageRef page, CancellationToken cancellationToken) =>
        Get(page.SourceId).Document.GetPageLinks(page.SourcePageIndex, cancellationToken);

    public LinkJump? ResolveDestination(PageRef page, LinkDestination destination, CancellationToken cancellationToken) =>
        Get(page.SourceId).Document.ResolveDestination(destination, cancellationToken);

    /// <summary>The characters of a page without layout (see <see cref="PdfiumDocument.GetRawPageText"/>), for the search index.</summary>
    public RawPageText GetRawPageText(PageRef page, CancellationToken cancellationToken, bool keepPageOpen = true) =>
        Get(page.SourceId).Document.GetRawPageText(page.SourcePageIndex, page.Rotation, keepPageOpen, WorkPriority.Background, cancellationToken);

    /// <summary>
    /// Raised when a source page's Highlight/Ink annotations were read from its file (worker or UI thread, under the
    /// PDFium lock: handlers only post work, see <see cref="PdfiumDocument.AnnotationsImported"/>).
    /// </summary>
    public event Action<PageRef>? AnnotationsImported;

    public PageAnnotations? TryGetImported(PageRef page) =>
        _sources.TryGetValue(page.SourceId, out var s) ? s.Document.TryGetImportedAnnotations(page.SourcePageIndex) : null;

    public PageAnnotations GetImported(PageRef page) => Get(page.SourceId).Document.GetImportedAnnotations(page.SourcePageIndex);

    /// <summary>Like <see cref="GetImported"/>, in the background and page by page (<see cref="ISourceDocument.ReadAnnotations"/>).</summary>
    public PageAnnotations ReadAnnotations(PageRef page, CancellationToken cancellationToken) => Get(page.SourceId).Document.ReadAnnotations(page.SourcePageIndex, cancellationToken);

    /// <summary>Closes the pages every source keeps open for rendering (document not shown); off the UI thread (PDFium lock).</summary>
    public void ReleaseOpenPages()
    {
        foreach (var source in _sources.Values)
        {
            source.Document.ReleaseOpenPages();
        }
    }

    /// <summary>Closes all sources. Waits for running renders (PDFium lock); call off the UI thread if possible.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var id in _sources.Keys.ToList())
        {
            if (_sources.TryRemove(id, out var source))
            {
                source.Document.Dispose();
            }
        }

        AppLog.Info(LogCategory.General, "sources: all source documents closed");
    }
}
