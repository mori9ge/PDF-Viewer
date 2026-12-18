using System.Windows.Media.Imaging;
using PdfViewer.Core.Caching;
using PdfViewer.Core.Scheduling;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Text;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Resources shared by all open documents of the process (decision 59): one tile cache, one thumbnail cache and one
/// page text store, each with ONE limit for all tabs and windows. Keys contain the source id, which
/// <see cref="Pdfium.PdfiumSources"/> assigns uniquely per process, so documents never see each other's entries; a
/// closed document removes its sources' entries. The schedulers stay per document (their jobs are cheap tasks, not
/// threads): the active document's view requests, an inactive document's jobs are canceled.
/// </summary>
public sealed class ViewerResources
{
    private static readonly Lazy<ViewerResources> SharedInstance = new(() => new ViewerResources(ViewerOptions.FromEnvironment()));

    public ViewerResources(ViewerOptions options)
    {
        Options = options;
        Tiles = new TileCache<BitmapSource>(options.TileCacheBytes);
        Thumbnails = new ThumbnailCache<BitmapSource>(options.ThumbnailCacheBytes);
        Texts = PageTextCache.CreateStore(options.TextCachePages);
    }

    /// <summary>The process-wide instance (limits from the environment, read once).</summary>
    public static ViewerResources Shared => SharedInstance.Value;

    public ViewerOptions Options { get; }

    public TileCache<BitmapSource> Tiles { get; }

    public ThumbnailCache<BitmapSource> Thumbnails { get; }

    public LruCache<PageRef, PageText> Texts { get; }

    /// <summary>
    /// Background work below the view (the search index builders of all documents) waits here: tile rendering of any
    /// document and scrolling or zooming go first (decision 70).
    /// </summary>
    public RenderPriorityGate RenderGate { get; } = new(TimeProvider.System);

    /// <summary>Drops every cached tile, thumbnail and text of a source (its document was closed or replaced).</summary>
    public void RemoveSource(int sourceId)
    {
        Tiles.RemoveSource(sourceId);
        Thumbnails.RemoveWhere(k => k.Page.SourceId == sourceId);
        Texts.RemoveWhere(p => p.SourceId == sourceId);
    }

    /// <summary>Whether any cache still holds an entry of the source (tests: closed documents leave nothing behind).</summary>
    public bool ContainsSource(int sourceId) =>
        Tiles.GetKeysByRecency().Any(k => k.Page.SourceId == sourceId)
        || Thumbnails.GetKeysByRecency().Any(k => k.Page.SourceId == sourceId)
        || Texts.GetKeysByRecency().Any(p => p.SourceId == sourceId);
}
