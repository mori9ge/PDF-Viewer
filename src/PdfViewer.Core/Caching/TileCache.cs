using PdfViewer.Core.Documents;
using PdfViewer.Core.Rendering;

namespace PdfViewer.Core.Caching;

/// <summary>
/// LRU cache for rendered tiles. Generic over the bitmap type so Core does not depend on WPF
/// (the app stores frozen BitmapSources, tests store byte arrays).
/// </summary>
public sealed class TileCache<TBitmap> : LruCache<TileKey, TBitmap>
{
    public const long DefaultMaxBytes = 384L * 1024 * 1024;

    public TileCache(long maxBytes = DefaultMaxBytes, Action<TileKey, TBitmap>? onEvicted = null)
        : base(maxBytes, onEvicted)
    {
    }

    /// <summary>Removes all tiles of a source page (e.g. when its source document is closed).</summary>
    public int RemovePage(PageRef page) => RemoveWhere(k => k.Page == page);

    /// <summary>Removes all tiles of a source document.</summary>
    public int RemoveSource(int sourceId) => RemoveWhere(k => k.Page.SourceId == sourceId);
}
