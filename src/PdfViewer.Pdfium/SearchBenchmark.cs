using System.Diagnostics;
using System.Globalization;
using System.IO;
using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Search;
using PdfViewer.Core.Text;

namespace PdfViewer.Pdfium;

/// <summary>
/// Measurements of the search on a real file (phase J3.1, decision 68), without UI: used by
/// <c>PdfViewer.exe --searchbench file.pdf [query]</c>, by the integration tests and on the development machine.
/// <list type="number">
/// <item>Every page's text extraction step by step (<see cref="PdfiumDocument.ProfilePageText"/>).</item>
/// <item>The first search as the app ran it before the index: page texts through a <see cref="PageTextCache"/> with the
/// app's shared store (<see cref="PageTextCache.DefaultMaxPages"/> pages) into <see cref="SearchService"/>; then the same
/// search again (texts cached).</item>
/// <item>The same first search while two threads render tiles (the view scrolling): contention for the PDFium lock.</item>
/// <item>The text store holding fewer pages than the document (other tabs fill the shared store): what the LRU drops is
/// loaded again by the next search.</item>
/// </list>
/// </summary>
public static class SearchBenchmark
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>
    /// Runs all measurements and writes a report; <paramref name="textProvider"/> (old path) defaults to the plain PDF text,
    /// <paramref name="indexExtractor"/> (index) to <see cref="PlainExtractor"/>. The app passes both with OCR for scans.
    /// </summary>
    public static void Run(
        string pdfPath,
        string query,
        TextWriter report,
        Func<PdfiumSources, IPageTextProvider>? textProvider = null,
        int maxPages = int.MaxValue,
        Func<PdfiumSources, Func<PageRef, CancellationToken, SearchablePageText>>? indexExtractor = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        report.WriteLine(string.Create(Inv, $"file: {pdfPath}"));
        report.WriteLine(string.Create(Inv, $"query: \"{query}\", processors: {Environment.ProcessorCount}, 64-bit: {Environment.Is64BitProcess}"));

        using (var document = PdfiumDocument.Open(pdfPath))
        {
            ProfilePhases(document, Math.Min(document.PageCount, maxPages), report);
        }

        var old = OldSearch(pdfPath, query, report, textProvider, renderMeanwhile: false, storePages: PageTextCache.DefaultMaxPages);
        OldSearch(pdfPath, query, report, textProvider, renderMeanwhile: true, storePages: PageTextCache.DefaultMaxPages);
        OldSearch(pdfPath, query, report, textProvider, renderMeanwhile: false, storePages: 100);
        foreach (var workers in WorkerCounts())
        {
            var indexed = IndexSearch(pdfPath, query, report, workers, renderMeanwhile: false, indexExtractor);
            report.WriteLine(string.Create(Inv, $"  hits identical to the old search: {(indexed.Hits.SequenceEqual(old.HitList) ? "yes" : "NO")}"));
        }

        IndexSearch(pdfPath, query, report, WorkerCounts().Max(), renderMeanwhile: true, indexExtractor);
        StoredIndex(pdfPath, query, report, indexExtractor);
    }

    /// <summary>The index extraction without OCR: raw characters, layout for the search (decision 69).</summary>
    public static Func<PageRef, CancellationToken, SearchablePageText> PlainExtractor(PdfiumSources sources) =>
        (page, ct) => sources.GetRawPageText(page, ct, keepPageOpen: false).ToSearchText(page.SourcePageIndex);

    /// <summary>
    /// The index on disk (decision 72): the complete index is written to a temporary folder and read back into an empty
    /// index, then searched; the folder is deleted afterwards.
    /// </summary>
    public static void StoredIndex(string pdfPath, string query, TextWriter report, Func<PdfiumSources, Func<PageRef, CancellationToken, SearchablePageText>>? indexExtractor = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        var folder = Path.Combine(Path.GetTempPath(), "PdfViewer-searchbench-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var sources = new PdfiumSources();
            var source = sources.Add(PdfiumDocument.Open(pdfPath), Path.GetFileName(pdfPath), pdfPath);
            var pages = sources.PagesOf(source.Id);
            var index = new SearchIndex();
            using (var builder = new SearchIndexBuilder(index, (indexExtractor ?? PlainExtractor)(sources), DefaultIndexWorkers))
            {
                builder.SetPages(pages);
                builder.Start();
                builder.WhenCompleteAsync().GetAwaiter().GetResult();
            }

            var store = new SearchIndexStore(folder);
            var (size, time) = SearchIndexStore.Identify(pdfPath) ?? (0, DateTime.UtcNow);
            var byPage = pages.ToDictionary(p => p.SourcePageIndex, p => index.TryGet(p, out var t) ? t : SearchablePageText.Empty(p.SourcePageIndex));
            var sw = Stopwatch.StartNew();
            store.Save(pdfPath, size, time, byPage);
            var save = sw.Elapsed.TotalMilliseconds;
            var bytes = new DirectoryInfo(folder).GetFiles().Sum(f => f.Length);
            sw.Restart();
            var loaded = store.TryLoad(pdfPath, size, time) ?? new Dictionary<int, SearchablePageText>();
            var reloaded = new SearchIndex();
            foreach (var (page, text) in loaded)
            {
                reloaded.Add(new PageRef(source.Id, page), text);
            }

            var load = sw.Elapsed.TotalMilliseconds;
            var (_, search, hits) = TimeSearch(new IndexSearchSource(pages, reloaded), query);
            report.WriteLine(string.Create(Inv,
                $"index on disk: saved in {save:F0} ms ({bytes / 1024.0 / 1024.0:F1} MB), loaded into an empty index in {load:F0} ms ({loaded.Count} pages), search {search:F0} ms, {hits.Count} hits"));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>1 and, on machines with enough cores, the default parallel worker count (decision 71).</summary>
    public static IReadOnlyList<int> WorkerCounts() => DefaultIndexWorkers > 1 ? new[] { 1, DefaultIndexWorkers } : new[] { 1 };

    /// <summary>Index workers of the app: half the processors, at most 4 (decision 71).</summary>
    public static int DefaultIndexWorkers => Math.Clamp(Environment.ProcessorCount / 2, 1, 4);

    /// <summary>
    /// The new path (decisions 69-71): the index is built in the background with <paramref name="workers"/> workers from
    /// the raw characters (PDFium part under the lock, layout outside it), then the search runs on the index.
    /// </summary>
    public static (double IndexMs, double SearchMs, IReadOnlyList<SearchHit> Hits) IndexSearch(
        string pdfPath, string query, TextWriter report, int workers, bool renderMeanwhile, Func<PdfiumSources, Func<PageRef, CancellationToken, SearchablePageText>>? indexExtractor = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        using var sources = new PdfiumSources();
        var source = sources.Add(PdfiumDocument.Open(pdfPath), Path.GetFileName(pdfPath), pdfPath);
        var pages = sources.PagesOf(source.Id);
        var index = new SearchIndex();
        using var stopRendering = new CancellationTokenSource();
        var renderers = renderMeanwhile
            ? Enumerable.Range(0, 2).Select(worker => Task.Run(() => RenderLoop(sources, pages, worker, stopRendering.Token))).ToArray()
            : Array.Empty<Task<RenderStats>>();

        var sw = Stopwatch.StartNew();
        using (var builder = new SearchIndexBuilder(index, (indexExtractor ?? PlainExtractor)(sources), workers))
        {
            builder.SetPages(pages);
            builder.Start();
            builder.WhenCompleteAsync().GetAwaiter().GetResult();
        }

        var indexMs = sw.Elapsed.TotalMilliseconds;
        stopRendering.Cancel();
        var tiles = renderers.Length > 0 ? Task.WhenAll(renderers).GetAwaiter().GetResult() : Array.Empty<RenderStats>();
        var (_, search, hits) = TimeSearch(new IndexSearchSource(pages, index), query);
        report.WriteLine(string.Create(Inv,
            $"index ({workers} worker{(workers == 1 ? string.Empty : "s")}{(renderMeanwhile ? ", while rendering" : string.Empty)}): {pages.Count} pages in {indexMs:F0} ms " +
            $"({indexMs / Math.Max(1, pages.Count):F2} ms per page), {index.EstimatedBytes / 1024.0 / 1024.0:F1} MB; search in the index {search:F0} ms, {hits.Count} hits" +
            $"{Describe(tiles)}"));
        return (indexMs, search, hits);
    }

    /// <summary>Step-by-step timing of every page (sum, average, maximum per step).</summary>
    public static IReadOnlyList<PageTextProfile> ProfilePhases(PdfiumDocument document, int pages, TextWriter report)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(report);
        var profiles = new List<PageTextProfile>(pages);
        var store = PageTextCache.CreateStore();
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < pages; i++)
        {
            profiles.Add(document.ProfilePageText(i, store));
        }

        report.WriteLine(string.Create(Inv, $"phases: {pages} pages in {sw.Elapsed.TotalMilliseconds:F0} ms, {profiles.Sum(p => p.Chars)} chars ({profiles.Average(p => (double)p.Chars):F0} per page)"));
        report.WriteLine("step                         sum ms    avg ms    max ms   share");
        var total = profiles.Sum(p => p.Total);
        void Row(string name, Func<PageTextProfile, double> value, bool inTotal = true)
        {
            var sum = profiles.Sum(value);
            var share = inTotal && total > 0 ? (sum / total).ToString("P1", Inv) : "-";
            report.WriteLine(string.Create(Inv, $"{name,-26} {sum,8:F1} {sum / Math.Max(1, pages),9:F2} {profiles.Max(value),9:F2} {share,7}"));
        }

        Row("load page", p => p.LoadPage);
        Row("load text page", p => p.LoadTextPage);
        Row("count chars", p => p.CountChars);
        Row("unicode + generated", p => p.UnicodeAndGenerated);
        Row("char boxes", p => p.Boxes);
        Row("angle + font size", p => p.AngleAndFontSize);
        Row("scan check", p => p.ScanCheck);
        Row("layout (PageText)", p => p.Layout);
        Row("search text", p => p.SearchText);
        Row("cache insert", p => p.CacheInsert);
        Row("total", p => p.Total);
        Row("bulk text (one call)", p => p.BulkText, inTotal: false);
        var calls = profiles.Sum(p => p.InteropCalls);
        report.WriteLine(string.Create(Inv, $"interop: {calls} per-character calls, {profiles.Sum(p => p.PerCharacter) * 1_000_000 / Math.Max(1, calls):F0} ns per call"));
        return profiles;
    }

    /// <summary>The first search before the index (J2): page texts on demand through the text cache.</summary>
    public static (double FirstHitMs, double FirstSearchMs, double SecondSearchMs, IReadOnlyList<SearchHit> HitList, long Loads) OldSearch(
        string pdfPath, string query, TextWriter report, Func<PdfiumSources, IPageTextProvider>? textProvider, bool renderMeanwhile, int storePages)
    {
        ArgumentNullException.ThrowIfNull(report);
        using var sources = new PdfiumSources();
        var source = sources.Add(PdfiumDocument.Open(pdfPath), Path.GetFileName(pdfPath), pdfPath);
        var pages = sources.PagesOf(source.Id);
        var provider = new LockTimingProvider(textProvider?.Invoke(sources) ?? sources);
        var store = PageTextCache.CreateStore(storePages);
        using var cache = new PageTextCache(provider, store);
        var searchSource = new PageTextSearchSource(pages.Count, (page, ct) => cache.GetAsync(pages[page], ct));

        using var stopRendering = new CancellationTokenSource();
        var renderers = renderMeanwhile
            ? Enumerable.Range(0, 2).Select(worker => Task.Run(() => RenderLoop(sources, pages, worker, stopRendering.Token))).ToArray()
            : Array.Empty<Task<RenderStats>>();

        var (firstHit, first, hits) = TimeSearch(searchSource, query);
        stopRendering.Cancel();
        var tiles = renderers.Length > 0 ? Task.WhenAll(renderers).GetAwaiter().GetResult() : Array.Empty<RenderStats>();
        var loads = cache.LoadCount;
        var (_, second, _) = TimeSearch(searchSource, query);
        report.WriteLine(string.Create(Inv,
            $"old search{(renderMeanwhile ? " while rendering" : string.Empty)} (store {storePages} pages): first hit {firstHit:F0} ms, first search {first:F0} ms " +
            $"({loads} page loads, avg {cache.AverageLoadMilliseconds:F1} ms), second search {second:F0} ms ({cache.LoadCount - loads} loads again), " +
            $"{hits.Count} hits, waiting for the PDFium lock {provider.WaitMilliseconds:F0} ms (max {provider.MaxWaitMilliseconds:F1} ms per page)" +
            $"{Describe(tiles)}"));
        return (firstHit, first, second, hits, loads);
    }

    /// <summary>Runs a search to the end; the hits come back in document order (page, position), as the view lists them.</summary>
    private static (double FirstHitMs, double TotalMs, IReadOnlyList<SearchHit> Hits) TimeSearch(ISearchTextSource source, string query)
    {
        var sw = Stopwatch.StartNew();
        double firstHit = -1;
        var hits = new List<SearchHit>();
        SearchService.RunAsync(source, new SearchRequest(query, MatchCase: false), page =>
        {
            if (firstHit < 0 && page.Hits.Count > 0)
            {
                firstHit = sw.Elapsed.TotalMilliseconds;
            }

            hits.AddRange(page.Hits);
        }, CancellationToken.None).GetAwaiter().GetResult();
        var total = sw.Elapsed.TotalMilliseconds;
        hits.Sort((a, b) => a.Page != b.Page ? a.Page.CompareTo(b.Page) : a.Start.CompareTo(b.Start));
        return (firstHit, total, hits);
    }

    /// <summary>
    /// Renders 512 px tiles of the first pages at 150 % (a view scrolled fast: each of the two threads renders a tile, then
    /// converts it for about 4 ms outside the lock, as the app's workers create and freeze the bitmap), until canceled.
    /// Measures how long each tile waited for the PDFium lock (held by the text extraction meanwhile) before it could start;
    /// the lock is only probed, so the rendering itself runs exactly as in the app.
    /// </summary>
    private static RenderStats RenderLoop(PdfiumSources renderer, IReadOnlyList<PageRef> pages, int worker, CancellationToken stop)
    {
        var count = 0;
        long waitTicks = 0, maxWaitTicks = 0;
        const double scale = 1.5;
        const int tile = 512;
        while (!stop.IsCancellationRequested)
        {
            var page = pages[(count / 4 + worker) % Math.Min(pages.Count, 20)];
            var x = (count % 2) * tile / scale;
            var y = (count / 2 % 2) * tile / scale;
            var sw = Stopwatch.StartNew();
            lock (PdfiumLibrary.Sync)
            {
                var wait = sw.Elapsed.Ticks;
                waitTicks += wait;
                maxWaitTicks = Math.Max(maxWaitTicks, wait);
            }

            using (renderer.RenderTile(page, new RectD(x, y, tile / scale, tile / scale), tile, tile, CancellationToken.None))
            {
                Thread.Sleep(4); // bitmap conversion outside the lock
            }

            count++;
        }

        return new RenderStats(count, TimeSpan.FromTicks(waitTicks).TotalMilliseconds, TimeSpan.FromTicks(maxWaitTicks).TotalMilliseconds);
    }

    private readonly record struct RenderStats(int Tiles, double WaitMs, double MaxWaitMs);

    private static string Describe(RenderStats[] stats) =>
        stats.Length == 0
            ? string.Empty
            : string.Create(Inv, $", {stats.Sum(s => s.Tiles)} tiles rendered meanwhile, tiles waited for the PDFium lock avg {stats.Sum(s => s.WaitMs) / Math.Max(1, stats.Sum(s => s.Tiles)):F2} ms, max {stats.Max(s => s.MaxWaitMs):F1} ms");

    /// <summary>
    /// Measures how long a text load waits for the PDFium lock (held by tile rendering) before it can start. The lock is
    /// only probed (taken and released at once), so the provider runs exactly as in the app (OCR releases the lock between
    /// its render bands); a wait right after the probe is not counted.
    /// </summary>
    private sealed class LockTimingProvider(IPageTextProvider inner) : IPageTextProvider
    {
        private long _waitTicks;
        private long _maxWaitTicks;

        public double WaitMilliseconds => TimeSpan.FromTicks(Interlocked.Read(ref _waitTicks)).TotalMilliseconds;

        public double MaxWaitMilliseconds => TimeSpan.FromTicks(Interlocked.Read(ref _maxWaitTicks)).TotalMilliseconds;

        public PageText GetPageText(PageRef page, CancellationToken cancellationToken)
        {
            var sw = Stopwatch.StartNew();
            lock (PdfiumLibrary.Sync)
            {
                var wait = sw.Elapsed.Ticks;
                Interlocked.Add(ref _waitTicks, wait);
                if (wait > Interlocked.Read(ref _maxWaitTicks))
                {
                    Interlocked.Exchange(ref _maxWaitTicks, wait);
                }
            }

            return inner.GetPageText(page, cancellationToken);
        }
    }
}
