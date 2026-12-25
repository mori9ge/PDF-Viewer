using System.IO;
using System.Runtime.CompilerServices;
using PdfViewer.App.Documents;
using PdfViewer.App.Tabs;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Sessions;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Phase I6.1: several documents with real PDFium sessions behind a <see cref="TabManager{TSession}"/> per window.
/// Not parallel with other tests: they count the open PDFium documents of the process.
/// </summary>
[Collection(TimingTestGroup.Name)]
public sealed class MultiDocumentTests : IDisposable
{
    private static readonly AnnotationColor Yellow = AnnotationPalette.DefaultHighlight;
    private static readonly int[] FirstPage = { 0 };
    private static readonly int[] LastToFront = { 2 };
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "PdfViewerTabs-" + Guid.NewGuid().ToString("N"));
    private readonly Dialogs _dialogs = new();

    public MultiDocumentTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
            // A document closing in the background may still hold nothing but a scanner may: best effort.
        }
    }

    /// <summary>Opens like the app (in the background, from memory) and saves with the window-independent saver.</summary>
    private sealed class Factory : ITabSessionFactory<DocumentSession>
    {
        public Task<DocumentSession> OpenAsync(string path, CancellationToken cancellationToken) =>
            Task.Run(() => SessionFactory.Create(path, null, TestConsent.NoQuestions()) is { Session: { } session } ? session : throw new InvalidOperationException("open failed"), cancellationToken);

        public async Task<bool> SaveAsync(DocumentSession session)
        {
            await session.WhenFormModelsLoadedAsync();
            await DocumentSaver.SaveAsync(session, session.FilePath, flattenForms: false, null, CancellationToken.None);
            return true;
        }
    }

    private sealed class Dialogs : IDialogService
    {
        public List<string> Errors { get; } = new();

        public SaveChoice AskSaveChanges(ITabSession session) => SaveChoice.Discard;

        public SaveChoice AskSaveChanges(IReadOnlyList<ITabSession> sessions) => SaveChoice.Discard;

        public bool AskCancelRunningWork(ITabSession session) => true;

        public void ShowOpenError(string path, string message) => Errors.Add(Path.GetFileName(path) + ": " + message);
    }

    private TabManager<DocumentSession> NewWindow() => new(new Factory(), _dialogs);

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>Ten PDFs: the samples of the repository where generated (samples/New-SamplePdfs.ps1), the rest built here.</summary>
    private List<string> TenDocuments()
    {
        var files = new List<string>();
        var samples = FindSamples();
        if (samples is not null)
        {
            foreach (var sample in Directory.GetFiles(samples, "*.pdf").Where(f => !f.EndsWith("broken.pdf", StringComparison.OrdinalIgnoreCase)).Order())
            {
                var copy = Path.Combine(_dir, Path.GetFileName(sample));
                File.Copy(sample, copy);
                files.Add(copy);
            }
        }

        for (var i = files.Count; i < 10; i++)
        {
            files.Add(i % 3 == 0
                ? Write($"formular-{i}.pdf", FormPdf.CreateForm())
                : Write($"text-{i}.pdf", PdfiumSourcesTests.CreateTextPdf($"Dok{i}", pages: 2 + (i % 4))));
        }

        return files.Take(10).ToList();
    }

    private static string? FindSamples()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "samples");
            if (File.Exists(Path.Combine(candidate, "New-SamplePdfs.ps1")))
            {
                return Directory.GetFiles(candidate, "*.pdf").Length > 1 ? candidate : null;
            }
        }

        return null;
    }

    /// <summary>What a view does with a shown document: a tile and the text of the first page land in the shared caches.</summary>
    private static async Task ShowFirstPageAsync(DocumentSession session)
    {
        var page = session.PageAt(0);
        var spec = new TileGrid(25, 1).GetTile(page, 0, 0, session.PageSizes[0], session.TileRevision(page));
        session.Scheduler.Enqueue(spec.Key, spec, 0);
        await session.Text.GetAsync(0);
        await session.Scheduler.WhenIdleAsync();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(50);
        }
    }

    private static int TempEntries() =>
        Directory.Exists(Core.IO.AppTempFolder.Default.Root) ? Directory.GetFileSystemEntries(Core.IO.AppTempFolder.Default.Root).Length : 0;

    // ---------------------------------------------------------------- (1) open, switch, close ten documents

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Ten_documents_opened_switched_and_closed_leave_no_handles_cache_entries_or_temp_files()
    {
        var files = TenDocuments();
        var liveBefore = OpenDocuments.Count;
        var (nativeBefore, workersBefore) = (PdfiumDocument.NativeDocumentCount, PdfViewer.Pdfium.Sandbox.SandboxedDocument.WorkerCount);
        var tempBefore = TempEntries();
        var tabs = NewWindow();

        foreach (var file in files)
        {
            Assert.NotNull(await tabs.OpenAsync(file));
        }

        Assert.Equal(10, tabs.Count);
        Assert.Equal(liveBefore + 10, OpenDocuments.Count);
        Assert.Equal(nativeBefore, PdfiumDocument.NativeDocumentCount); // none of them in this process (decision 167)
        Assert.Equal(workersBefore + 10, PdfViewer.Pdfium.Sandbox.SandboxedDocument.WorkerCount);

        // Switch through all tabs like the window: deactivate the one left, show the new one.
        DocumentSession? previous = null;
        var ids = new List<int>();
        for (var i = 0; i < tabs.Count; i++)
        {
            Assert.True(tabs.ActivateAt(i));
            previous?.Deactivate();
            var session = tabs.ActiveSession!;
            await ShowFirstPageAsync(session);
            Assert.True(session.Resources.ContainsSource(session.SourceIds[0]));
            ids.AddRange(session.SourceIds);
            previous = session;
        }

        Assert.Equal(ids.Count, ids.Distinct().Count()); // source ids are unique across documents
        var sessions = tabs.Sessions.ToList();
        while (tabs.Count > 0)
        {
            Assert.True(await tabs.CloseAsync(tabs.Tabs[0]));
        }

        await WaitUntilAsync(() => OpenDocuments.Count == liveBefore && PdfViewer.Pdfium.Sandbox.SandboxedDocument.WorkerCount == workersBefore);
        Assert.Equal(workersBefore, PdfViewer.Pdfium.Sandbox.SandboxedDocument.WorkerCount);
        Assert.Equal(liveBefore, OpenDocuments.Count);
        Assert.All(sessions, s => Assert.True(s.IsDisposed));
        Assert.DoesNotContain(ids, ViewerResources.Shared.ContainsSource);
        Assert.Equal(tempBefore, TempEntries());
        Assert.Empty(_dialogs.Errors);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_damaged_file_gives_an_error_and_no_tab()
    {
        var tabs = NewWindow();
        var good = await tabs.OpenAsync(Write("gut.pdf", PdfiumSourcesTests.CreateTextPdf("Gut")));
        var liveBefore = OpenDocuments.Count;

        var bad = await tabs.OpenAsync(Write("kaputt.pdf", "%PDF-1.7 kaputt"u8.ToArray()));

        Assert.Null(bad);
        Assert.Single(tabs.Tabs);
        Assert.Same(good, tabs.ActiveTab);
        Assert.Contains(_dialogs.Errors, e => e.StartsWith("kaputt.pdf", StringComparison.Ordinal));
        Assert.Equal(liveBefore, OpenDocuments.Count);
        await tabs.CloseAllAsync();
    }

    // ---------------------------------------------------------------- (2) no leak

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_closed_session_is_not_reachable_after_garbage_collection()
    {
        var tabs = NewWindow();
        var file = Write("leck.pdf", PdfiumSourcesTests.CreateTextPdf("Leck", pages: 3));
        var weak = await OpenShowAndCloseAsync(tabs, file);

        for (var i = 0; i < 20 && weak.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            await Task.Delay(50);
        }

        Assert.False(weak.IsAlive);
        Assert.Equal(0, tabs.Count);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> OpenShowAndCloseAsync(TabManager<DocumentSession> tabs, string file)
    {
        var tab = (await tabs.OpenAsync(file))!;
        var session = tab.Session!;
        await ShowFirstPageAsync(session);
        var observer = new object();
        session.TileReady += _ => GC.KeepAlive(observer); // like a view's handler
        session.Model.Rotate(FirstPage, 90);
        await tabs.CloseAsync(tab); // changed: the dialog says "Nicht speichern"
        return new WeakReference(session);
    }

    // ---------------------------------------------------------------- (3) same file in two windows

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task The_same_file_in_two_windows_gives_two_independent_sessions()
    {
        var file = Write("formular.pdf", FormPdf.CreateForm());
        var windowA = NewWindow();
        var windowB = NewWindow();
        var a = (await windowA.OpenAsync(file))!.Session!;
        var b = (await windowB.OpenAsync(file))!.Session!;
        await a.WhenFormModelsLoadedAsync();
        await b.WhenFormModelsLoadedAsync();

        Assert.NotSame(a, b);
        Assert.Empty(a.SourceIds.Intersect(b.SourceIds));
        Assert.True(a.Model.SetFormValue(a.SourceIds[0], "name", FormValue.OfText("nur in A")));
        Assert.True(a.Model.AddAnnotations(new[] { (a.PageAt(0), (Annotation)Highlight()) }));

        Assert.True(a.IsDirty);
        Assert.False(b.IsDirty);
        Assert.Equal(0, b.Model.GetAnnotations(b.PageAt(0)).Count);
        Assert.False(b.Model.FormValues.TryGet(b.SourceIds[0], "name", out _));

        await windowA.CloseWindowAsync();
        Assert.False(b.IsDisposed); // closing one window leaves the other window's session alone
        await windowB.CloseWindowAsync();
        Assert.True(b.IsDisposed);
    }

    // ---------------------------------------------------------------- (4) changes stay in their tab

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Changes_in_tab_A_are_not_visible_in_tab_B_and_survive_switching()
    {
        var tabs = NewWindow();
        var a = (await tabs.OpenAsync(Write("a-formular.pdf", FormPdf.CreateTwoPages())))!.Session!;
        var b = (await tabs.OpenAsync(Write("b-text.pdf", PdfiumSourcesTests.CreateTextPdf("Bee", pages: 3))))!.Session!;
        await a.WhenFormModelsLoadedAsync();
        tabs.Activate(tabs.FindTab(a));

        var pagesBefore = a.Model.Pages.ToArray();
        Assert.True(a.Model.Move(FirstPage, 2)); // page order
        Assert.True(a.Model.AddAnnotations(new[] { (a.PageAt(0), (Annotation)Highlight()) })); // highlight
        Assert.True(a.Model.SetFormValue(a.SourceIds[0], "p1a", FormValue.OfText("Wert A"))); // form value
        var pagesA = a.Model.Pages.ToArray();

        // Switch to B and back, like the window does.
        tabs.Activate(tabs.FindTab(b));
        a.Deactivate();
        Assert.Same(b, tabs.ActiveSession);
        Assert.False(b.IsDirty);
        Assert.All(b.Model.Pages, p => Assert.Equal(0, b.Model.GetAnnotations(p).Count));
        Assert.DoesNotContain(b.Model.Pages, p => p.SourceId == a.SourceIds[0]);
        await ShowFirstPageAsync(b);

        tabs.Activate(tabs.FindTab(a));
        b.Deactivate();
        Assert.True(a.IsDirty);
        Assert.Equal(pagesA, a.Model.Pages);
        Assert.NotEqual(pagesBefore, a.Model.Pages);
        Assert.Equal(1, a.Model.GetAnnotations(a.PageAt(0)).Count);
        Assert.True(a.Model.FormValues.TryGet(a.SourceIds[0], "p1a", out var value));
        Assert.Equal(FormValue.OfText("Wert A"), value);
        Assert.True(a.Model.CanUndo);
        await ShowFirstPageAsync(a);

        await tabs.CloseWindowAsync();
    }

    // ---------------------------------------------------------------- (5) save A while B is active

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Saving_tab_A_while_tab_B_is_active_marks_only_A_as_saved()
    {
        var tabs = NewWindow();
        var pathA = Write("speichern-a.pdf", PdfiumSourcesTests.CreateTextPdf("Aa", pages: 3));
        var a = (await tabs.OpenAsync(pathA))!.Session!;
        var b = (await tabs.OpenAsync(Write("speichern-b.pdf", PdfiumSourcesTests.CreateTextPdf("Bb", pages: 3))))!.Session!;
        Assert.True(a.Model.Move(LastToFront, 0));
        Assert.True(b.Model.Rotate(FirstPage, 90));
        Assert.Same(b, tabs.ActiveSession);

        await a.WhenFormModelsLoadedAsync();
        await DocumentSaver.SaveAsync(a, pathA, flattenForms: false, null, CancellationToken.None);

        Assert.False(a.IsDirty);
        Assert.True(b.IsDirty);
        Assert.Same(b, tabs.ActiveSession);
        Assert.Equal(90, b.Model[0].Rotation);
        using (var saved = PdfiumDocument.Open(pathA))
        {
            Assert.Equal(3, saved.PageCount);
            Assert.Contains("Aa Seite 3", saved.GetPageText(0, CancellationToken.None).Text, StringComparison.Ordinal);
        }

        await tabs.CloseWindowAsync();
    }

    private static HighlightAnnotation Highlight() =>
        new(AnnotationIds.Next(), Yellow, new[] { Quad.FromRect(new RectD(60, 60, 200, 18)) });
}
