using System.Diagnostics;
using System.IO;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Search;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Regression comparison of the search before and after phase J3 (decision 69) on a real file, without xUnit (also runs
/// in a console host):
/// <list type="bullet">
/// <item><b>Before:</b> page texts as the former extraction built them (<see cref="PdfiumDocument.GetPageTextReference"/>:
/// one <c>FPDFText_GetUnicode</c> per character, full <see cref="PageText"/>), searched page by page in search order
/// (<see cref="PageTextSearchSource"/>).</item>
/// <item><b>After:</b> the search index built in the background from the raw characters (<see cref="SearchIndexBuilder"/>,
/// <see cref="RawPageText.ToSearchText"/>), searched with <see cref="IndexSearchSource"/>.</item>
/// </list>
/// Compared: the search text and position map of every page, and for every query the hits (page, start, end) in
/// document order. Times of both are reported.
/// </summary>
internal static class SearchRegression
{
    public sealed record Result(
        int Pages,
        int PagesWithDifferentText,
        IReadOnlyList<(string Query, int HitsBefore, int HitsAfter, bool Identical)> Queries,
        double BeforeMs,
        double IndexMs,
        double SearchAfterMs,
        IReadOnlyList<string> Samples);

    public static Result Run(string pdfPath, IReadOnlyList<string> queries, int workers)
    {
        using var sources = new PdfiumSources();
        var source = sources.Add(PdfiumDocument.Open(pdfPath), Path.GetFileName(pdfPath), pdfPath);
        var document = (PdfiumDocument)source.Document;
        var pages = sources.PagesOf(source.Id);
        var samples = new List<string>();

        // Before: the former page texts.
        var sw = Stopwatch.StartNew();
        var reference = new PageText[pages.Count];
        for (var i = 0; i < pages.Count; i++)
        {
            reference[i] = document.GetPageTextReference(i);
        }

        var beforeMs = sw.Elapsed.TotalMilliseconds;

        // After: the index in the background.
        var index = new SearchIndex();
        sw.Restart();
        using (var builder = new SearchIndexBuilder(index, SearchBenchmark.PlainExtractor(sources), workers))
        {
            builder.SetPages(pages);
            builder.Start();
            builder.WhenCompleteAsync().Wait(TimeSpan.FromMinutes(5));
        }

        var indexMs = sw.Elapsed.TotalMilliseconds;

        var different = 0;
        for (var i = 0; i < pages.Count; i++)
        {
            var before = SearchablePageText.Build(i, reference[i]);
            index.TryGet(pages[i], out var after);
            var same = before.Text == after.Text && Enumerable.Range(0, before.Text.Length).All(k => before.PositionAt(k) == after.PositionAt(k));
            if (!same)
            {
                different++;
                if (samples.Count < 5)
                {
                    samples.Add($"page {i + 1}: {before.Text.Length} vs {after.Text.Length} characters");
                }
            }
        }

        var oldSource = new PageTextSearchSource(pages.Count, (page, _) => Task.FromResult(reference[page]));
        var newSource = new IndexSearchSource(pages, index);
        var results = new List<(string, int, int, bool)>();
        double searchAfter = 0;
        foreach (var query in queries)
        {
            var before = Hits(oldSource, query);
            sw.Restart();
            var after = Hits(newSource, query);
            searchAfter += sw.Elapsed.TotalMilliseconds;
            var identical = before.SequenceEqual(after);
            results.Add((query, before.Count, after.Count, identical));
            if (!identical && samples.Count < 10)
            {
                var first = before.Zip(after).FirstOrDefault(p => p.First != p.Second);
                samples.Add($"\"{query}\": first difference {first.First} / {first.Second}");
            }
        }

        return new Result(pages.Count, different, results, beforeMs, indexMs, searchAfter / Math.Max(1, queries.Count), samples);
    }

    /// <summary>All hits of a complete search in document order (as the view lists them).</summary>
    private static List<SearchHit> Hits(ISearchTextSource source, string query)
    {
        var hits = new List<SearchHit>();
        SearchService.RunAsync(source, new SearchRequest(query, MatchCase: false, StartPage: source.PageCount / 3), r => hits.AddRange(r.Hits), CancellationToken.None)
            .Wait(TimeSpan.FromMinutes(5));
        hits.Sort((a, b) => a.Page != b.Page ? a.Page.CompareTo(b.Page) : a.Start.CompareTo(b.Start));
        return hits;
    }
}
