using PdfViewer.Core.Documents;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Search;
using PdfViewer.Core.Selection;
using PdfViewer.Core.Sessions;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>Per-document state in Core (phase I1): session base, running operations, paths, view state restore.</summary>
public class DocumentSessionBaseTests
{
    private sealed class TestSession(string path, bool hasFile = true) : DocumentSessionBase(path, hasFile)
    {
        public int DisposeCoreCalls { get; private set; }

        public bool LifetimeCanceledInDisposeCore { get; private set; }

        protected override void DisposeCore()
        {
            DisposeCoreCalls++;
            LifetimeCanceledInDisposeCore = Lifetime.IsCancellationRequested;
        }
    }

    private sealed class TextProvider : IPageTextProvider
    {
        public PageText GetPageText(PageRef page, CancellationToken cancellationToken) =>
            SyntheticPage.Build(new[] { $"source {page.SourceId} page {page.SourcePageIndex}" }, page: page.SourcePageIndex);
    }

    [Fact]
    public void Dispose_runs_once_and_cancels_lifetime_and_operations_first()
    {
        var session = new TestSession(@"C:\docs\a.pdf");
        var save = session.Tasks.Begin(SessionTaskKind.Save);

        session.Dispose();
        session.Dispose();

        Assert.Equal(1, session.DisposeCoreCalls);
        Assert.True(session.LifetimeCanceledInDisposeCore);
        Assert.True(save.Token.IsCancellationRequested);
        Assert.True(session.IsDisposed);
        save.Dispose();
        Assert.False(session.Tasks.IsBusy);
    }

    [Fact]
    public void Dirty_and_busy_changes_raise_StateChanged()
    {
        using var session = new TestSession(@"C:\docs\a.pdf");
        session.Model.Reset(new[] { new PageRef(1, 0), new PageRef(1, 1) });
        var raised = 0;
        session.StateChanged += (_, _) => raised++;

        session.Model.Delete(new[] { 0 });
        Assert.True(session.IsDirty);
        Assert.True(raised >= 1);

        raised = 0;
        using (session.Tasks.Begin(SessionTaskKind.Print))
        {
            Assert.True(session.IsBusy);
            Assert.True(session.Tasks.IsRunning(SessionTaskKind.Print));
        }

        Assert.False(session.IsBusy);
        Assert.Equal(2, raised);

        raised = 0;
        session.IsSaving = true;
        Assert.True(session.IsBusy);
        session.IsSaving = false;
        session.FilePath = @"C:\docs\b.pdf";
        Assert.Equal(3, raised);
        Assert.Equal("b.pdf", session.DisplayName);
    }

    [Fact]
    public async Task CancelAllAsync_cancels_and_waits_until_every_operation_ended()
    {
        using var session = new TestSession(@"C:\docs\a.pdf");
        var op = session.Tasks.Begin(SessionTaskKind.Save);
        var ended = false;
        var worker = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(Timeout.Infinite, op.Token);
            }
            catch (OperationCanceledException)
            {
                await Task.Delay(50);
                ended = true;
            }
            finally
            {
                op.Dispose();
            }
        });

        await session.CancelBusyWorkAsync().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(ended);
        Assert.False(session.IsBusy);
        await worker;
    }

    [Fact]
    public void Operation_handle_is_idempotent_and_cancel_after_end_is_harmless()
    {
        var tasks = new SessionTasks(CancellationToken.None);
        var op = tasks.Begin(SessionTaskKind.Export);
        op.Dispose();
        op.Dispose();
        op.Cancel();
        tasks.CancelAll();
        Assert.False(tasks.IsBusy);
        Assert.Empty(tasks.RunningKinds);
    }

    [Theory]
    [InlineData(@"C:\Docs\A.pdf", @"c:\docs\a.PDF")]
    [InlineData(@"C:\Docs\sub\..\A.pdf", @"C:\Docs\A.pdf")]
    [InlineData(@"C:\Docs\.\A.pdf", "\"C:\\Docs\\A.pdf\"")]
    [InlineData(@"C:/Docs/A.pdf", @"C:\Docs\A.pdf")]
    public void SessionPath_treats_spellings_of_one_file_as_the_same(string a, string b)
    {
        Assert.True(SessionPath.AreSame(a, b));
        Assert.Equal(SessionPath.Normalize(a), SessionPath.Normalize(b), SessionPath.Comparer);
    }

    [Fact]
    public void SessionPath_rejects_empty_and_distinguishes_files()
    {
        Assert.Null(SessionPath.Normalize(null));
        Assert.Null(SessionPath.Normalize("  "));
        Assert.False(SessionPath.AreSame(null, null));
        Assert.False(SessionPath.AreSame(@"C:\a.pdf", @"C:\b.pdf"));
        Assert.Equal(@"C:\", SessionPath.Normalize(@"C:\"));
    }

    [Fact]
    public void Session_without_file_has_no_normalized_path()
    {
        using var session = new TestSession(@"C:\img\Scan.pdf", hasFile: false);
        Assert.Null(session.NormalizedPath);
        session.HasFile = true;
        Assert.Equal(@"C:\img\Scan.pdf", session.NormalizedPath);
    }

    [Fact]
    public void Text_selection_snapshot_roundtrips()
    {
        var selection = new SelectionModel();
        selection.Start(new TextPosition(2, 5), stream: 1);
        selection.ExtendTo(new TextPosition(4, 1));
        var snapshot = selection.Capture();

        var restored = new SelectionModel();
        var changed = 0;
        restored.Changed += (_, _) => changed++;
        restored.Restore(snapshot);

        Assert.Equal(selection.Range, restored.Range);
        Assert.Equal(1, restored.Stream);
        Assert.Equal(1, changed);

        restored.Restore(SelectionSnapshot.Empty);
        Assert.True(restored.IsEmpty);
    }

    [Fact]
    public void Page_selection_restore_clamps_to_page_count()
    {
        var selection = new PageSelection();
        selection.Restore(5, new[] { 1, 3, 9 }, anchor: 1, focus: 9);

        Assert.Equal(new[] { 1, 3 }, selection.SelectedPages);
        Assert.Equal(1, selection.Anchor);
        Assert.Equal(-1, selection.Focus);
    }

    [Fact]
    public void View_state_initial_is_not_set_and_search_state_empty()
    {
        Assert.False(ViewState.Initial.IsSet);
        Assert.True(new ViewState(1.5, 10, 200, 3).IsSet);
        Assert.True(SearchState.Empty.IsEmpty);
        Assert.False(new SearchState("x", new[] { new SearchHit(0, 1, 2) }, 0, true).IsEmpty);
    }

    [Fact]
    public async Task Text_caches_sharing_one_store_keep_one_limit_and_only_drop_their_own_sources()
    {
        var store = PageTextCache.CreateStore(maxPages: 3);
        using var a = new PageTextCache(new TextProvider(), store);
        var b = new PageTextCache(new TextProvider(), store);

        await a.GetAsync(new PageRef(10, 0));
        await a.GetAsync(new PageRef(10, 1));
        await b.GetAsync(new PageRef(20, 0));
        await b.GetAsync(new PageRef(20, 1));

        Assert.Equal(3, store.Count); // one limit for both documents
        Assert.False(a.TryGet(new PageRef(10, 0), out _)); // least recently used evicted

        b.Dispose(); // a shared store is not cleared by one document
        Assert.Equal(3, store.Count);
        Assert.Equal(2, b.RemoveSource(20));
        Assert.True(a.TryGet(new PageRef(10, 1), out var text));
        Assert.Equal("source 10 page 1", text.Text);
    }

    [Fact]
    public async Task CancelLoads_cancels_awaited_loads()
    {
        var gate = new ManualResetEventSlim(false);
        using var cache = new PageTextCache(new BlockingProvider(gate), PageTextCache.CreateStore());
        var pending = cache.GetAsync(new PageRef(1, 0));

        cache.CancelLoads();
        gate.Set();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    private sealed class BlockingProvider(ManualResetEventSlim gate) : IPageTextProvider
    {
        public PageText GetPageText(PageRef page, CancellationToken cancellationToken)
        {
            gate.Wait(cancellationToken);
            return PageText.Empty(page.SourcePageIndex);
        }
    }
}
