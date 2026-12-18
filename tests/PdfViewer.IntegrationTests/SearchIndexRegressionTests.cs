using System.Globalization;
using System.IO;
using PdfViewer.Pdfium;
using Xunit.Abstractions;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Phase J3.7: the search on the index finds exactly what the search before the index found (hit count and positions,
/// <see cref="SearchRegression"/>) on <c>samples/sample-500.pdf</c>, <c>samples/search-large-synthetic.pdf</c> and the
/// other samples where they were generated, on the scan sample and the registration form (written by the sample script
/// for the test run, <see cref="SampleScript"/>), and on a textbook-like file written by the test. The times of both are written to the test log.
/// </summary>
[Collection(TimingTestGroup.Name)]
public sealed class SearchIndexRegressionTests(ITestOutputHelper output)
{
    private static readonly string[] Queries =
    {
        "Prüfung", "der", "Größe", "ung de", "Silben", "Testdokument", "Seite 1", "fi", "lorem ipsum", "e", "Maßstab", "VERTRAULICH",
    };

    [Theory]
    [SampleData("sample-500.pdf")]
    [SampleData("search-large-synthetic.pdf")]
    [SampleData("watermark.pdf")]
    [SampleData("rotated.pdf")]
    [InlineData(SampleScript.WatermarkScan)]
    [InlineData(SampleScript.RegistrationForm)]
    [InlineData("(generated)")]
    public void Hits_on_the_index_equal_the_former_search(string file)
    {
        var path = file switch
        {
            "(generated)" => SearchSamples.Generated(),
            SampleScript.WatermarkScan or SampleScript.RegistrationForm => SampleScript.Get(file), // small: written by the script here
            _ => FormDisplayTests.FindSample(file),
        };

        var result = SearchRegression.Run(path, Queries, SearchBenchmark.DefaultIndexWorkers);

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{Path.GetFileName(path)}: {result.Pages} pages, before (page texts) {result.BeforeMs:F0} ms, index {result.IndexMs:F0} ms ({SearchBenchmark.DefaultIndexWorkers} workers), search on the index {result.SearchAfterMs:F1} ms per query"));
        foreach (var (query, before, after, identical) in result.Queries)
        {
            output.WriteLine($"  \"{query}\": {before} / {after} hits, identical {identical}");
        }

        foreach (var sample in result.Samples)
        {
            output.WriteLine("  " + sample);
        }

        Assert.Equal(0, result.PagesWithDifferentText);
        Assert.All(result.Queries, q => Assert.True(q.Identical, q.Query));
        Assert.Contains(result.Queries, q => q.HitsBefore > 0);
    }

    /// <summary>The benchmark of decision 68/72 on a real file: timings in the test log, old and new search agree.</summary>
    [Fact]
    public void Benchmark_report_is_logged_and_both_searches_agree()
    {
        var path = SearchSamples.TryFind("search-large-synthetic.pdf") ?? SearchSamples.Generated();
        using var report = new StringWriter(CultureInfo.InvariantCulture);

        SearchBenchmark.Run(path, "Prüfung", report, maxPages: 200);

        output.WriteLine(report.ToString());
        Assert.Contains("old search (store 500 pages)", report.ToString(), StringComparison.Ordinal);
        Assert.Contains("index on disk:", report.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("hits identical to the old search: NO", report.ToString(), StringComparison.Ordinal);
        Assert.Contains("hits identical to the old search: yes", report.ToString(), StringComparison.Ordinal);
    }
}
