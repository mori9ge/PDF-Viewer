using System.IO;
using PdfViewer.Pdfium;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Headless timing of the search (phase J3.1, decision 68): <c>PdfViewer.exe --searchbench file.pdf outDir [query]</c>.
/// Runs <see cref="SearchBenchmark"/> with the app's text provider (<see cref="Ocr.OcrTextProvider"/>: scanned pages with an
/// OCR text layer are recognized again, as in the viewer) and writes <c>searchbench.txt</c> to <c>outDir</c>.
/// </summary>
internal static class SearchBench
{
    public static int Run(string pdfPath, string outDir, string? query)
    {
        Directory.CreateDirectory(outDir);
        using var report = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        SearchBenchmark.Run(pdfPath, string.IsNullOrWhiteSpace(query) ? "die" : query, report, sources => new Ocr.OcrTextProvider(sources), indexExtractor: IndexExtractor);
        File.WriteAllText(Path.Combine(outDir, "searchbench.txt"), report.ToString());
        return 0;
    }

    /// <summary>The index extraction of the app (DocumentSession.ExtractSearchText): scans with a text layer get OCR.</summary>
    private static Func<Core.Documents.PageRef, CancellationToken, Core.Search.SearchablePageText> IndexExtractor(PdfiumSources sources)
    {
        var ocr = new Ocr.OcrTextProvider(sources);
        return (page, ct) =>
        {
            var raw = sources.GetRawPageText(page, ct, keepPageOpen: false);
            return Ocr.OcrTextProvider.NeedsOcr(raw.IsScanWithTextLayer)
                ? Core.Search.SearchablePageText.Build(page.SourcePageIndex, ocr.Recognize(page, raw.ToPageText(), ct))
                : raw.ToSearchText(page.SourcePageIndex);
        };
    }
}
