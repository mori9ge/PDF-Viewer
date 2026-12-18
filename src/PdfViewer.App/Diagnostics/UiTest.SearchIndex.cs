using System.Diagnostics;
using System.IO;
using PdfViewer.App.Settings;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Search;
using PdfViewer.Pdfium;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Search index (phase J3, decisions 69-72): the index is built in the background after opening (time to complete), a
/// search while it is being built shows hits at once ("27+", progress line) and ends with the same hits as on the complete
/// index, scrolling while indexing keeps frames short and pauses the index, the index survives rotating and moving pages,
/// a tab closed while indexing leaves nothing behind, the inactive tab pauses, and the index on disk (in a folder of the
/// test, the setting changed in memory only) fills the index at once when the file is opened again.
/// </summary>
internal sealed partial class UiTest
{
    private static readonly int[] IndexRotatedPages = { 0, 1 };
    private static readonly int[] IndexMovedPage = { 0 };

    private async Task SearchIndexScenarioAsync()
    {
        var dir = Path.GetDirectoryName(_firstPdf!)!;
        var big = Path.Combine(dir, "search-large-synthetic.pdf");
        if (!File.Exists(big))
        {
            big = _firstPdf!;
        }

        var query = big.EndsWith("synthetic.pdf", StringComparison.OrdinalIgnoreCase) ? "Prüfung" : "Testdokument";
        var search = _window.SearchForTest;
        _window.CloseSearchForTest();

        // 1. Index in the background after opening.
        var sw = Stopwatch.StartNew();
        await _window.OpenFileForTestAsync(big);
        var opened = sw.Elapsed.TotalMilliseconds;
        var session = Session;
        var started = await WaitUntilAsync(() => session.Indexer.IsStarted, 10_000);
        var startedAt = sw.Elapsed.TotalMilliseconds;
        await WaitUntilAsync(() => session.IndexElapsed is not null, 120_000);
        Log(Inv($"search index: {Path.GetFileName(big)} opened after {opened:F0} ms, index started {started} after {startedAt:F0} ms (first tile {session.Perf.TimeToFirstTile?.TotalMilliseconds:F0} ms), {session.Indexer.Indexed} / {session.Indexer.Total} pages in {session.IndexElapsed?.TotalMilliseconds:F0} ms with {session.Indexer.Workers} workers, {session.SearchIndex.EstimatedBytes / 1048576.0:F1} MB, page texts loaded {session.TextCache.LoadCount}"));

        sw.Restart();
        await _window.SearchForTestAsync(query);
        var complete = (Hits: Canvas.SearchHitCount, Ms: sw.Elapsed.TotalMilliseconds);
        Log(Inv($"search on the complete index: \"{query}\" {complete.Hits} hits in {complete.Ms:F0} ms (debounce skipped), counter \"{_window.SearchCounterForTest}\", current hit on page {search.Results?.Current?.Page + 1}"));
        await WaitIdleAsync();
        CaptureWindow("84-search-index-complete");

        // 2. Search right after opening, while the index is being built.
        _window.CloseSearchForTest();
        await _window.OpenFileForTestAsync(big);
        sw.Restart();
        _window.OpenSearchForTest();
        _window.SearchInputForTest.Text = query;
        search.SearchNow();
        double firstHit = -1;
        string counterWhileIndexing = string.Empty, progressLine = string.Empty;
        while (search.IsRunning && sw.ElapsedMilliseconds < 120_000)
        {
            if (firstHit < 0 && Canvas.SearchHitCount > 0)
            {
                firstHit = sw.Elapsed.TotalMilliseconds;
                counterWhileIndexing = _window.SearchCounterForTest;
                progressLine = _window.SearchIndexStatusForTest;
                CaptureWindow("85-search-while-indexing");
            }

            await Task.Delay(5);
        }

        Log(Inv($"search while indexing: first hit after {firstHit:F0} ms, counter then \"{counterWhileIndexing}\", progress \"{progressLine}\", complete after {sw.ElapsedMilliseconds} ms with {Canvas.SearchHitCount} hits (complete index: {complete.Hits}), counter \"{_window.SearchCounterForTest}\", progress line now \"{_window.SearchIndexStatusForTest}\""));

        // 3. Scrolling while indexing: frames stay short, the index waits.
        _window.CloseSearchForTest();
        await _window.OpenFileForTestAsync(big);
        session = Session;
        await WaitUntilAsync(() => session.Indexer.IsStarted, 10_000);
        session.Perf.ResetMaxFrame();
        var before = session.Indexer.Indexed;
        for (var i = 0; i < 60; i++)
        {
            Canvas.SetVerticalOffset(Canvas.VerticalOffset + 300);
            await Task.Delay(16);
        }

        var during = session.Indexer.Indexed - before;
        await WaitUntilAsync(() => session.IndexElapsed is not null, 120_000);
        Log(Inv($"scrolling while indexing: max OnRender {session.Perf.MaxFrameMilliseconds:F2} ms, {during} pages indexed during 60 scroll steps (~1 s), index complete after {session.IndexElapsed?.TotalMilliseconds:F0} ms"));

        // 4. Rotate and move pages: the index (per source page) stays, the hits follow the pages.
        var hitsBefore = await CountHitsAsync(query);
        Canvas.GoToPage(0);
        Thumbnails.Selection.Set(Canvas.PageCount, IndexRotatedPages, 0);
        MainWindow.RotateRightCommand.Execute(null, Canvas);
        session.Model.Move(IndexMovedPage, 5);
        var textLoads = session.TextCache.LoadCount;
        var hitsAfter = await CountHitsAsync(query);
        Log($"search index after rotating and moving pages: hits {hitsBefore} -> {hitsAfter}, index pages {session.SearchIndex.Count}, page texts loaded for the search {session.TextCache.LoadCount - textLoads}");
        while (session.Model.CanUndo)
        {
            session.Model.Undo();
        }

        // 5. Close the tab while indexing: no document, no index entries, no worker left behind.
        _window.CloseSearchForTest();
        await _window.OpenFileForTestAsync(big);
        var closing = Session;
        await WaitUntilAsync(() => closing.Indexer.Indexed > 5, 10_000);
        _window.DiscardAllTabsForTest();
        await Task.Delay(500);
        Log($"close while indexing: session disposed {closing.IsDisposed}, index pages {closing.SearchIndex.Count}, open PDFium documents {PdfiumDocument.LiveCount}");

        // 6. Two large documents: the visible one is indexed, the other one waits.
        await _window.OpenFilesHereAsync(new[] { big, _firstPdf! }.Distinct().ToArray());
        await WaitIdleAsync();
        var tabs = _window.TabsManager;
        if (tabs.Count == 2)
        {
            tabs.ActivateAt(0);
            await WaitIdleAsync();
            var other = tabs.Tabs[1].Session;
            Log($"two documents: active indexer paused {Session.Indexer.IsPaused}, inactive indexer paused {other?.Indexer.IsPaused} ({other?.Indexer.Indexed} / {other?.Indexer.Total})");
        }

        // 7. Index on disk (in a folder of the test; the setting only in memory).
        var folder = Path.Combine(Path.GetTempPath(), "PdfViewer-uitest-index");
        var previousFolder = DocumentSession.IndexStoreFolder;
        var previousSetting = SettingsService.Current.CacheSearchIndex;
        try
        {
            DocumentSession.IndexStoreFolder = folder;
            SettingsService.Current.CacheSearchIndex = true;
            await _window.OpenFileForTestAsync(big);
            var first = Session;
            await WaitUntilAsync(() => first.IndexElapsed is not null, 120_000);
            await WaitUntilAsync(() => new SearchIndexStore(folder).FileCount > 0, 10_000);
            sw.Restart();
            await _window.OpenFileForTestAsync(big);
            var second = Session;
            await WaitUntilAsync(() => second.Indexer.IsComplete && second.Indexer.Total > 0, 30_000);
            Log(Inv($"index on disk: {new SearchIndexStore(folder).FileCount} file(s), reopened and complete after {sw.ElapsedMilliseconds} ms, page texts extracted for the index {second.TextCache.LoadCount}"));
        }
        finally
        {
            SettingsService.Current.CacheSearchIndex = previousSetting;
            DocumentSession.IndexStoreFolder = previousFolder;
            new SearchIndexStore(folder).Clear();
        }

        _window.CloseSearchForTest();
    }

    private async Task<int> CountHitsAsync(string query)
    {
        await _window.SearchForTestAsync(query);
        await SearchIdleAsync();
        return Canvas.SearchHitCount;
    }

    /// <summary>Polls until the condition holds or the time is up; returns whether it held.</summary>
    private static async Task<bool> WaitUntilAsync(Func<bool> condition, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > timeoutMs)
            {
                return false;
            }

            await Task.Delay(10);
        }

        return true;
    }
}
