using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using PdfViewer.App.Documents;
using PdfViewer.App.Printing;
using PdfViewer.App.Tabs;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.IO;
using PdfViewer.Core.Sandbox;
using PdfViewer.Core.Security;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;
using Xunit.Abstractions;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Writing through a worker of its own (decisions 171, 172): the files are the same as those PDFium writes in this process, this
/// process never parses a file of the user, and whatever happens to the worker, the original file and the document stay as they were.
/// </summary>
[Collection(SandboxTestGroup.Name)]
public sealed partial class SandboxWritingTests(ITestOutputHelper report) : IDisposable
{
    private static readonly int[] First = { 0 };
    private readonly string _folder = Directory.CreateTempSubdirectory("PdfViewer-sandbox-write-").FullName;

    public void Dispose()
    {
        SandboxedAssembly.StartedForTests = null;
        WorkerConnection.TimeLimitForTests = null;
        WorkerLauncher.AdjustForTests = null;
        Directory.Delete(_folder, recursive: true);
    }

    private string Write(string name, byte[] data)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, data);
        return path;
    }

    private static DocumentSession Open(string path, string? password = null) => SessionFactory.Create(path, password, TestConsent.NoQuestions()).Session!;

    /// <summary>The same document read and written by PDFium in this process: the way before.</summary>
    private static DocumentSession OpenDirectly(string path, string? password = null)
    {
        var sources = new PdfiumSources();
        return new DocumentSession(sources, sources.Add(PdfiumDocument.Open(path, password), Path.GetFileName(path), path));
    }

    private static async Task<DocumentSession> OpenTextAsync(string path)
    {
        var session = Open(path);
        await session.WhenFormModelsLoadedAsync();
        session.Model.Rotate(First, 90);
        return session;
    }

    private static async Task WaitAsync(Func<bool> done)
    {
        for (var i = 0; i < 1200 && !done(); i++)
        {
            await Task.Delay(25);
        }

        Assert.True(done());
    }

    /// <summary>Two files show the same: size, pixels, characters, links, fields and annotations of every page.</summary>
    private static void AssertSameFile(string expected, string actual, string? password = null)
    {
        using var a = PdfiumDocument.Open(expected, password);
        using var b = PdfiumDocument.Open(actual, password);
        Assert.Equal((a.PageCount, a.FormKind, a.IsEncrypted), (b.PageCount, b.FormKind, b.IsEncrypted));
        for (var i = 0; i < a.PageCount; i++)
        {
            Assert.Equal(a.GetPageSize(i), b.GetPageSize(i));
            SandboxedDocumentTests.AssertTile(a, b, i, 0, null);
            Assert.Equal(a.GetPageText(i, CancellationToken.None).Text, b.GetPageText(i, CancellationToken.None).Text);
            Assert.Equal(a.GetPageLinks(i, CancellationToken.None).Select(l => (l.Kind, l.Target, l.Destination)), b.GetPageLinks(i, CancellationToken.None).Select(l => (l.Kind, l.Target, l.Destination)));
            Assert.Equal(Describe(a.GetImportedAnnotations(i)), Describe(b.GetImportedAnnotations(i)));
        }

        Assert.Equal(Fields(a), Fields(b));
        Assert.Equal(a.ReadOutline(0, CancellationToken.None).Count, b.ReadOutline(0, CancellationToken.None).Count);

        static List<string> Fields(PdfiumDocument document) =>
            document.ReadFormModel(0, CancellationToken.None).Fields.Select(f => $"{f.Name}|{f.Type}|{f.FileValue.Text}|{string.Join(',', f.FileValue.Selected)}|{f.Widgets.Count}").ToList();

        static List<string> Describe(PageAnnotations annotations) => annotations.Items.Select(x => x switch
        {
            HighlightAnnotation h => $"{h.Color} {string.Join(' ', h.Quads)}",
            InkAnnotation ink => $"{ink.Color} {ink.Width} {ink.Opacity} {ink.IsSmooth} {string.Join(' ', ink.Strokes.SelectMany(s => s))}",
            TextBoxAnnotation box => $"{box.Color} {box.Rect} {box.Text} {box.Alignment} {box.Rotation} {box.Content.SerializeRuns()}",
            ForeignComment comment => $"{comment.Comment} {string.Join(' ', comment.Quads)}",
            _ => throw new InvalidOperationException(),
        }).ToList();
    }

    // ---------------------------------------------------------------- the same files

    /// <summary>Every way a list of pages is written: whole file, form kept, form flattened, parts, several sources, a password.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Files_written_by_the_worker_are_the_same_as_before()
    {
        var text = Write("text.pdf", PdfiumSourcesTests.CreateTextPdf("Haupt", pages: 5));
        var form = Write("form.pdf", FormPdf.CreateForm());
        var links = Write("links.pdf", LinkPdf.Create());
        var toc = Write("toc.pdf", TocPdf.Create());
        var secret = Write("geheim.pdf", PasswordOpenTests.Encrypt(LinkPdf.Create(), PasswordOpenTests.Method.Aes256, "öffnen", "besitzer"));
        var image = Write("bild.png", OversizedFiles.Png(40, 30));
        var number = 0;
        await CompareAsync(text, null, false, Annotate);
        await CompareAsync(toc, null, false, m => m.Move(new[] { 3 }, 0));
        await CompareAsync(form, null, false, Fill);
        await CompareAsync(form, null, true, Fill);
        await CompareAsync(links, null, false, m => m.Delete(new[] { 1 }));
        await CompareAsync(links, "besitzer", false, m => m.Rotate(First, 180), secret);
        await CompareAsync(text, null, false, m => { Annotate(m); m.Move(new[] { 6 }, 1); m.Rotate(new[] { 1, 2 }, 270); m.Delete(new[] { 4 }); }, null, form, links, image);
        await CompareAsync(form, null, false, m => { Fill(m); m.Delete(First); }, null, links);

        async Task CompareAsync(string path, string? password, bool flatten, Action<PageListModel> edit, string? instead = null, params string[] inserted)
        {
            using var direct = OpenDirectly(instead ?? path, password);
            using var sandboxed = Open(instead ?? path, password);
            var results = new List<string>();
            foreach (var session in new[] { direct, sandboxed })
            {
                foreach (var file in inserted)
                {
                    ISourceDocument document = session == direct && file != image
                        ? PdfiumDocument.Open(file)
                        : Assert.Single(SourceLoader.Load(new[] { file }, _ => TestConsent.NoQuestions()).Loaded).Document;
                    session.Model.Insert(session.Sources.PagesOf(session.Sources.Add(document, Path.GetFileName(file), file).Id), session.PageCount);
                }

                await session.WhenFormModelsLoadedAsync();
                edit(session.Model);
                var target = Path.Combine(_folder, $"aus-{number++}.pdf");
                var loads = PdfiumPasswords.LoadCount;
                using (var stream = File.Create(target))
                {
                    var plan = new PdfiumAssembler(session.Sources).Assemble(session.Model.Pages, session.ExportOptions(flatten), stream, null, CancellationToken.None);
                    Assert.Equal(flatten, plan.Mode == FormSaveMode.Flatten && inserted.Length == 0);
                }

                Assert.True(session == direct || PdfiumPasswords.LoadCount == loads, "a file of the user was opened in this process");
                results.Add(target);
            }

            AssertSameFile(results[0], results[1]);
        }

        static void Annotate(PageListModel model) => model.AddAnnotations(new (PageRef, Annotation)[]
        {
            (model.Pages[1], new HighlightAnnotation(AnnotationIds.Next(), AnnotationPalette.DefaultHighlight, new[] { Quad.FromRect(new RectD(60, 60, 200, 20)) })),
            (model.Pages[1], new InkAnnotation(AnnotationIds.Next(), AnnotationPalette.DefaultPen, 3, new IReadOnlyList<PointD>[] { new[] { new PointD(100, 200), new PointD(150, 260), new PointD(220, 210) } }, 0.5)),
            (model.Pages[2], new TextBoxAnnotation(AnnotationIds.Next(), new AnnotationColor(200, 0, 0), new RectD(100, 300, 180, 60), "Grüße an alle", 14)
                .WithContent(StyledText.Create("Grüße an alle", new[] { new TextRun(5, new TextStyle(14, TextBoxFont.HelveticaBold, new AnnotationColor(200, 0, 0))), new TextRun(8, new TextStyle(20, TextBoxFont.Helvetica, new AnnotationColor(0, 0, 200))) }, default))),
        });

        static void Fill(PageListModel model)
        {
            var source = model.Pages[0].SourceId;
            Assert.True(model.SetFormValue(source, "name", FormValue.OfText("Größe & Übung")));
            Assert.True(model.SetFormValue(source, "agree", FormValue.OfChecked(0)));
            Assert.True(model.SetFormValue(source, "langs", FormValue.OfSelection(new[] { 0, 2 })));
        }
    }

    /// <summary>All ways of the app: save, extract, drag, protect, print.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task No_way_of_writing_opens_a_file_of_the_user_in_this_process()
    {
        var path = Write("text.pdf", PdfiumSourcesTests.CreateTextPdf("Seite", pages: 3));
        using var session = await OpenTextAsync(path);
        var (loads, workers) = (PdfiumPasswords.LoadCount, SandboxedDocument.WorkerCount);
        await DocumentSaver.SaveAsync(session, path, false, null, CancellationToken.None);
        var folder = new AppTempFolder(Path.Combine(_folder, "temp"));
        var dragged = DragExport.Create(session.Sources, session.Model.Pages.Take(2).ToList(), First, "Text.pdf", folder);
        using (var print = new PdfiumAssembler(session.Sources).PreparePrint(session.Model.Pages, PrintAssembly.OptionsFor(session, true), null, CancellationToken.None))
        {
            Assert.True(print.RecordPage(0, new PrintTarget(1240, 1754, 0, 0, 1240, 1754, 0, 0, 1240, 1754, 0), true)!.Length > 1000);
        }

        var secret = Path.Combine(_folder, "geheim.pdf");
        await DocumentSaver.SaveAsync(session, secret, false, null, CancellationToken.None, OutputSecurity.For(ProtectionVerdict.SaveProtected, "neu"));
        Assert.True(session.Protection.IsProtected);
        await DocumentSaver.SaveAsync(session, path, false, null, CancellationToken.None, OutputSecurity.For(ProtectionVerdict.AskUnprotected));
        Assert.False(session.Protection.IsProtected);
        Assert.Equal(loads, PdfiumPasswords.LoadCount);
        await WaitAsync(() => SandboxedDocument.WorkerCount == workers); // only the one that shows the document

        using var two = PdfiumDocument.Open(dragged);
        Assert.Equal(2, two.PageCount);
        Assert.Equal(PdfOpenError.PasswordRequired, PdfiumDocument.TryOpen(secret).Error!.Error);
    }

    // ---------------------------------------------------------------- failures

    [RequiresTheory(TestRequirement.Sandbox)]
    [InlineData("before", WorkerFailure.Crashed)]
    [InlineData("in the middle", WorkerFailure.Crashed)]
    [InlineData("other bytes", WorkerFailure.InvalidResponse)]
    [InlineData("wrong progress", WorkerFailure.InvalidResponse)]
    [InlineData("hangs", WorkerFailure.TimedOut)]
    public async Task A_lost_worker_changes_nothing_and_saving_can_be_repeated(string what, WorkerFailure expected)
    {
        var path = Write("text.pdf", PdfiumSourcesTests.CreateTextPdf("Wichtig", pages: 60));
        var original = File.ReadAllBytes(path);
        using var session = await OpenTextAsync(path);
        var (workers, memory) = (SandboxedDocument.WorkerCount, SharedMemory.LiveCount);
        SandboxedAssembly.StartedForTests = worker =>
        {
            var take = worker.OutputReceived!;
            switch (what)
            {
                case "before":
                    worker.Process.Kill();
                    break;
                case "hangs":
                    WorkerConnection.TimeLimitForTests = TimeSpan.FromSeconds(1.5);
                    _ = NtSuspendProcess(worker.Process.Handle);
                    break;
                default:
                    worker.OutputReceived = frame =>
                    {
                        if (what == "in the middle" && frame.Kind == WorkerMessage.Output)
                        {
                            worker.Process.Kill();
                        }

                        return take(what switch
                        {
                            "other bytes" when frame.Kind == WorkerMessage.Output => frame with { Payload = "MZ und so weiter"u8.ToArray() },
                            "wrong progress" when frame.Kind == WorkerMessage.Progress => frame with { Payload = new byte[] { 255, 255, 255, 255 } },
                            _ => frame,
                        });
                    };
                    break;
            }
        };

        var error = await Assert.ThrowsAsync<WritingFailedException>(() => DocumentSaver.SaveAsync(session, path, false, null, CancellationToken.None));
        Assert.Equal(expected, error.Failure);
        Assert.Equal(WorkerFailureText.WriteFailed(expected), error.Message);
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.Equal(new[] { path }, Directory.GetFiles(_folder)); // nothing half-written stays behind
        Assert.True(session is { IsDirty: true, HasLostWorker: false, Unavailable: null }); // the tab goes on with its own worker
        Assert.True(session.Model.CanUndo);
        await WaitAsync(() => SandboxedDocument.WorkerCount == workers && SharedMemory.LiveCount <= memory);

        SandboxedAssembly.StartedForTests = null;
        WorkerConnection.TimeLimitForTests = null;
        await DocumentSaver.SaveAsync(session, path, false, null, CancellationToken.None);
        Assert.False(session.IsDirty);
        using var saved = PdfiumDocument.Open(path);
        Assert.Equal((60, 90), (saved.PageCount, saved.GetPageRotation(0)));
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Canceling_ends_a_stuck_worker_at_once()
    {
        var path = Write("text.pdf", PdfiumSourcesTests.CreateTextPdf("Abbruch", pages: 3));
        var original = File.ReadAllBytes(path);
        using var session = await OpenTextAsync(path);
        var workers = SandboxedDocument.WorkerCount;
        using var cancel = new CancellationTokenSource();
        SandboxedAssembly.StartedForTests = worker => _ = NtSuspendProcess(worker.Process.Handle);
        var saving = DocumentSaver.SaveAsync(session, path, false, null, cancel.Token);
        await WaitAsync(() => SandboxedDocument.WorkerCount > workers);
        await Task.Delay(200);
        var sw = Stopwatch.StartNew();
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => saving.WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.True(session.IsDirty);
        await WaitAsync(() => SandboxedDocument.WorkerCount == workers);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_target_that_cannot_be_written_reports_its_own_error()
    {
        using var session = await OpenTextAsync(Write("text.pdf", PdfiumSourcesTests.CreateTextPdf("Platte", pages: 2)));
        var workers = SandboxedDocument.WorkerCount;
        using var full = new FullDisk();
        var error = Assert.Throws<IOException>(() => new PdfiumAssembler(session.Sources).Assemble(session.Model.Pages, session.ExportOptions(false), full, null, CancellationToken.None));
        Assert.Equal("voll", error.Message);
        await WaitAsync(() => SandboxedDocument.WorkerCount == workers);
    }

    private sealed class FullDisk : MemoryStream
    {
        public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("voll");

        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("voll");
    }

    /// <summary>The memory limit also holds while writing: an error with its own reason, the file and the changes stay.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_worker_out_of_memory_writes_nothing()
    {
        // Like The_memory_limit_ends_what_needs_too_much: 200.000 pages do not fit into 48 MB. Reading happened before the limit.
        var path = Path.Combine(_folder, "viele-seiten.pdf");
        OversizedFiles.WritePdfWithPages(path, 200_000);
        var original = File.ReadAllBytes(path);
        using var session = SessionFactory.Create(path, null, TestConsent.Recording(new List<string>(), answer: true)).Session!;
        await session.WhenFormModelsLoadedAsync();
        session.Model.Rotate(First, 90);
        var workers = SandboxedDocument.WorkerCount;
        WorkerLauncher.AdjustForTests = info => info with { MemoryLimit = 48L << 20 };
        var error = await Assert.ThrowsAsync<WritingFailedException>(() => DocumentSaver.SaveAsync(session, path, false, null, CancellationToken.None));
        Assert.Equal(WorkerFailure.OutOfMemory, error.Failure);
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.True(session.IsDirty);
        await WaitAsync(() => SandboxedDocument.WorkerCount == workers);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_worker_that_does_not_start_writes_nothing_and_nothing_else_does()
    {
        var path = Write("text.pdf", PdfiumSourcesTests.CreateTextPdf("Start", pages: 2));
        var original = File.ReadAllBytes(path);
        using var session = await OpenTextAsync(path);
        var loads = PdfiumPasswords.LoadCount;
        WorkerLauncher.AdjustForTests = info => info with { ExePath = Path.Combine(_folder, "fehlt.exe") };
        try
        {
            var error = await Assert.ThrowsAsync<WritingFailedException>(() => DocumentSaver.SaveAsync(session, path, false, null, CancellationToken.None));
            Assert.Equal(WorkerFailure.StartFailed, error.Failure);
        }
        finally
        {
            WorkerLauncher.AdjustForTests = null;
        }

        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.Equal(loads, PdfiumPasswords.LoadCount);
        Assert.True(session.IsDirty);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void A_written_file_is_checked_before_it_counts()
    {
        var path = Write("text.pdf", PdfiumSourcesTests.CreateTextPdf("Prüfung", pages: 2));
        SandboxedDocument.OpenWritten(path, null, 2).Dispose();
        Assert.Throws<InvalidOperationException>(() => SandboxedDocument.OpenWritten(path, null, 3));
        Assert.Throws<InvalidOperationException>(() => SandboxedDocument.OpenWritten(path, "geheim", 2)); // not encrypted at all
        var secret = Write("geheim.pdf", DocumentSaver.Protect(Rewritten(path), "geheim", CancellationToken.None));
        SandboxedDocument.OpenWritten(secret, "geheim", 2).Dispose();
        Assert.Throws<InvalidOperationException>(() => SandboxedDocument.OpenWritten(secret, "anders", 2));
        Assert.Throws<InvalidOperationException>(() => SandboxedDocument.OpenWritten(secret, null, 2));
        Assert.Throws<InvalidOperationException>(() => SandboxedDocument.OpenWritten(Write("kaputt.pdf", "%PDF-1.7 %%EOF"u8.ToArray()), null, 2));

        static byte[] Rewritten(string file)
        {
            using var session = OpenDirectly(file);
            using var stream = new MemoryStream();
            new PdfiumAssembler(session.Sources).Assemble(session.Model.Pages, stream, null, CancellationToken.None);
            return stream.ToArray();
        }
    }

    // ---------------------------------------------------------------- damaged and malicious files

    /// <summary>Opening, showing, saving, extracting and inserting them ends in a file or an error with a message, never in anything else.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Damaged_and_malicious_files_never_harm_the_app()
    {
        var (workers, loads) = (SandboxedDocument.WorkerCount, 0);
        var good = Write("gut.pdf", PdfiumSourcesTests.CreateTextPdf("Gut", pages: 2));
        var opened = 0;
        WorkerLauncher.AdjustForTests = info => info with { MemoryLimit = 384L << 20 }; // cyclic-form.pdf filled whatever it got before PDFium 8244 (decision 193)
        foreach (var file in SampleScript.Hostile())
        {
            loads = PdfiumPasswords.LoadCount;
            var name = Path.GetFileName(file);
            var (session, failed) = SessionFactory.Create(file, null, TestConsent.Recording(new List<string>(), answer: true));
            var sw = Stopwatch.StartNew();
            if (session is null)
            {
                Assert.True(failed is not null, name);
                report.WriteLine($"{name}: not opened: {failed}");
                continue;
            }

            opened++;
            using (session)
            {
                await session.WhenFormModelsLoadedAsync();
                foreach (var page in session.Model.Pages.Take(3))
                {
                    Record.Exception(() => session.Sources.GetPageText(page, CancellationToken.None));
                }

                session.Model.Rotate(First, 90);
                var target = Path.Combine(_folder, "aus-" + name);
                report.WriteLine($"{name}: {session.PageCount} pages, read after {sw.ElapsedMilliseconds} ms, worker {session.Unavailable?.ToString() ?? "fine"}, failures {((SandboxedDocument)session.FileDocument!).FailureCount}");
                var error = await Record.ExceptionAsync(() => DocumentSaver.SaveAsync(session, target, false, null, CancellationToken.None));
                report.WriteLine($"  saved after {sw.ElapsedMilliseconds} ms: {error?.Message ?? "ok"}");
                Assert.Null((error as WritingFailedException)?.Failure); // refused at most, the worker survives every one of them
                Assert.True(error is null ? File.Exists(target) : error is IOException or InvalidOperationException && !File.Exists(target), $"{name}: {error}");

                using var host = Open(good);
                var loaded = SourceLoader.Load(new[] { file }, _ => TestConsent.Recording(new List<string>(), answer: true)).Loaded;
                foreach (var source in loaded)
                {
                    host.Model.Insert(host.Sources.PagesOf(host.Sources.Add(source.Document, source.Name, source.Path).Id), 1);
                }

                await host.WhenFormModelsLoadedAsync();
                target = Path.Combine(_folder, "in-" + name);
                error = await Record.ExceptionAsync(() => DocumentSaver.SaveAsync(host, target, false, null, CancellationToken.None));
                report.WriteLine($"  inserted ({loaded.Count}) and saved after {sw.ElapsedMilliseconds} ms: {error?.Message ?? "ok"}");
                Assert.True(error is null ? File.Exists(target) : error is IOException or InvalidOperationException && !File.Exists(target), $"{name} inserted: {error}");
            }

            Assert.Equal(loads, PdfiumPasswords.LoadCount);
        }

        Assert.True(opened >= 4, $"only {opened} of the files open at all");
        await WaitAsync(() => SandboxedDocument.WorkerCount == workers);
    }

    // ---------------------------------------------------------------- resources

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Fifty_saves_leave_no_processes_handles_or_memory()
    {
        using var session = await OpenTextAsync(Write("form.pdf", FormPdf.CreateForm()));

        // Counted before the first save: afterwards the replaced document may still be closing in the background.
        var expected = Count();
        for (var i = 0; i < 5; i++)
        {
            await SaveAsync(); // warm
        }

        report.WriteLine($"expected {expected}, right after a save {Count()}");
        await WaitAsync(() => Count() == expected);
        var before = Measure();
        for (var i = 0; i < 50; i++)
        {
            await SaveAsync();
        }

        report.WriteLine($"after 50 more {Count()}");
        await WaitAsync(() => Count() == expected);
        var after = Measure();
        report.WriteLine($"{before} -> {after}");
        Assert.True(after.Handles - before.Handles < 40, $"handles {before.Handles} -> {after.Handles}");
        Assert.True(after.Bytes - before.Bytes < 40L << 20, $"private memory {before.Bytes >> 20} -> {after.Bytes >> 20} MB");

        async Task SaveAsync()
        {
            await session.WhenFormModelsLoadedAsync();
            session.Model.Rotate(First, 90);
            await DocumentSaver.SaveAsync(session, session.FilePath, false, null, CancellationToken.None);
        }

        static (int Workers, int Memory, int Documents) Count() => (SandboxedDocument.WorkerCount, SharedMemory.LiveCount, OpenDocuments.Count);

        static (int Handles, long Bytes) Measure()
        {
            for (var i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            using var self = Process.GetCurrentProcess();
            return (self.HandleCount, self.PrivateMemorySize64);
        }
    }

    // ---------------------------------------------------------------- the rule in the source code

    /// <summary>
    /// The app may use PDFium in its own process only for pages it made from images and for the built-in font of the text boxes. It never
    /// draws with PDFium on a device context and never plays a metafile.
    /// </summary>
    [Fact]
    public void The_app_opens_documents_with_PDFium_only_where_it_is_allowed()
    {
        var app = Path.Combine(SampleScript.RepositoryRoot, "src", "PdfViewer.App");
        var uses = Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(@"\obj\", StringComparison.Ordinal) && !f.Contains(@"\bin\", StringComparison.Ordinal) && !f.Contains(@"\Diagnostics\", StringComparison.Ordinal))
            .SelectMany(f => File.ReadLines(f).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)).Select(l => (File: Path.GetFileName(f), Line: l.Trim())))
            .ToList();
        Assert.Contains("ImageImporter.ConvertToPdf(", Assert.Single(uses, u => u.Line.Contains("PdfiumDocument.", StringComparison.Ordinal) && !u.Line.Contains("SandboxedDocument.", StringComparison.Ordinal)).Line, StringComparison.Ordinal);
        Assert.DoesNotContain(uses, u => u.Line.Contains("PrintDocument.Open", StringComparison.Ordinal) || u.Line.Contains("FPDF_", StringComparison.Ordinal) || u.Line.Contains("EnhMetaFile", StringComparison.Ordinal));
        Assert.DoesNotContain(uses, u => u.Line.Contains("PageAssembly", StringComparison.Ordinal) || u.Line.Contains("PdfiumPasswords", StringComparison.Ordinal) || u.Line.Contains("NativeMethods.FPDF", StringComparison.Ordinal));
    }

    [LibraryImport("ntdll")]
    private static partial int NtSuspendProcess(SafeProcessHandle process);
}
