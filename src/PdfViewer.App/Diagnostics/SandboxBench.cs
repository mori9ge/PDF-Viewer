using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using PdfViewer.App.Printing;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.IO;
using PdfViewer.Core.Printing;
using PdfViewer.Core.Sandbox;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// <c>PdfViewer.exe --sandboxbench file.pdf report.txt</c> (decision 169): compares PDFium in the worker process with PDFium in
/// this process, the way before: opening until the first tile, tiles as the view renders them (two render workers, WPF
/// bitmap), page texts, saving as Ctrl+S does (decision 171), and printing up to 100 pages to
/// "Microsoft Print to PDF" (decision 177; only the worker, the way before is gone). It must run in this program and not in a test: .NET marks its programs for hardware shadow stacks,
/// the test host is not marked, and PDFium draws about 40 % slower with them.
/// </summary>
internal static class SandboxBench
{
    private const int Rounds = 15;
    private const int WarmUp = 5;

    public static int Run(string path, string reportPath)
    {
        using var report = new StreamWriter(reportPath, append: true) { AutoFlush = true };
        Open(path, sandbox: false);
        Open(path, sandbox: true); // both warm: files cached, code compiled
        var directly = Median(7, () => Open(path, sandbox: false));
        var worker = Median(7, () => Open(path, sandbox: true));
        var prepared = Median(5, () =>
        {
            WorkerPool.Prepare();
            Thread.Sleep(400);
            return Open(path, sandbox: true);
        });
        report.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(path)}: open + first tile {directly:F0} ms, worker {worker:F0} ms, prepared worker {prepared:F0} ms"));

        using var before = PdfiumDocument.Open(path);
        using var after = SandboxedDocument.Open(path);
        foreach (var size in new[] { 256, 512 })
        {
            Compare(report, $"tile {size}", () => Tiles(before, size), () => Tiles(after, size));
        }

        Compare(report, "page text", () => Texts(before), () => Texts(after));
        using var direct = new PdfiumSources();
        using var sandboxed = new PdfiumSources();
        var (a, b) = (direct.Add(PdfiumDocument.Open(path), "a", path).Id, sandboxed.Add(SandboxedDocument.Open(path), "b", path).Id);
        var target = Path.ChangeExtension(reportPath, ".saved.pdf");
        foreach (var pages in new[] { 100, int.MaxValue }.Select(n => Math.Min(n, before.PageCount)).Distinct())
        {
            Compare(report, $"save {pages} pages", () => Save(direct, a, pages, target), () => Save(sandboxed, b, pages, target));
        }

        File.Delete(target);
        Print(report, sandboxed, b, Math.Min(100, before.PageCount), target);
        return 0;
    }

    /// <summary>Writing the file and showing it again (always in a worker, also before).</summary>
    private static double Save(PdfiumSources sources, int id, int pages, string target)
    {
        var sw = Stopwatch.StartNew();
        AtomicFileWriter.Write(target, (stream, ct) => new PdfiumAssembler(sources).Assemble(sources.PagesOf(id).Take(pages).ToList(), stream, null, ct));
        using (SandboxedDocument.OpenWritten(target, null, pages))
        {
            return sw.Elapsed.TotalMilliseconds;
        }
    }

    private static void Print(StreamWriter report, PdfiumSources sources, int id, int pages, string target)
    {
        const string printer = "Microsoft Print to PDF";
        var caps = PrinterCatalog.LoadCapabilities(printer);
        if (!caps.IsValid)
        {
            report.WriteLine($"  print: {printer} not installed");
            return;
        }

        using var session = new DocumentSession(sources, sources.Get(id));
        var settings = new PrintJobSettings(
            printer, caps.DefaultPaper, PrintOrientation.Auto, PrintDuplex.None, Color: true, Copies: 1, Collate: true, new PrintSelection(PrintRangeKind.Custom, $"1-{pages}"), new PrintLayoutOptions(),
            Annotations: true, AsImage: false, PrintQuality.Standard, OutputFile: target);
        var sw = Stopwatch.StartNew();
        using var job = PrintJob.Create(session, settings, caps, 0, Array.Empty<int>());
        job.Assemble(null, CancellationToken.None);
        var assembled = sw.Elapsed.TotalMilliseconds;
        PrintJobRunner.RunAsync(job, null, CancellationToken.None).GetAwaiter().GetResult();
        report.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  print {pages} pages: put together {assembled:F0} ms, complete {sw.Elapsed.TotalMilliseconds:F0} ms"));
        File.Delete(target);
    }

    private static double Open(string path, bool sandbox)
    {
        var sw = Stopwatch.StartNew();
        using ISourceDocument document = sandbox ? SandboxedDocument.Open(path) : PdfiumDocument.Open(path);
        FrozenBitmap.From(Tile(document, 0, 0, 0, 512));
        return sw.Elapsed.TotalMilliseconds;
    }

    private static Core.Rendering.PixelBuffer Tile(ISourceDocument document, int page, int x, int y, int size) =>
        document.RenderTile(page, 0, new RectD(x * 192, y * 192, 192, 192), size, size, null, TileRenderMode.Display, WorkPriority.Visible, CancellationToken.None);

    /// <summary>Milliseconds per tile: twelve tiles of up to six pages, two workers like the view.</summary>
    private static double Tiles(ISourceDocument document, int size)
    {
        var jobs = new ConcurrentQueue<(int Page, int X, int Y)>(
            from page in Enumerable.Range(0, Math.Min(6, document.PageCount)) from y in Enumerable.Range(0, 4) from x in Enumerable.Range(0, 3) select (page, x, y));
        var count = jobs.Count;
        var sw = Stopwatch.StartNew();
        Task.WaitAll(Enumerable.Range(0, DocumentSession.DefaultRenderConcurrency).Select(_ => Task.Run(() =>
        {
            while (jobs.TryDequeue(out var job))
            {
                using var tile = Tile(document, job.Page, job.X, job.Y, size);
                FrozenBitmap.From(tile);
            }
        })).ToArray());
        return sw.Elapsed.TotalMilliseconds / count;
    }

    private static double Texts(ISourceDocument document)
    {
        var count = Math.Min(6, document.PageCount);
        var sw = Stopwatch.StartNew();
        for (var page = 0; page < count; page++)
        {
            document.GetRawPageText(page, 0, keepPageOpen: true, WorkPriority.Normal, CancellationToken.None);
        }

        return sw.Elapsed.TotalMilliseconds / count;
    }

    /// <summary>Alternating, so a busy moment hits both; medians after a warm-up.</summary>
    private static void Compare(StreamWriter report, string what, Func<double> before, Func<double> after)
    {
        var (a, b) = (new List<double>(), new List<double>());
        for (var i = 0; i < WarmUp + Rounds; i++)
        {
            var (x, y) = (before(), after());
            if (i >= WarmUp)
            {
                a.Add(x);
                b.Add(y);
            }
        }

        report.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {what}: {Middle(a):F3} ms, worker {Middle(b):F3} ms ({((Middle(b) / Middle(a)) - 1) * 100:+0;-0;0} %)"));
    }

    private static double Median(int count, Func<double> measure) => Middle(Enumerable.Range(0, count).Select(_ => measure()).ToList());

    private static double Middle(List<double> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }
}
