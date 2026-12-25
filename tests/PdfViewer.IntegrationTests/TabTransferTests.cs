using System.IO;
using PdfViewer.App.Documents;
using PdfViewer.App.Printing;
using PdfViewer.App.Tabs;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.IO;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Search;
using PdfViewer.Core.Selection;
using PdfViewer.Core.Sessions;
using PdfViewer.Pdfium;
using Xunit.Abstractions;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Phase J5.4: a real PDFium session moves between two windows (two <see cref="TabManager{TSession}"/>s that react to
/// tab switches like the window does: the session left is deactivated, the one shown activated). Afterwards everything
/// still holds and works: dirty flag, undo stack, view state, text selection, annotations, forms, saving, printing and
/// search; nothing is opened again, disposed or rendered twice. Phase J5.5: a whole window (three sessions) docked into
/// another one (two sessions) with <see cref="TabManager{TSession}.TransferAllTo"/>, with the same checks. Not parallel:
/// the tests count open PDFium documents.
/// </summary>
[Collection(TimingTestGroup.Name)]
public sealed class TabTransferTests(ITestOutputHelper output) : IDisposable
{
    private const int FpdfAnnotHighlight = 9;
    private static readonly int[] SecondPage = { 1 };
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "PdfViewerTabTransfer-" + Guid.NewGuid().ToString("N"));
    private readonly Dialogs _dialogs = new();

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
            // A document closing in the background or the spooler may still hold a file: best effort.
        }
    }

    private sealed class Factory : ITabSessionFactory<DocumentSession>
    {
        public int Opened { get; private set; }

        public Task<DocumentSession> OpenAsync(string path, CancellationToken cancellationToken)
        {
            Opened++;
            return Task.Run(() => SessionFactory.Create(path, null, TestConsent.NoQuestions()) is { Session: { } session } ? session : throw new InvalidOperationException("open failed"), cancellationToken);
        }

        public async Task<bool> SaveAsync(DocumentSession session)
        {
            await session.WhenFormModelsLoadedAsync();
            await DocumentSaver.SaveAsync(session, session.FilePath, flattenForms: false, null, CancellationToken.None);
            return true;
        }
    }

    private sealed class Dialogs : IDialogService
    {
        public SaveChoice AskSaveChanges(ITabSession session) => SaveChoice.Discard;

        public SaveChoice AskSaveChanges(IReadOnlyList<ITabSession> sessions) => SaveChoice.Discard;

        public bool AskCancelRunningWork(ITabSession session) => true;

        public void ShowOpenError(string path, string message) => throw new InvalidOperationException(message);
    }

    /// <summary>A window without WPF: its tabs, and what its view does with the session on a tab switch.</summary>
    private sealed class FakeWindow
    {
        public FakeWindow(Factory factory, Dialogs dialogs)
        {
            Tabs = new TabManager<DocumentSession>(factory, dialogs);
            Tabs.ActiveSessionChanged += (_, e) =>
            {
                if (e.Previous is { IsDisposed: false } previous)
                {
                    previous.Deactivate(); // jobs canceled, index paused, open pages released
                }

                e.Current?.Activate();
                Shown.Add(e.Current);
            };
        }

        public TabManager<DocumentSession> Tabs { get; }

        /// <summary>The sessions this window's view showed, in order.</summary>
        public List<DocumentSession?> Shown { get; } = new();

        /// <summary>What a drop onto another window's bar does: out of this window, into that one at the marker.</summary>
        public DocumentTab<DocumentSession> MoveTo(FakeWindow target, DocumentTab<DocumentSession> tab, int index)
        {
            Assert.True(Tabs.CanDetach(tab));
            var session = Tabs.Detach(tab);
            Assert.NotNull(session);
            return target.Tabs.Attach(session, index);
        }
    }

    private string Write(string name, byte[] bytes)
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>What the view does with a shown document: the first page's tile and text land in the shared caches.</summary>
    private static async Task<TileKey> ShowFirstPageAsync(DocumentSession session)
    {
        var page = session.PageAt(0);
        var spec = new TileGrid(25, 1).GetTile(page, 0, 0, session.PageSizes[0], session.TileRevision(page));
        if (!session.Tiles.TryPeek(spec.Key, out _))
        {
            session.Scheduler.Enqueue(spec.Key, spec, 0);
        }

        await session.Text.GetAsync(0);
        await session.Scheduler.WhenIdleAsync();
        return spec.Key;
    }

    private static HighlightAnnotation Highlight() =>
        new(AnnotationIds.Next(), AnnotationPalette.DefaultHighlight, new[] { Quad.FromRect(new RectD(50, 100, 220, 20)) });

    // ---------------------------------------------------------------- state survives the move

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_moved_session_keeps_dirty_flag_undo_stack_and_view_state_and_nothing_is_opened_or_rendered_again()
    {
        var factory = new Factory();
        var a = new FakeWindow(factory, _dialogs);
        var b = new FakeWindow(factory, _dialogs);
        var tab = (await a.Tabs.OpenAsync(Write("umzug.pdf", PdfiumSourcesTests.CreateTextPdf("Umzug", pages: 4))))!;
        var stays = (await a.Tabs.OpenAsync(Write("bleibt.pdf", PdfiumSourcesTests.CreateTextPdf("Bleibt"))))!;
        await b.Tabs.OpenAsync(Write("ziel.pdf", PdfiumSourcesTests.CreateTextPdf("Ziel")));
        a.Tabs.Activate(tab);
        var session = tab.Session!;

        // Shown in A: the first tile is rendered once. Then edits and the view state the window would capture.
        var key = await ShowFirstPageAsync(session);
        var rendered = session.Perf.TilesRendered;
        Assert.True(session.Model.Rotate(SecondPage, 90));
        Assert.True(session.Model.AddAnnotations(new[] { (session.PageAt(1), (Annotation)Highlight()) }));
        session.View = new ViewState(1.5, 12, 640, 2);
        session.Sidebar = new SidebarState(new[] { 1, 2 }, 1, 2, 80);
        session.TextSelection = new SelectionSnapshot(new TextPosition(0, 3), new TextPosition(0, 12), 0);
        session.Search = new SearchState("Umzug", Array.Empty<SearchHit>(), -1, Complete: true);
        var pages = session.Model.Pages.ToArray();
        var undo = session.Model.UndoDescription;
        var (sources, live, opened) = (session.SourceIds.ToArray(), OpenDocuments.Count, factory.Opened);
        var stateA = 0;
        var stateB = 0;
        a.Tabs.TabStateChanged += (_, _) => stateA++;
        b.Tabs.TabStateChanged += (_, _) => stateB++;

        var moved = a.MoveTo(b, tab, 1);

        // The same session, nothing lost, nothing opened or disposed.
        Assert.Same(session, moved.Session);
        Assert.False(session.IsDisposed);
        Assert.True(session.IsDirty);
        Assert.True(moved.IsDirty); // the dirty marker of the tab in the new window
        Assert.Equal(undo, session.Model.UndoDescription);
        Assert.Equal(pages, session.Model.Pages);
        Assert.Equal(new ViewState(1.5, 12, 640, 2), session.View);
        Assert.Equal(new[] { 1, 2 }, session.Sidebar.SelectedPages);
        Assert.Equal((1, 2, 80.0), (session.Sidebar.Anchor, session.Sidebar.Focus, session.Sidebar.OffsetY));
        Assert.Equal(new SelectionSnapshot(new TextPosition(0, 3), new TextPosition(0, 12), 0), session.TextSelection);
        Assert.Equal("Umzug", session.Search.Query);
        Assert.Equal(sources, session.SourceIds);
        Assert.Equal(live, OpenDocuments.Count);
        Assert.Equal(opened, factory.Opened);

        // Activation and positions: A shows its right neighbor, B the moved tab at the drop position.
        Assert.Same(stays, a.Tabs.ActiveTab);
        Assert.Same(stays.Session, a.Shown[^1]);
        Assert.Equal(1, b.Tabs.IndexOf(moved));
        Assert.Same(session, b.Tabs.ActiveSession);
        Assert.Equal(new[] { "ziel.pdf", "umzug.pdf" }, b.Tabs.Tabs.Select(t => t.DisplayName));

        // Shown in B: the first tile comes from the shared cache, nothing is rendered again.
        Assert.True(session.Tiles.TryPeek(key, out _));
        await ShowFirstPageAsync(session);
        Assert.Equal(rendered, session.Perf.TilesRendered);

        // The undo stack works on, and only the new window hears about the dirty flag.
        while (session.Model.CanUndo)
        {
            session.Model.Undo();
        }

        Assert.False(session.IsDirty);
        Assert.Equal(0, session.Model[1].Rotation);
        session.Model.Redo();
        Assert.True(session.IsDirty);
        Assert.True(stateB > 0);
        Assert.Equal(0, stateA);

        await b.Tabs.CloseWindowAsync();
        Assert.True(session.IsDisposed);
        await a.Tabs.CloseWindowAsync();
    }

    // ---------------------------------------------------------------- everything works after the move

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task After_the_move_selection_annotations_forms_search_printing_and_saving_work()
    {
        var factory = new Factory();
        var a = new FakeWindow(factory, _dialogs);
        var b = new FakeWindow(factory, _dialogs);
        var tab = (await a.Tabs.OpenAsync(Write("funktionen.pdf", PdfiumSourcesTests.CreateTextPdf("Umzug", pages: 3))))!;
        await a.Tabs.OpenAsync(Write("zweites.pdf", PdfiumSourcesTests.CreateTextPdf("Zwei", pages: 1)));
        await b.Tabs.OpenAsync(Write("ziel.pdf", PdfiumSourcesTests.CreateTextPdf("Ziel", pages: 1)));
        var session = tab.Session!;
        var form = session.Sources.Add(PdfiumDocument.Open(FormPdf.CreateForm()), "formular.pdf", null);
        Assert.True(session.Model.Insert(new[] { new PageRef(form.Id, 0) }, 3)); // page 4 is a form page
        await session.WhenFormModelsLoadedAsync();
        a.Tabs.Activate(tab);

        // A line selected in A (what the view captures on leaving).
        var firstPage = await session.Text.GetAsync(0);
        var selection = new SelectionModel();
        selection.SelectLine(0, firstPage, 0);
        session.TextSelection = selection.Capture();
        var selectedBefore = await SelectionText.BuildAsync(selection, session.Text.GetAsync);

        a.MoveTo(b, tab, 0);
        Assert.Same(session, b.Tabs.ActiveSession);

        // Text selection: restored by the new window's view, same text.
        var restored = new SelectionModel();
        restored.Restore(session.TextSelection);
        var selectedAfter = await SelectionText.BuildAsync(restored, session.Text.GetAsync);
        Assert.Equal(selectedBefore, selectedAfter);
        Assert.Contains("Umzug Seite 1", selectedAfter, StringComparison.Ordinal);

        // Annotations: a highlight changes the page's render revision; the tile renders with it.
        var revisionBefore = session.TileRevision(session.PageAt(0));
        Assert.True(session.Model.AddAnnotations(new[] { (session.PageAt(0), (Annotation)Highlight()) }));
        Assert.NotEqual(revisionBefore, session.TileRevision(session.PageAt(0)));
        var tile = await ShowFirstPageAsync(session);
        Assert.True(session.Tiles.TryPeek(tile, out _));
        Assert.Equal(0, session.FailedTileCount);

        // Forms: a value on the form page.
        Assert.True(session.Model.SetFormValue(form.Id, "name", FormValue.OfText("Nach dem Umzug")));

        // Search: the index paused in A continues in B; every hit is found.
        using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
        {
            var source = session.CreateSearchSource(0);
            var total = await SearchService.RunAsync(source, new SearchRequest("Umzug", MatchCase: false), _ => { }, cts.Token);
            output.WriteLine($"search after the move: {total} hits");
            Assert.Equal(33, total); // 3 pages: a title and ten lines each
        }

        // Printing: the print PDF of the current state (form flattened, highlight), and through the spooler if possible.
        var temp = new AppTempFolder(Path.Combine(_dir, "work"));
        using (var print = PrintAssembly.Create(new PdfiumAssembler(session.Sources), session.Model.Pages, PrintAssembly.OptionsFor(session, annotations: true), temp, null, CancellationToken.None))
        using (var printDocument = PdfiumPrintDocument.Open(print.Path))
        {
            Assert.Equal(4, printDocument.PageCount);
        }

        if (PrintJobTests.PdfPrinterCapabilities() is { IsValid: true } caps)
        {
            var outFile = Path.Combine(_dir, "gedruckt.pdf");
            using var job = PrintJob.Create(session, PrintJobTests.Settings(caps, outFile), caps, 0, Array.Empty<int>(), temp);
            job.Assemble(null, CancellationToken.None);
            await PrintJobRunner.RunAsync(job, null, CancellationToken.None);
            for (var i = 0; i < 200 && !(File.Exists(outFile) && new FileInfo(outFile).Length > 0); i++)
            {
                await Task.Delay(50);
            }

            await Task.Delay(300);
            using var printed = PdfiumDocument.Open(outFile);
            Assert.Equal(4, printed.PageCount);
            output.WriteLine($"printed through \"{PrintJobTests.PdfPrinter}\": {printed.PageCount} pages");
        }
        else
        {
            output.WriteLine($"{PrintJobTests.PdfPrinter} is not installed: spooler part skipped");
        }

        // Saving: from the new window, into the file; the document is clean afterwards.
        var saved = Path.Combine(_dir, "gespeichert.pdf");
        var plan = await DocumentSaver.SaveAsync(session, saved, flattenForms: false, null, CancellationToken.None);
        output.WriteLine($"saved after the move: {plan}");
        Assert.False(session.IsDirty);
        using (var doc = PdfiumDocument.Open(saved))
        {
            Assert.Equal(4, doc.PageCount);
            Assert.Contains(doc.InspectFileAnnotations(0), x => x.Subtype == FpdfAnnotHighlight); // before loading the page imports it
            Assert.Contains("Umzug Seite 1", doc.GetPageText(0, CancellationToken.None).Text, StringComparison.Ordinal);

            // A form page inserted from another file is flattened when saving (decision 43): the value is page content.
            Assert.Contains("Nach dem Umzug", doc.GetPageText(3, CancellationToken.None).Text, StringComparison.Ordinal);
        }

        await b.Tabs.CloseWindowAsync();
        await a.Tabs.CloseWindowAsync();
        Assert.True(session.IsDisposed);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_form_moved_to_another_window_is_filled_there_and_stays_fillable_when_saved()
    {
        var factory = new Factory();
        var a = new FakeWindow(factory, _dialogs);
        var b = new FakeWindow(factory, _dialogs);
        var path = Write("formular.pdf", FormPdf.CreateForm());
        var tab = (await a.Tabs.OpenAsync(path))!;
        var session = tab.Session!;
        await session.WhenFormModelsLoadedAsync();
        var sourceId = session.SourceIds[0];
        Assert.True(session.Model.SetFormValue(sourceId, "name", FormValue.OfText("Vor dem Umzug")));

        a.MoveTo(b, tab, 0);
        Assert.True(session.Model.SetFormValue(sourceId, "city", FormValue.OfText("Köln")));
        session.Model.Undo();
        session.Model.Redo(); // one undo stack across the move
        Assert.True(session.Model.FormValues.TryGet(sourceId, "name", out var name));
        Assert.Equal(FormValue.OfText("Vor dem Umzug"), name);

        Assert.True(await factory.SaveAsync(session));
        Assert.False(session.IsDirty);
        using (var doc = PdfiumDocument.Open(path))
        {
            var fields = doc.ReadFormModel(1, CancellationToken.None).Fields;
            Assert.Equal(FormValue.OfText("Vor dem Umzug"), fields.Single(f => f.Name == "name").FileValue);
            Assert.Equal(FormValue.OfText("Köln"), fields.Single(f => f.Name == "city").FileValue);
        }

        await b.Tabs.CloseWindowAsync();
    }

    // ---------------------------------------------------------------- the source window loses its last tab

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task The_last_tab_leaving_a_window_leaves_it_empty_and_the_session_alive()
    {
        var factory = new Factory();
        var a = new FakeWindow(factory, _dialogs);
        var b = new FakeWindow(factory, _dialogs);
        var tab = (await a.Tabs.OpenAsync(Write("einzeln.pdf", PdfiumSourcesTests.CreateTextPdf("Einzeln"))))!;
        var session = tab.Session!;
        Assert.True(session.Model.Rotate(SecondPage, 180));
        var live = OpenDocuments.Count;

        a.MoveTo(b, tab, 0);

        Assert.Equal(0, a.Tabs.Count);
        Assert.Null(a.Tabs.ActiveTab);
        Assert.Null(a.Shown[^1]); // the view let go of the session before it left
        Assert.True(await a.Tabs.CloseWindowAsync()); // the empty window closes without a question
        Assert.False(session.IsDisposed);
        Assert.True(session.IsDirty);
        Assert.Same(session, b.Tabs.ActiveSession);
        Assert.Equal(live, OpenDocuments.Count);

        await b.Tabs.CloseWindowAsync(); // "Nicht speichern" in the fake dialogs
        Assert.True(session.IsDisposed);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_file_open_in_the_target_window_does_not_prevent_the_drop()
    {
        var factory = new Factory();
        var a = new FakeWindow(factory, _dialogs);
        var b = new FakeWindow(factory, _dialogs);
        var path = Write("doppelt.pdf", PdfiumSourcesTests.CreateTextPdf("Doppelt"));
        var tab = (await a.Tabs.OpenAsync(path))!;
        var there = (await b.Tabs.OpenAsync(path))!;
        await a.Tabs.OpenAsync(Write("rest.pdf", PdfiumSourcesTests.CreateTextPdf("Rest")));

        var moved = a.MoveTo(b, tab, 1);

        Assert.Equal(2, b.Tabs.Count);
        Assert.NotSame(there.Session, moved.Session);
        Assert.Empty(there.Session!.SourceIds.Intersect(moved.Session!.SourceIds));
        Assert.Same(there, b.Tabs.Find(path)); // opening the file again still finds the first tab, no third session

        await b.Tabs.CloseWindowAsync();
        await a.Tabs.CloseWindowAsync();
    }

    // ---------------------------------------------------------------- a whole window into another one (J5.5)

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_window_of_three_docked_into_a_window_of_two_keeps_everything_and_everything_works()
    {
        var factory = new Factory();
        var a = new FakeWindow(factory, _dialogs);
        var b = new FakeWindow(factory, _dialogs);
        var one = (await a.Tabs.OpenAsync(Write("eins.pdf", PdfiumSourcesTests.CreateTextPdf("Eins", pages: 3))))!;
        var two = (await a.Tabs.OpenAsync(Write("zwei.pdf", PdfiumSourcesTests.CreateTextPdf("Zwei", pages: 2))))!;
        var formPath = Write("formular.pdf", FormPdf.CreateForm());
        var three = (await a.Tabs.OpenAsync(formPath))!;
        await b.Tabs.OpenAsync(Write("ziel1.pdf", PdfiumSourcesTests.CreateTextPdf("Ziel")));
        await b.Tabs.OpenAsync(Write("ziel2.pdf", PdfiumSourcesTests.CreateTextPdf("Ziel")));
        a.Tabs.Activate(two);
        var (s1, s2, s3) = (one.Session!, two.Session!, three.Session!);

        // State of the three documents in A: edits (undo, dirty), view, sidebar, selection, a form value, a search.
        var tile = await ShowFirstPageAsync(s2);
        var rendered = s2.Perf.TilesRendered;
        Assert.True(s1.Model.Rotate(SecondPage, 90));
        Assert.True(s2.Model.AddAnnotations(new[] { (s2.PageAt(1), (Annotation)Highlight()) })); // page 2: the shown tile stays valid
        await s3.WhenFormModelsLoadedAsync();
        var formSource = s3.SourceIds[0];
        Assert.True(s3.Model.SetFormValue(formSource, "name", FormValue.OfText("Vor dem Andocken")));
        var view = new ViewState(1.25, 30, 900, 1) { Anchor = new ViewAnchor(1, new PointD(120, 40)), Viewport = new SizeD(700, 500) };
        s1.View = view;
        s1.Sidebar = new SidebarState(new[] { 0, 2 }, 0, 2, 40);
        var firstPage = await s1.Text.GetAsync(0);
        var selection = new SelectionModel();
        selection.SelectLine(0, firstPage, 0);
        s1.TextSelection = selection.Capture();
        var selectedBefore = await SelectionText.BuildAsync(selection, s1.Text.GetAsync);
        s2.Search = new SearchState("Zwei", Array.Empty<SearchHit>(), -1, Complete: true);
        var undo = new[] { s1.Model.UndoDescription, s2.Model.UndoDescription, s3.Model.UndoDescription };
        var sessions = new[] { s1, s2, s3 };
        var (live, opened) = (OpenDocuments.Count, factory.Opened);
        var closeRequests = 0;
        a.Tabs.CloseRequested += (_, _) => closeRequests++;

        var result = a.Tabs.TransferAllTo(b.Tabs, 1);

        // One block at the marker, in order; the active document stays active; nothing opened, disposed or lost.
        Assert.Equal(new TabTransferResult(TabTransferOutcome.Moved, 3, null), result);
        Assert.Equal(new[] { "ziel1.pdf", "eins.pdf", "zwei.pdf", "formular.pdf", "ziel2.pdf" }, b.Tabs.Tabs.Select(t => t.DisplayName));
        Assert.Equal(sessions, b.Tabs.Sessions.Skip(1).Take(3));
        Assert.Same(s2, b.Tabs.ActiveSession);
        Assert.Same(s2, b.Shown[^1]);
        Assert.Null(a.Shown[^1]); // A's view let go before the sessions left
        Assert.Equal(0, a.Tabs.Count);
        Assert.Equal(1, closeRequests);
        Assert.All(sessions, s => Assert.False(s.IsDisposed));
        Assert.All(b.Tabs.Tabs.Skip(1).Take(3), t => Assert.True(t.IsDirty)); // dirty markers in the new window
        Assert.Equal(undo, sessions.Select(s => s.Model.UndoDescription));
        Assert.Equal(view, s1.View);
        Assert.Equal(new[] { 0, 2 }, s1.Sidebar.SelectedPages);
        Assert.Equal("Zwei", s2.Search.Query);
        Assert.Equal(live, OpenDocuments.Count);
        Assert.Equal(opened, factory.Opened);
        Assert.True(await a.Tabs.CloseWindowAsync()); // the empty source closes without a question
        Assert.Empty(a.Tabs.Tabs);

        // Shown in B: the tile comes from the shared cache, nothing is rendered twice.
        Assert.True(s2.Tiles.TryPeek(tile, out _));
        await ShowFirstPageAsync(s2);
        Assert.Equal(rendered, s2.Perf.TilesRendered);

        // Text selection restored with the same text; undo and redo across the move.
        b.Tabs.Activate(b.Tabs.FindTab(s1));
        var restored = new SelectionModel();
        restored.Restore(s1.TextSelection);
        Assert.Equal(selectedBefore, await SelectionText.BuildAsync(restored, s1.Text.GetAsync));
        Assert.Contains("Eins Seite 1", selectedBefore, StringComparison.Ordinal);
        Assert.True(s1.Model.Undo());
        Assert.Equal(0, s1.Model[1].Rotation);
        Assert.True(s1.Model.Redo());

        // Annotations: a new highlight renders with a new revision.
        var revision = s1.TileRevision(s1.PageAt(0));
        Assert.True(s1.Model.AddAnnotations(new[] { (s1.PageAt(0), (Annotation)Highlight()) }));
        Assert.NotEqual(revision, s1.TileRevision(s1.PageAt(0)));
        Assert.True(s1.Tiles.TryPeek(await ShowFirstPageAsync(s1), out _));
        Assert.Equal(0, s1.FailedTileCount);

        // Search: the index paused in A continues in B.
        using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
        {
            var total = await SearchService.RunAsync(s1.CreateSearchSource(0), new SearchRequest("Eins", MatchCase: false), _ => { }, cts.Token);
            output.WriteLine($"search after docking: {total} hits");
            Assert.Equal(33, total); // 3 pages: a title and ten lines each
        }

        // Printing: the print PDF of the current state, and through the spooler if possible.
        var temp = new AppTempFolder(Path.Combine(_dir, "work"));
        using (var print = PrintAssembly.Create(new PdfiumAssembler(s1.Sources), s1.Model.Pages, PrintAssembly.OptionsFor(s1, annotations: true), temp, null, CancellationToken.None))
        using (var printDocument = PdfiumPrintDocument.Open(print.Path))
        {
            Assert.Equal(3, printDocument.PageCount);
        }

        if (PrintJobTests.PdfPrinterCapabilities() is { IsValid: true } caps)
        {
            var outFile = Path.Combine(_dir, "angedockt-gedruckt.pdf");
            using var job = PrintJob.Create(s2, PrintJobTests.Settings(caps, outFile), caps, 0, Array.Empty<int>(), temp);
            job.Assemble(null, CancellationToken.None);
            await PrintJobRunner.RunAsync(job, null, CancellationToken.None);
            for (var i = 0; i < 200 && !(File.Exists(outFile) && new FileInfo(outFile).Length > 0); i++)
            {
                await Task.Delay(50);
            }

            await Task.Delay(300);
            using var printed = PdfiumDocument.Open(outFile);
            Assert.Equal(2, printed.PageCount);
        }

        // Forms: filled on in B, one undo stack, saved fillable into its file.
        b.Tabs.Activate(b.Tabs.FindTab(s3));
        Assert.True(s3.Model.SetFormValue(formSource, "city", FormValue.OfText("Köln")));
        s3.Model.Undo();
        s3.Model.Redo();
        Assert.True(await factory.SaveAsync(s3));
        Assert.False(s3.IsDirty);
        using (var doc = PdfiumDocument.Open(formPath))
        {
            var fields = doc.ReadFormModel(1, CancellationToken.None).Fields;
            Assert.Equal(FormValue.OfText("Vor dem Andocken"), fields.Single(f => f.Name == "name").FileValue);
            Assert.Equal(FormValue.OfText("Köln"), fields.Single(f => f.Name == "city").FileValue);
        }

        // Saving another moved document from the new window.
        var saved = Path.Combine(_dir, "angedockt-gespeichert.pdf");
        await DocumentSaver.SaveAsync(s1, saved, flattenForms: false, null, CancellationToken.None);
        Assert.False(s1.IsDirty);
        using (var doc = PdfiumDocument.Open(saved))
        {
            Assert.Equal(3, doc.PageCount);
            Assert.Contains("Eins Seite 1", doc.GetPageText(0, CancellationToken.None).Text, StringComparison.Ordinal);
        }

        await b.Tabs.CloseWindowAsync(); // "Nicht speichern" for s2 in the fake dialogs
        Assert.All(sessions, s => Assert.True(s.IsDisposed));
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_window_with_a_document_being_saved_is_not_docked_and_keeps_its_tabs()
    {
        var factory = new Factory();
        var a = new FakeWindow(factory, _dialogs);
        var b = new FakeWindow(factory, _dialogs);
        await a.Tabs.OpenAsync(Write("frei.pdf", PdfiumSourcesTests.CreateTextPdf("Frei")));
        var busy = (await a.Tabs.OpenAsync(Write("speichert.pdf", PdfiumSourcesTests.CreateTextPdf("Speichert"))))!;
        await b.Tabs.OpenAsync(Write("ziel.pdf", PdfiumSourcesTests.CreateTextPdf("Ziel")));

        using (busy.Session!.Tasks.Begin(SessionTaskKind.Save))
        {
            Assert.False(a.Tabs.CanDetachAll);
            Assert.Equal(TabTransferOutcome.Refused, a.Tabs.TransferAllTo(b.Tabs, 0).Outcome);
        }

        Assert.Equal(new[] { "frei.pdf", "speichert.pdf" }, a.Tabs.Tabs.Select(t => t.DisplayName));
        Assert.Equal(1, b.Tabs.Count);
        Assert.Equal(TabTransferOutcome.Moved, a.Tabs.TransferAllTo(b.Tabs, 0).Outcome); // once it is done
        Assert.Equal(new[] { "frei.pdf", "speichert.pdf", "ziel.pdf" }, b.Tabs.Tabs.Select(t => t.DisplayName));
        await b.Tabs.CloseWindowAsync();
        await a.Tabs.CloseWindowAsync();
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_session_being_saved_may_not_leave_its_window()
    {
        var factory = new Factory();
        var a = new FakeWindow(factory, _dialogs);
        var tab = (await a.Tabs.OpenAsync(Write("speichert.pdf", PdfiumSourcesTests.CreateTextPdf("Speichert"))))!;
        var session = tab.Session!;

        using (session.Tasks.Begin(SessionTaskKind.Save))
        {
            Assert.False(a.Tabs.CanDetach(tab));
        }

        session.IsSaving = true;
        Assert.False(a.Tabs.CanDetach(tab));
        session.IsSaving = false;
        Assert.True(a.Tabs.CanDetach(tab));
        await a.Tabs.CloseWindowAsync();
    }
}
