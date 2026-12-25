using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using PdfViewer.App.Tabs;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Sandbox;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Losing a PDF worker (decision 168): killed from outside like in the Task Manager, stuck, closed while busy. The app goes on, the
/// document comes back once by itself and then with "Neu laden", and nothing stays behind.
/// </summary>
[Collection(SandboxTestGroup.Name)]
public sealed partial class SandboxLifecycleTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("PdfViewer-sandbox-life-").FullName;

    public void Dispose()
    {
        WorkerConnection.TimeLimitForTests = null;
        Directory.Delete(_folder, recursive: true);
    }

    private string Write(string name, byte[] data)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, data);
        return path;
    }

    private static byte[] Tile(ISourceDocument document, FormRenderState? forms = null, WorkPriority priority = WorkPriority.Visible, CancellationToken ct = default)
    {
        using var tile = document.RenderTile(0, 0, new RectD(0, 0, 300, 300), 256, 256, forms, TileRenderMode.Display, priority, ct);
        return SandboxedDocumentTests.Pixels(tile);
    }

    private static async Task KillWorkerAsync(SandboxedDocument document)
    {
        await WaitAsync(() => document.WorkerProcessId is not null);
        using var process = Process.GetProcessById(document.WorkerProcessId!.Value);
        var failures = document.FailureCount;
        process.Kill();
        await process.WaitForExitAsync();
        await WaitAsync(() => document.FailureCount > failures);
    }

    private static async Task WaitAsync(Func<bool> done)
    {
        for (var i = 0; i < 1200 && !done(); i++)
        {
            await Task.Delay(25);
        }

        Assert.True(done());
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_killed_worker_is_replaced_once_and_then_on_request()
    {
        using var document = SandboxedDocument.Open(Write("a.pdf", FormPdf.CreateForm()));
        var forms = new FormRenderState(1, FormFieldValueStore.Empty.Set(1, "name", FormValue.OfText("ungespeichert")), false);
        document.ReadFormModel(1, CancellationToken.None);
        var before = Tile(document, forms);
        Assert.NotEqual(before, Tile(document, new FormRenderState(1, FormFieldValueStore.Empty, false)));
        var states = new List<WorkerFailure?>();
        document.AvailabilityChanged += d =>
        {
            lock (states)
            {
                states.Add(d.Unavailable);
            }
        };

        var first = document.WorkerProcessId;
        await KillWorkerAsync(document);
        Assert.Equal(before, Tile(document, forms)); // the edited value is there again, in a new process
        Assert.NotEqual(first, document.WorkerProcessId);
        Assert.Equal((1, null), (document.FailureCount, document.Unavailable));
        Assert.Empty(states);

        await KillWorkerAsync(document);
        await WaitAsync(() => document.Unavailable is not null);
        Assert.Equal(WorkerFailure.Crashed, document.Unavailable);
        Assert.Throws<DocumentUnavailableException>(() => Tile(document, forms));
        Assert.Null(document.WorkerProcessId);

        // Background work (the search index) waits instead of failing.
        using var cancel = new CancellationTokenSource();
        var index = Task.Run(() => ((ISourceDocument)document).GetRawPageText(0, 0, false, WorkPriority.Background, cancel.Token));
        await Task.Delay(200);
        Assert.False(index.IsCompleted);

        Assert.True(await document.ReloadAsync());
        Assert.Equal(before, Tile(document, forms));
        Assert.NotEmpty((await index.WaitAsync(TimeSpan.FromSeconds(30))).Text);
        Assert.Equal(new WorkerFailure?[] { WorkerFailure.Crashed, null }, states);

        // After "Neu laden" it is replaced once by itself again.
        await KillWorkerAsync(document);
        Assert.Equal(before, Tile(document, forms));
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_stuck_worker_is_ended_after_the_time_limit()
    {
        using var document = SandboxedDocument.Open(Write("a.pdf", PdfiumSourcesTests.CreateTextPdf("Hänger")));
        Tile(document);
        WorkerConnection.TimeLimitForTests = TimeSpan.FromSeconds(1.5);
        for (var i = 0; i < 2; i++)
        {
            await WaitAsync(() => document.WorkerProcessId is not null);
            using var process = Process.GetProcessById(document.WorkerProcessId!.Value);
            Assert.Equal(0, NtSuspendProcess(process.SafeHandle));
            var sw = Stopwatch.StartNew();
            if (i == 0)
            {
                Tile(document); // the successor answers
            }
            else
            {
                Assert.Equal(WorkerFailure.TimedOut, Assert.Throws<DocumentUnavailableException>(() => Tile(document)).Failure);
            }

            Assert.InRange(sw.Elapsed.TotalSeconds, 1, 20);
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10)); // the stuck process does not stay behind
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task An_edit_waits_only_a_moment_for_a_stuck_worker()
    {
        using var document = SandboxedDocument.Open(Write("a.pdf", PdfiumSourcesTests.CreateTextPdf("Kurz", pages: 2)));
        using var process = Process.GetProcessById(document.WorkerProcessId!.Value);
        Assert.Equal(0, NtSuspendProcess(process.SafeHandle));
        var sw = Stopwatch.StartNew();
        Assert.Equal(WorkerFailure.TimedOut, Assert.Throws<DocumentUnavailableException>(() => document.GetImportedAnnotations(1)).Failure);
        Assert.InRange(sw.Elapsed.TotalSeconds, 1, 10);
        Assert.Equal(0, NtResumeProcess(process.SafeHandle));
        await WaitAsync(() => document.TryGetImportedAnnotations(1) is not null || document.GetImportedAnnotations(1) is not null);
        Assert.Equal(0, document.FailureCount); // it was only slow
    }

    /// <summary>Closing at any moment of a worker's end: whatever thread is just looking at the process, the app goes on.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Closing_a_document_while_its_worker_dies_is_harmless()
    {
        var path = Write("a.pdf", PdfiumSourcesTests.CreateTextPdf("Wettlauf"));
        var workers = SandboxedDocument.WorkerCount;
        for (var i = 0; i < 12; i++)
        {
            var document = SandboxedDocument.Open(path);
            using var process = Process.GetProcessById(document.WorkerProcessId!.Value);
            var kill = Task.Run(process.Kill);
            var tile = Task.Run(() => Tile(document));
            await Task.Delay(i * 2);
            document.Dispose();
            await kill;
            await Task.WhenAny(tile, Task.Delay(10_000));
            Assert.True(tile.IsCompleted);
            _ = tile.Exception; // finished, closed or lost: all fine
        }

        await WaitAsync(() => SandboxedDocument.WorkerCount == workers);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_canceled_request_returns_at_once_and_its_buffer_comes_back()
    {
        using var document = SandboxedDocument.Open(Write("a.pdf", PdfiumSourcesTests.CreateTextPdf("Abbruch")));
        var expected = Tile(document);
        var memory = SharedMemory.LiveCount;
        using var process = Process.GetProcessById(document.WorkerProcessId!.Value);
        Assert.Equal(0, NtSuspendProcess(process.SafeHandle)); // nothing is answered meanwhile
        using var cancel = new CancellationTokenSource();
        var tiles = Enumerable.Range(0, 3).Select(_ => Task.Run(() => Tile(document, ct: cancel.Token))).ToArray();
        await Task.Delay(200);
        var sw = Stopwatch.StartNew();
        await cancel.CancelAsync();
        foreach (var tile in tiles)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tile.WaitAsync(TimeSpan.FromSeconds(10)));
        }

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));
        Assert.Equal(0, NtResumeProcess(process.SafeHandle));
        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(expected, Tile(document));
        }

        await WaitAsync(() => SharedMemory.LiveCount <= memory + 3); // at most the buffers that are kept for the next tiles
        Assert.Equal(0, document.FailureCount);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Closing_a_document_ends_its_worker_also_while_it_works()
    {
        var workers = SandboxedDocument.WorkerCount;
        var document = SandboxedDocument.Open(Write("a.pdf", PdfiumSourcesTests.CreateTextPdf("Schließen")));
        using var process = Process.GetProcessById(document.WorkerProcessId!.Value);
        Assert.Equal(0, NtSuspendProcess(process.SafeHandle));
        var tile = Task.Run(() => Tile(document));
        await Task.Delay(100);
        document.Dispose();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => tile.WaitAsync(TimeSpan.FromSeconds(10)));
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        await WaitAsync(() => SandboxedDocument.WorkerCount == workers);
        Assert.Throws<ObjectDisposedException>(() => Tile(document));
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_lost_worker_changes_nothing_in_the_session_and_nothing_in_other_tabs()
    {
        using var broken = Open("a.pdf", "Erstes");
        using var other = Open("b.pdf", "Zweites");
        broken.Model.Rotate(new[] { 0 }, 90);
        broken.Model.AddAnnotations(new (PageRef, Annotation)[] { (broken.Model.Pages[0], new HighlightAnnotation(AnnotationIds.Next(), AnnotationPalette.DefaultHighlight, new[] { Quad.FromRect(new RectD(10, 10, 50, 10)) })) });
        var document = Assert.IsType<SandboxedDocument>(broken.FileDocument);
        await KillWorkerAsync(document);
        await KillWorkerAsync(document);
        await WaitAsync(() => broken.Unavailable is not null);

        Assert.True(broken is { IsDirty: true, HasLostWorker: true });
        Assert.Equal((2, 90), (broken.PageCount, broken.Model.Pages[0].Rotation));
        Assert.Single(broken.Model.GetAnnotations(broken.Model.Pages[0]).Items);

        // Page 2 was never loaded: editing it is refused instead of losing what the file may hold there.
        Assert.False(broken.Model.AddAnnotations(new (PageRef, Annotation)[] { (broken.Model.Pages[1], new InkAnnotation(AnnotationIds.Next(), AnnotationPalette.DefaultPen, 1, new IReadOnlyList<PointD>[] { new[] { new PointD(1, 1), new PointD(2, 2) } })) }));

        Assert.True(other is { Unavailable: null, HasLostWorker: false });
        Assert.Contains("Zweites", other.Sources.GetPageText(other.Model.Pages[0], CancellationToken.None).Text, StringComparison.Ordinal);

        Assert.True(await broken.ReloadAsync());
        Assert.Null(broken.Unavailable);
        Assert.Contains("Erstes", broken.Sources.GetPageText(broken.Model.Pages[1], CancellationToken.None).Text, StringComparison.Ordinal);
        Assert.True(broken.Model.Undo() && broken.Model.Undo());
        Assert.False(broken.IsDirty);

        DocumentSession Open(string name, string text)
        {
            var session = SessionFactory.Create(Write(name, PdfiumSourcesTests.CreateTextPdf(text, pages: 2)), null, TestConsent.NoQuestions()).Session!;
            session.Sources.GetPageText(session.Model.Pages[0], CancellationToken.None);
            return session;
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Fifty_documents_opened_and_closed_leave_no_processes_handles_or_memory()
    {
        var path = Write("a.pdf", FormPdf.CreateForm());
        for (var i = 0; i < 5; i++)
        {
            await OpenAndCloseAsync(path); // code and pools are warm
        }

        var (processes, workers, open, memory) = (WorkerProcesses(), SandboxedDocument.WorkerCount, OpenDocuments.Count, SharedMemory.LiveCount);
        var (handles, bytes) = Measure();
        for (var i = 0; i < 50; i++)
        {
            await OpenAndCloseAsync(path);
        }

        await WaitAsync(() => SandboxedDocument.WorkerCount == workers);
        await WaitAsync(() => WorkerProcesses() <= processes);
        Assert.Equal((open, memory), (OpenDocuments.Count, SharedMemory.LiveCount));
        var after = Measure();
        Assert.True(after.Handles - handles < 40, $"handles {handles} -> {after.Handles}"); // less than one per document
        Assert.True(after.Bytes - bytes < 40L << 20, $"private memory {bytes >> 20} -> {after.Bytes >> 20} MB");

        static int WorkerProcesses()
        {
            var all = Process.GetProcessesByName("PdfViewer.Worker");
            foreach (var p in all)
            {
                p.Dispose();
            }

            return all.Length;
        }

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

    private static async Task OpenAndCloseAsync(string path)
    {
        using var session = SessionFactory.Create(path, null, TestConsent.NoQuestions()).Session!;
        await session.WhenFormModelsLoadedAsync();
        Tile(session.FileDocument!);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_prepared_worker_belongs_to_the_first_document_and_none_runs_ahead()
    {
        var workers = SandboxedDocument.WorkerCount;
        WorkerPool.Prepare();
        WorkerPool.Prepare(); // once
        await WaitAsync(() => SandboxedDocument.WorkerCount == workers + 1);
        var path = Write("a.pdf", PdfiumSourcesTests.CreateTextPdf("Vorbereitet"));
        using (SandboxedDocument.Open(path))
        {
            Assert.Equal(workers + 1, SandboxedDocument.WorkerCount);
            using var second = SandboxedDocument.Open(path);
            Assert.Equal(workers + 2, SandboxedDocument.WorkerCount);
        }

        await WaitAsync(() => SandboxedDocument.WorkerCount == workers);
    }

    [LibraryImport("ntdll")]
    private static partial int NtSuspendProcess(SafeProcessHandle process);

    [LibraryImport("ntdll")]
    private static partial int NtResumeProcess(SafeProcessHandle process);
}
