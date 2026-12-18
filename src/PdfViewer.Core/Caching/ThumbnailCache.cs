using PdfViewer.Core.Scheduling;

namespace PdfViewer.Core.Caching;

/// <summary>LRU cache for sidebar thumbnails with its own byte budget, separate from the tile cache.</summary>
public sealed class ThumbnailCache<TBitmap> : LruCache<ThumbnailKey, TBitmap>
{
    public const long DefaultMaxBytes = 64L * 1024 * 1024;

    public ThumbnailCache(long maxBytes = DefaultMaxBytes)
        : base(maxBytes)
    {
    }
}
