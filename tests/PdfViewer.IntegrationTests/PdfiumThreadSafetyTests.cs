using System.IO;
using PdfViewer.Pdfium;
using Xunit.Abstractions;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Phase J3.4 (decision 71): may the search index call PDFium from several threads? <see cref="PdfiumStress"/> runs
/// threads with their own document instances from one memory buffer, text extraction and rendering mixed, and compares
/// every result with a single-threaded reference.
/// <list type="bullet">
/// <item>With every call under <see cref="PdfiumLibrary.Sync"/> (what the app does) the results must be exact.</item>
/// <item>Without the lock PDFium is not safe (measured: crashes of the process and wrong results, decision 71); that run
/// would take the test host down, so it only runs on request (<c>PDFVIEWER_PDFIUM_STRESS=1</c>) and only reports.</item>
/// </list>
/// </summary>
[Collection(TimingTestGroup.Name)]
public sealed class PdfiumThreadSafetyTests(ITestOutputHelper output)
{
    [Fact]
    public void Serialized_calls_from_many_threads_with_own_documents_match_the_reference()
    {
        var path = SearchSamples.TryFind("sample-500.pdf") ?? SearchSamples.Generated();
        PdfiumLibrary.EnsureInitialized();

        var result = PdfiumStress.Run(path, threads: Math.Max(4, Environment.ProcessorCount), rounds: 1, maxPages: 120, render: true, serialize: PdfiumLibrary.Sync);

        output.WriteLine($"{Path.GetFileName(path)}: {result.Threads} threads, {result.Operations} operations, {result.Mismatches} mismatches, {result.Failures} failures, {result.Elapsed.TotalSeconds:F1} s");
        Assert.Equal(0, result.Failures);
        Assert.Equal(0, result.Mismatches);
        Assert.Equal(result.Threads * result.Pages, result.Operations);
    }

    [OnRequestFact("PDFVIEWER_PDFIUM_STRESS", "PDFium ohne Sperre, kann den Testprozess beenden (Entscheidung 71)", "1")]
    public void Unsynchronized_calls_only_on_request()
    {
        var path = SearchSamples.TryFind("sample-500.pdf") ?? SearchSamples.Generated();
        PdfiumLibrary.EnsureInitialized();
        lock (PdfiumLibrary.Sync)
        {
            // Nothing else of this process may use PDFium meanwhile.
            var result = PdfiumStress.Run(path, threads: Math.Max(4, Environment.ProcessorCount), rounds: 2, render: true, serialize: null);
            output.WriteLine($"without lock: {result.Threads} threads, {result.Operations} operations, {result.Mismatches} mismatches, {result.Failures} failures");
            foreach (var sample in result.Samples)
            {
                output.WriteLine("  " + sample);
            }
        }
    }
}
