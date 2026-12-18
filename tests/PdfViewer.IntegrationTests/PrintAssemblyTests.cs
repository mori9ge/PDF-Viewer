using System.Diagnostics;
using System.IO;
using PdfViewer.App.Printing;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.IO;
using PdfViewer.Core.Printing;
using PdfViewer.Pdfium;
using Xunit.Abstractions;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// H5.1: the print PDF of a job. Only the requested pages, as shown (reordered, deleted, rotated), with or without
/// annotations; temp files gone after the job; assembling a small range of a 500-page document is far faster than
/// exporting all of it.
/// </summary>
[Collection(TimingTestGroup.Name)]
public sealed class PrintAssemblyTests(ITestOutputHelper output) : IDisposable
{
    private readonly AppTempFolder _temp = new(Path.Combine(Path.GetTempPath(), "PdfViewerPrintAssembly-" + Guid.NewGuid().ToString("N")));

    public void Dispose()
    {
        if (Directory.Exists(_temp.Root))
        {
            Directory.Delete(_temp.Root, recursive: true);
        }
    }

    private static PrinterCapabilities Caps { get; } =
        new("Test", true, Array.Empty<PrinterPaper>(), null, false, true, true, 99, true, true);

    private static PrintJobSettings Settings(PrintSelection selection, bool annotations = true) => new(
        "Test", null, PrintOrientation.Auto, PrintDuplex.None, true, 1, true, selection, new PrintLayoutOptions(), annotations, false, PrintQuality.Standard);

    private static string PageTextOf(PdfiumDocument doc, int page) =>
        doc.GetPageText(page, CancellationToken.None).Text;

    [Fact]
    public void Subset_of_a_reordered_document_with_deleted_and_rotated_pages()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Teil", pages: 6)), "teil.pdf", null);
        using var session = new DocumentSession(sources, s);
        Assert.True(session.Model.Delete(new[] { 1 }));          // 1, 3, 4, 5, 6
        Assert.True(session.Model.Move(new[] { 4 }, 0));         // 6, 1, 3, 4, 5
        Assert.True(session.Model.Rotate(new[] { 2 }, 90));      // page "3" turned right
        var shown = session.Model.Pages;

        // Displayed pages 3 and 1 (source pages 3 and 6), then 4 again.
        using var job = PrintJob.Create(session, Settings(new PrintSelection(PrintRangeKind.Custom, "3, 1, 4")), Caps, 0, Array.Empty<int>(), _temp);
        job.Assemble(null, CancellationToken.None);

        using var doc = PdfiumDocument.Open(job.TempPath!);
        Assert.Equal(3, doc.PageCount);
        Assert.Contains("Teil Seite 3", PageTextOf(doc, 0), StringComparison.Ordinal);
        Assert.Contains("Teil Seite 6", PageTextOf(doc, 1), StringComparison.Ordinal);
        Assert.Contains("Teil Seite 4", PageTextOf(doc, 2), StringComparison.Ordinal);
        Assert.Equal(90, doc.GetPageRotation(0));
        Assert.Equal(0, doc.GetPageRotation(1));
        Assert.Equal(new SizeD(842, 595), doc.GetPageSize(0)); // as displayed
        Assert.Equal(new[] { shown[2], shown[0], shown[3] }, job.Pages);
        Assert.Equal("teil – Seiten 1, 3-4", job.Name);
    }

    [Fact]
    public async Task Annotations_are_in_the_print_pdf_only_when_they_are_printed()
    {
        var (session, line) = await PrintPathTests.CreateAnnotatedSessionAsync();
        using (session)
        {
            foreach (var annotations in new[] { true, false })
            {
                using var job = PrintJob.Create(session, Settings(new PrintSelection(PrintRangeKind.CurrentPage), annotations), Caps, 0, Array.Empty<int>(), _temp);
                job.Assemble(null, CancellationToken.None);
                using var doc = PdfiumPrintDocument.Open(job.TempPath!);
                var (w, h) = (1240, 1754);
                using var page = doc.LoadPage(0);
                using var band = page.RenderBand(w, h, 0, 0, h, annotations ? PrintRenderOptions.Annotations : PrintRenderOptions.None, CancellationToken.None);
                var red = 0;
                var yellow = 0;
                for (var i = 0; i < w * h * 4; i += 4)
                {
                    var (b, g, r) = (band.Pixels[i], band.Pixels[i + 1], band.Pixels[i + 2]);
                    red += r > 180 && g < 110 && b < 110 ? 1 : 0;
                    yellow += r > 220 && g > 200 && b < 170 ? 1 : 0;
                }

                output.WriteLine($"annotations {annotations}: {red} red (ink), {yellow} yellow (highlight) pixels");
                if (annotations)
                {
                    Assert.True(red > 200 && yellow > 2000);
                }
                else
                {
                    Assert.Equal(0, red);
                    Assert.Equal(0, yellow);
                }
            }
        }
    }

    [Fact]
    public void Temp_files_are_gone_after_a_job_and_after_a_canceled_assembly()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Temp", pages: 3)), "temp.pdf", null);
        using var session = new DocumentSession(sources, s);

        var job = PrintJob.Create(session, Settings(new PrintSelection()), Caps, 0, Array.Empty<int>(), _temp);
        job.Assemble(null, CancellationToken.None);
        Assert.True(File.Exists(job.TempPath));
        var printDocuments = PdfiumPrintDocument.LiveCount;
        job.Dispose();
        Assert.False(Directory.Exists(job.TempFolder));
        Assert.Equal(printDocuments - 1, PdfiumPrintDocument.LiveCount); // native document closed

        using var canceled = PrintJob.Create(session, Settings(new PrintSelection()), Caps, 0, Array.Empty<int>(), _temp);
        Assert.ThrowsAny<OperationCanceledException>(() => canceled.Assemble(null, new CancellationToken(canceled: true)));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_temp.Root));
    }

    [Fact]
    public void Invalid_range_is_rejected_before_anything_is_written()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Bereich", pages: 3)), "b.pdf", null);
        using var session = new DocumentSession(sources, s);

        var error = Assert.Throws<InvalidOperationException>(() => PrintJob.Create(session, Settings(new PrintSelection(PrintRangeKind.Custom, "7")), Caps, 0, Array.Empty<int>(), _temp));

        Assert.Contains("Seite 7 gibt es nicht", error.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(_temp.Root) && Directory.EnumerateFileSystemEntries(_temp.Root).Any());
    }

    /// <remarks>Runs alone (see <see cref="TimingTestGroup"/>): parallel PDFium tests would hold the global lock and distort the measurement.</remarks>
    [Fact]
    public void A_small_range_of_500_pages_is_assembled_far_faster_than_the_whole_document()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Gross", pages: 500)), "gross.pdf", null);
        using var session = new DocumentSession(sources, s);
        var assembler = new PdfiumAssembler(sources);
        var all = session.Model.Pages;
        var range = new PrintSelection(PrintRangeKind.Custom, "100-102").Resolve(all.Count, 0, Array.Empty<int>()).ToPageRefs(all);

        // Warm up (JIT, PDFium caches), then the best of five runs each.
        using (PrintAssembly.Create(assembler, range, new AssembleOptions(), _temp, null, CancellationToken.None))
        {
        }

        long Measure(IReadOnlyList<PageRef> pages)
        {
            var best = long.MaxValue;
            for (var i = 0; i < 5; i++)
            {
                var sw = Stopwatch.StartNew();
                using (var file = PrintAssembly.Create(assembler, pages, PrintAssembly.OptionsFor(session, annotations: true), _temp, null, CancellationToken.None))
                {
                    sw.Stop();
                    Assert.True(new FileInfo(file.Path).Length > 0);
                }

                best = Math.Min(best, sw.ElapsedTicks);
            }

            return best;
        }

        var small = Measure(range);
        var full = Measure(all);
        output.WriteLine($"3 pages: {small * 1000.0 / Stopwatch.Frequency:F1} ms, 500 pages: {full * 1000.0 / Stopwatch.Frequency:F1} ms");
        Assert.True(small * 3 < full, "a small range must be assembled clearly (3x) faster than the whole document");
    }
}
