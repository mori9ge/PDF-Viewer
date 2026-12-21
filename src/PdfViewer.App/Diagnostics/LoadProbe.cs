using System.Diagnostics;
using System.Globalization;
using System.IO;
using PdfViewer.App.Documents;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Limits;
using PdfViewer.Pdfium;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Headless measurement of what opening a file costs (decision 107): <c>PdfViewer.exe --loadprobe file report.txt</c>.
/// Opens the file through the same paths as the app (images: <see cref="SourceLoader"/> with the import checks; PDFs:
/// <see cref="Tabs.SessionFactory.Create"/>), then renders the first page as the view would (a tile at 100 % and 400 %,
/// the page fitted to a 1000 DIP wide view, a thumbnail) and reads its text. After every step one line with the time
/// and the process memory is appended and flushed, so the last line shows where a process that dies got to.
/// Questions about large files are answered "yes" (<see cref="ResourceConsent.AnswerYes"/>), so they are measured too;
/// rejected files stay rejected.
/// </summary>
internal static class LoadProbe
{
    private const int Tile = 256;

    public static int Run(string path, string reportPath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(reportPath));
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        using var report = new StreamWriter(reportPath, append: false) { AutoFlush = true };
        var sw = Stopwatch.StartNew();
        void Step(string what)
        {
            using var process = Process.GetCurrentProcess();
            report.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{what,-28} {sw.Elapsed.TotalMilliseconds,8:F0} ms  working set {process.WorkingSet64 / 1048576,6} MB  peak {process.PeakWorkingSet64 / 1048576,6} MB  private {process.PrivateMemorySize64 / 1048576,6} MB  peak private {process.PeakPagedMemorySize64 / 1048576,6} MB"));
            sw.Restart();
        }

        report.WriteLine($"file: {Path.GetFileName(path)} ({new FileInfo(path).Length.ToString("N0", CultureInfo.InvariantCulture)} bytes)");
        PdfViewer.Pdfium.Sandbox.WorkerPool.Prepare();
        Step("start");

        PdfiumSources sources;
        PdfSource source;
        DocumentSession? session = null;
        if (InsertableFiles.Classify(path) == InsertableKind.Image)
        {
            var (loaded, errors, _) = SourceLoader.Load(new[] { path }, _ => ResourceConsent.AnswerYes());
            if (loaded.Count == 0)
            {
                Step("image rejected");
                report.WriteLine("result: " + string.Join(" | ", errors));
                return 1;
            }

            sources = new PdfiumSources();
            source = sources.Add(loaded[0].Document, loaded[0].Name, null);
            Step("image imported");
        }
        else
        {
            var opened = Tabs.SessionFactory.Create(path, null, ResourceConsent.AnswerYes());
            if (opened.Session is null)
            {
                Step("pdf rejected");
                report.WriteLine("result: " + opened.Error?.Message);
                return 1;
            }

            session = opened.Session;
            sources = session.Sources;
            source = sources.All.First();
            Step("pdf opened (session)");
        }

        try
        {
            var page = sources.PagesOf(source.Id)[0];
            var size = sources.GetPageSize(page);
            report.WriteLine(string.Create(CultureInfo.InvariantCulture, $"pages: {source.Document.PageCount}, page 1: {size.Width:G6} x {size.Height:G6} pt"));

            Render("tile 100 %", page, DocumentLayout.DipsPerPoint);
            Render("tile 400 %", page, 4 * DocumentLayout.DipsPerPoint);
            Render("page fitted to 1000 DIP", page, 1000 / size.Width);

            var thumb = ThumbnailLayout.FitImage(size, 150);
            using (sources.RenderTile(page, new RectD(0, 0, size.Width, size.Height), Math.Max(1, (int)Math.Round(thumb.Width)), Math.Max(1, (int)Math.Round(thumb.Height)), CancellationToken.None))
            {
                Step("thumbnail");
            }

            var text = sources.GetPageText(page, CancellationToken.None);
            Step($"text ({text.Length} chars)");
            report.WriteLine("result: ok");
            return 0;
        }
        finally
        {
            if (session is not null)
            {
                session.Dispose();
            }
            else
            {
                sources.Dispose();
            }

            // A session closes its documents in the background: wait for it (at most 10 s), so the line shows the
            // memory after the native handles and the file buffer are gone.
            var wait = Stopwatch.StartNew();
            while ((PdfiumDocument.LiveCount + PdfViewer.Pdfium.Sandbox.SandboxedDocument.LiveCount) > 0 && wait.Elapsed < TimeSpan.FromSeconds(10))
            {
                Thread.Sleep(20);
            }

            Step($"closed ({(PdfiumDocument.LiveCount + PdfViewer.Pdfium.Sandbox.SandboxedDocument.LiveCount)} open)");
        }

        // A tile of 256 px at the top left of the page at the given scale (pixels per point), as the view requests it.
        void Render(string what, PageRef page, double scale)
        {
            using (sources.RenderTile(page, new RectD(0, 0, Tile / scale, Tile / scale), Tile, Tile, CancellationToken.None))
            {
                Step(what);
            }
        }
    }
}
