using System.Globalization;
using PdfViewer.Core.Caching;
using PdfViewer.Core.Text;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Runtime options, read from environment variables (all optional):
/// <list type="bullet">
/// <item><c>PDFVIEWER_TILE_CACHE_MB</c>: tile cache budget in MB (default 384, 32..4096).</item>
/// <item><c>PDFVIEWER_TEXT_CACHE_PAGES</c>: cached page texts (default 500, 10..100000).</item>
/// <item><c>PDFVIEWER_RENDER_THREADS</c>: parallel render workers (default 2, 1..8).</item>
/// <item><c>PDFVIEWER_THUMB_CACHE_MB</c>: thumbnail cache budget in MB (default 64, 8..1024).</item>
/// <item><c>PDFVIEWER_INDEX_WORKERS</c>: pages the search index lays out at the same time (default
/// <see cref="Pdfium.SearchBenchmark.DefaultIndexWorkers"/>, 1..8; decision 71).</item>
/// </list>
/// </summary>
public sealed record ViewerOptions(long TileCacheBytes, int TextCachePages, int RenderThreads, long ThumbnailCacheBytes, int IndexWorkers = 1)
{
    public static ViewerOptions Default { get; } = new(
        TileCache<object>.DefaultMaxBytes,
        PageTextCache.DefaultMaxPages,
        DocumentSession.DefaultRenderConcurrency,
        ThumbnailCache<object>.DefaultMaxBytes,
        Pdfium.SearchBenchmark.DefaultIndexWorkers);

    public static ViewerOptions FromEnvironment() => new(
        Read("PDFVIEWER_TILE_CACHE_MB", Default.TileCacheBytes / (1024 * 1024), 32, 4096) * 1024 * 1024,
        (int)Read("PDFVIEWER_TEXT_CACHE_PAGES", Default.TextCachePages, 10, 100_000),
        (int)Read("PDFVIEWER_RENDER_THREADS", Default.RenderThreads, 1, 8),
        Read("PDFVIEWER_THUMB_CACHE_MB", Default.ThumbnailCacheBytes / (1024 * 1024), 8, 1024) * 1024 * 1024,
        (int)Read("PDFVIEWER_INDEX_WORKERS", Default.IndexWorkers, 1, 8));

    private static long Read(string name, long fallback, long min, long max) =>
        long.TryParse(Environment.GetEnvironmentVariable(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? Math.Clamp(value, min, max)
            : fallback;
}
