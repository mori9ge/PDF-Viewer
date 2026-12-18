using PdfViewer.Core.Sessions;

namespace PdfViewer.Tests;

/// <summary>Phase I2: tabs of a window with fake sessions, a fake factory and fake dialogs.</summary>
public partial class TabManagerTests
{
    private sealed class FakeSession(string path) : ITabSession
    {
        private bool _dirty;
        private bool _busy;

        public event EventHandler? StateChanged;

        public string FilePath { get; set; } = path;

        public bool HasFile { get; set; } = true;

        public string DisplayName => Path.GetFileName(FilePath);

        public bool IsDirty
        {
            get => _dirty;
            set
            {
                _dirty = value;
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public bool IsBusy
        {
            get => _busy;
            set
            {
                _busy = value;
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public int DisposeCount { get; private set; }

        public int CancelCount { get; private set; }

        public async Task CancelBusyWorkAsync()
        {
            CancelCount++;
            await Task.Yield();
            IsBusy = false;
        }

        public void Dispose() => DisposeCount++;
    }

    private sealed class FakeFactory : ITabSessionFactory<FakeSession>
    {
        public List<FakeSession> Created { get; } = new();

        public List<string> OpenCalls { get; } = new();

        public Dictionary<string, Exception> Failures { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, TaskCompletionSource<FakeSession>> Pending { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Result of the next saves (default: success, which makes the session clean).</summary>
        public Queue<bool> SaveResults { get; } = new();

        public List<FakeSession> Saved { get; } = new();

        public Task<FakeSession> OpenAsync(string path, CancellationToken cancellationToken)
        {
            OpenCalls.Add(path);
            if (Failures.TryGetValue(Path.GetFileName(path), out var error))
            {
                return Task.FromException<FakeSession>(error);
            }

            if (Pending.TryGetValue(Path.GetFileName(path), out var pending))
            {
                return pending.Task;
            }

            var session = new FakeSession(path);
            Created.Add(session);
            return Task.FromResult(session);
        }

        public FakeSession Complete(string name)
        {
            var session = new FakeSession(@"C:\docs\" + name);
            Created.Add(session);
            Pending[name].SetResult(session);
            return session;
        }

        public async Task<bool> SaveAsync(FakeSession session)
        {
            await Task.Yield();
            var ok = SaveResults.Count == 0 || SaveResults.Dequeue();
            if (ok)
            {
                Saved.Add(session);
                session.IsDirty = false;
            }

            return ok;
        }
    }

    private sealed class FakeDialogs : IDialogService
    {
        public Queue<SaveChoice> Answers { get; } = new();

        public Queue<SaveChoice> AllAnswers { get; } = new();

        public bool CancelWorkAnswer { get; set; } = true;

        public List<string> Asked { get; } = new();

        public List<IReadOnlyList<string>> AskedAll { get; } = new();

        public List<string> AskedWork { get; } = new();

        public List<(string Path, string Message)> Errors { get; } = new();

        public SaveChoice AskSaveChanges(ITabSession session)
        {
            Asked.Add(session.DisplayName);
            return Answers.Count > 0 ? Answers.Dequeue() : SaveChoice.Cancel;
        }

        public SaveChoice AskSaveChanges(IReadOnlyList<ITabSession> sessions)
        {
            AskedAll.Add(sessions.Select(s => s.DisplayName).ToList());
            return AllAnswers.Count > 0 ? AllAnswers.Dequeue() : SaveChoice.Cancel;
        }

        public bool AskCancelRunningWork(ITabSession session)
        {
            AskedWork.Add(session.DisplayName);
            return CancelWorkAnswer;
        }

        public void ShowOpenError(string path, string message) => Errors.Add((path, message));
    }

    private readonly FakeFactory _factory = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly TabManager<FakeSession> _tabs;

    public TabManagerTests() => _tabs = new TabManager<FakeSession>(_factory, _dialogs);

    private static string Doc(string name) => @"C:\docs\" + name;

    private async Task<List<DocumentTab<FakeSession>>> OpenAsync(params string[] names)
    {
        var result = new List<DocumentTab<FakeSession>>();
        foreach (var name in names)
        {
            result.Add((await _tabs.OpenAsync(Doc(name)))!);
        }

        return result;
    }

    private string[] Names => _tabs.Tabs.Select(t => t.DisplayName).ToArray();

    // ---------------------------------------------------------------- open

    [Fact]
    public async Task Open_adds_a_tab_at_the_end_and_activates_it()
    {
        var sessions = new List<FakeSession?>();
        _tabs.ActiveSessionChanged += (_, e) => sessions.Add(e.Current);

        var tabs = await OpenAsync("a.pdf", "b.pdf");

        Assert.Equal(new[] { "a.pdf", "b.pdf" }, Names);
        Assert.Same(tabs[1], _tabs.ActiveTab);
        Assert.Same(_factory.Created[1], _tabs.ActiveSession);
        // While the new tab loads, no document is active (the view shows the loading state).
        Assert.Equal(new[] { _factory.Created[0], null, _factory.Created[1] }, sessions);
    }

    [Fact]
    public async Task Open_of_an_open_file_activates_the_existing_tab_instead_of_a_duplicate()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf");

        var again = await _tabs.OpenAsync(@"c:\DOCS\sub\..\A.PDF");

        Assert.Same(tabs[0], again);
        Assert.Same(tabs[0], _tabs.ActiveTab);
        Assert.Equal(2, _tabs.Count);
        Assert.Equal(2, _factory.OpenCalls.Count);
    }

    [Fact]
    public async Task Open_inserts_at_the_given_index()
    {
        await OpenAsync("a.pdf", "b.pdf");
        await _tabs.OpenAsync(Doc("c.pdf"), index: 1);
        Assert.Equal(new[] { "a.pdf", "c.pdf", "b.pdf" }, Names);
        Assert.Equal(1, _tabs.ActiveIndex);
    }

    [Fact]
    public async Task Tab_appears_immediately_while_loading_and_gets_its_session_later()
    {
        await OpenAsync("a.pdf");
        _factory.Pending["big.pdf"] = new TaskCompletionSource<FakeSession>();
        var opening = _tabs.OpenAsync(Doc("big.pdf"));

        Assert.Equal(2, _tabs.Count);
        Assert.True(_tabs.ActiveTab!.IsLoading);
        Assert.Equal("big.pdf", _tabs.ActiveTab.DisplayName);
        Assert.Null(_tabs.ActiveSession);

        // A second open of the same file while it loads does not start another load.
        var duplicate = await _tabs.OpenAsync(Doc("big.pdf"));
        Assert.Same(_tabs.ActiveTab, duplicate);

        var session = _factory.Complete("big.pdf");
        var tab = await opening;
        Assert.False(tab!.IsLoading);
        Assert.Same(session, _tabs.ActiveSession);
    }

    [Fact]
    public async Task Failed_open_shows_an_error_leaves_no_tab_and_restores_the_active_tab()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf");
        _tabs.Activate(tabs[0]);
        _factory.Failures["broken.pdf"] = new TabOpenException("Die Datei ist beschädigt.");

        var result = await _tabs.OpenAsync(Doc("broken.pdf"));

        Assert.Null(result);
        Assert.Equal(new[] { "a.pdf", "b.pdf" }, Names);
        Assert.Same(tabs[0], _tabs.ActiveTab);
        var error = Assert.Single(_dialogs.Errors);
        Assert.Equal("Die Datei ist beschädigt.", error.Message);
        Assert.All(_factory.Created, s => Assert.Equal(0, s.DisposeCount));
    }

    [Fact]
    public async Task Canceled_open_such_as_password_dialog_leaves_no_tab_and_no_error()
    {
        await OpenAsync("a.pdf");
        _factory.Failures["secret.pdf"] = new OperationCanceledException();

        Assert.Null(await _tabs.OpenAsync(Doc("secret.pdf")));
        Assert.Equal(new[] { "a.pdf" }, Names);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Invalid_path_is_reported()
    {
        Assert.Null(await _tabs.OpenAsync("   "));
        Assert.Single(_dialogs.Errors);
        Assert.Equal(0, _tabs.Count);
    }

    [Fact]
    public async Task Closing_a_tab_while_it_loads_disposes_the_late_session()
    {
        _factory.Pending["big.pdf"] = new TaskCompletionSource<FakeSession>();
        var opening = _tabs.OpenAsync(Doc("big.pdf"));
        var tab = _tabs.ActiveTab!;

        Assert.True(await _tabs.CloseAsync(tab));
        Assert.Equal(0, _tabs.Count);

        var late = _factory.Complete("big.pdf");
        Assert.Null(await opening);
        Assert.Equal(1, late.DisposeCount);
    }

    [Fact]
    public async Task Session_without_file_is_never_a_duplicate()
    {
        var scan = new FakeSession(Doc("scan.pdf")) { HasFile = false };
        _tabs.Add(scan);

        var opened = await _tabs.OpenAsync(Doc("scan.pdf"));

        Assert.NotSame(_tabs.FindTab(scan), opened);
        Assert.Equal(2, _tabs.Count);
    }

    // ---------------------------------------------------------------- activation when closing

    [Theory]
    [InlineData(1, "c.pdf")] // middle: right neighbor
    [InlineData(0, "b.pdf")] // first: right neighbor
    [InlineData(2, "b.pdf")] // last: left neighbor
    public async Task Closing_the_active_tab_activates_right_else_left_neighbor(int close, string expected)
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf", "c.pdf");
        _tabs.Activate(tabs[close]);

        Assert.True(await _tabs.CloseAsync(tabs[close]));

        Assert.Equal(expected, _tabs.ActiveTab!.DisplayName);
        Assert.Equal(1, _factory.Created[close].DisposeCount);
    }

    [Fact]
    public async Task Closing_the_only_tab_leaves_the_empty_state()
    {
        var tabs = await OpenAsync("a.pdf");
        FakeSession? current = _factory.Created[0];
        _tabs.ActiveSessionChanged += (_, e) =>
        {
            current = e.Current;
            Assert.Equal(0, e.Previous!.DisposeCount); // views unbind before the session is disposed
        };

        Assert.True(await _tabs.CloseAsync(tabs[0]));

        Assert.Null(_tabs.ActiveTab);
        Assert.Null(current);
        Assert.Equal(0, _tabs.Count);
        Assert.Equal(1, _factory.Created[0].DisposeCount);
    }

    [Fact]
    public async Task Closing_an_inactive_tab_keeps_the_active_one()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf", "c.pdf");
        _tabs.Activate(tabs[2]);

        await _tabs.CloseAsync(tabs[0]);

        Assert.Same(tabs[2], _tabs.ActiveTab);
        Assert.Equal(new[] { "b.pdf", "c.pdf" }, Names);
    }

    [Fact]
    public async Task Closing_an_inactive_changed_tab_shows_it_for_the_question_then_returns()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf", "c.pdf");
        _factory.Created[0].IsDirty = true;
        _dialogs.Answers.Enqueue(SaveChoice.Discard);
        var shown = new List<string?>();
        _tabs.ActiveTabChanged += (_, e) => shown.Add(e.Current?.DisplayName);

        await _tabs.CloseAsync(tabs[0]);

        Assert.Equal(new[] { "a.pdf", "c.pdf" }, shown);
        Assert.Same(tabs[2], _tabs.ActiveTab);
    }

    // ---------------------------------------------------------------- close others, all, right of

    [Fact]
    public async Task CloseOthers_keeps_only_the_given_tab_active()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf", "c.pdf", "d.pdf");

        Assert.True(await _tabs.CloseOthersAsync(tabs[1]));

        Assert.Equal(new[] { "b.pdf" }, Names);
        Assert.Same(tabs[1], _tabs.ActiveTab);
        Assert.Equal(new[] { 1, 0, 1, 1 }, _factory.Created.Select(s => s.DisposeCount));
    }

    [Fact]
    public async Task CloseRightOf_closes_only_tabs_to_the_right()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf", "c.pdf", "d.pdf");
        _tabs.Activate(tabs[0]);

        Assert.True(await _tabs.CloseRightOfAsync(tabs[1]));

        Assert.Equal(new[] { "a.pdf", "b.pdf" }, Names);
        Assert.Same(tabs[0], _tabs.ActiveTab);
    }

    [Fact]
    public async Task CloseRightOf_with_the_active_tab_on_the_right_activates_the_remaining_neighbor()
    {
        await OpenAsync("a.pdf", "b.pdf", "c.pdf");

        await _tabs.CloseRightOfAsync(_tabs.Tabs[0]);

        Assert.Equal("a.pdf", _tabs.ActiveTab!.DisplayName);
    }

    [Fact]
    public async Task CloseAll_closes_everything()
    {
        await OpenAsync("a.pdf", "b.pdf", "c.pdf");

        Assert.True(await _tabs.CloseAllAsync());

        Assert.Equal(0, _tabs.Count);
        Assert.Null(_tabs.ActiveTab);
        Assert.All(_factory.Created, s => Assert.Equal(1, s.DisposeCount));
    }

    [Fact]
    public async Task Cancel_in_the_middle_of_CloseAll_keeps_the_remaining_tabs_open()
    {
        await OpenAsync("a.pdf", "b.pdf", "c.pdf", "d.pdf");
        _factory.Created[0].IsDirty = true;
        _factory.Created[2].IsDirty = true;
        _dialogs.Answers.Enqueue(SaveChoice.Discard); // a: close without saving
        _dialogs.Answers.Enqueue(SaveChoice.Cancel); // c: stop

        Assert.False(await _tabs.CloseAllAsync());

        Assert.Equal(new[] { "c.pdf", "d.pdf" }, Names);
        Assert.Equal(new[] { "a.pdf", "c.pdf" }, _dialogs.Asked);
        Assert.Equal(new[] { 1, 1, 0, 0 }, _factory.Created.Select(s => s.DisposeCount));
        Assert.Equal("c.pdf", _tabs.ActiveTab!.DisplayName); // the document in question is shown
    }

    // ---------------------------------------------------------------- dirty flows

    [Fact]
    public async Task Changed_tab_Save_saves_then_closes()
    {
        var tabs = await OpenAsync("a.pdf");
        _factory.Created[0].IsDirty = true;
        _dialogs.Answers.Enqueue(SaveChoice.Save);

        Assert.True(await _tabs.CloseAsync(tabs[0]));

        Assert.Single(_factory.Saved);
        Assert.Equal(1, _factory.Created[0].DisposeCount);
    }

    [Fact]
    public async Task Changed_tab_Discard_closes_without_saving()
    {
        var tabs = await OpenAsync("a.pdf");
        _factory.Created[0].IsDirty = true;
        _dialogs.Answers.Enqueue(SaveChoice.Discard);

        Assert.True(await _tabs.CloseAsync(tabs[0]));

        Assert.Empty(_factory.Saved);
        Assert.Equal(1, _factory.Created[0].DisposeCount);
    }

    [Fact]
    public async Task Changed_tab_Cancel_keeps_it_open()
    {
        var tabs = await OpenAsync("a.pdf");
        _factory.Created[0].IsDirty = true;
        _dialogs.Answers.Enqueue(SaveChoice.Cancel);

        Assert.False(await _tabs.CloseAsync(tabs[0]));

        Assert.Equal(1, _tabs.Count);
        Assert.Equal(0, _factory.Created[0].DisposeCount);
    }

    [Fact]
    public async Task Failed_or_canceled_save_keeps_the_tab_and_stops_CloseAll()
    {
        await OpenAsync("a.pdf", "b.pdf");
        _factory.Created[0].IsDirty = true;
        _dialogs.Answers.Enqueue(SaveChoice.Save);
        _factory.SaveResults.Enqueue(false);

        Assert.False(await _tabs.CloseAllAsync());

        Assert.Equal(new[] { "a.pdf", "b.pdf" }, Names);
        Assert.All(_factory.Created, s => Assert.Equal(0, s.DisposeCount));
    }

    [Fact]
    public async Task Clean_tabs_close_without_any_question()
    {
        await OpenAsync("a.pdf", "b.pdf");
        await _tabs.CloseAllAsync();
        Assert.Empty(_dialogs.Asked);
        Assert.Empty(_dialogs.AskedWork);
    }

    // ---------------------------------------------------------------- running work

    [Fact]
    public async Task Busy_tab_asks_and_No_keeps_it()
    {
        var tabs = await OpenAsync("a.pdf");
        _factory.Created[0].IsBusy = true;
        _dialogs.CancelWorkAnswer = false;

        Assert.False(await _tabs.CloseAsync(tabs[0]));

        Assert.Equal(new[] { "a.pdf" }, _dialogs.AskedWork);
        Assert.Equal(0, _factory.Created[0].CancelCount);
        Assert.Equal(0, _factory.Created[0].DisposeCount);
    }

    [Fact]
    public async Task Busy_tab_asks_and_Yes_cancels_waits_then_closes()
    {
        var tabs = await OpenAsync("a.pdf");
        _factory.Created[0].IsBusy = true;

        Assert.True(await _tabs.CloseAsync(tabs[0]));

        Assert.Equal(1, _factory.Created[0].CancelCount);
        Assert.False(_factory.Created[0].IsBusy);
        Assert.Equal(1, _factory.Created[0].DisposeCount);
    }

    // ---------------------------------------------------------------- window close

    [Fact]
    public async Task Window_close_with_one_changed_document_asks_the_normal_question()
    {
        await OpenAsync("a.pdf", "b.pdf");
        _factory.Created[1].IsDirty = true;
        _dialogs.Answers.Enqueue(SaveChoice.Discard);

        Assert.True(await _tabs.CloseWindowAsync());

        Assert.Equal(new[] { "b.pdf" }, _dialogs.Asked);
        Assert.Empty(_dialogs.AskedAll);
        Assert.Equal(0, _tabs.Count);
        Assert.All(_factory.Created, s => Assert.Equal(1, s.DisposeCount));
    }

    [Fact]
    public async Task Window_close_with_several_changes_asks_once_with_the_list_and_saves_all()
    {
        await OpenAsync("a.pdf", "b.pdf", "c.pdf");
        _factory.Created[0].IsDirty = true;
        _factory.Created[2].IsDirty = true;
        _dialogs.AllAnswers.Enqueue(SaveChoice.Save);

        Assert.True(await _tabs.CloseWindowAsync());

        Assert.Equal(new[] { "a.pdf", "c.pdf" }, Assert.Single(_dialogs.AskedAll));
        Assert.Empty(_dialogs.Asked);
        Assert.Equal(new[] { _factory.Created[0], _factory.Created[2] }, _factory.Saved);
        Assert.All(_factory.Created, s => Assert.Equal(1, s.DisposeCount));
    }

    [Fact]
    public async Task Window_close_Save_all_that_fails_keeps_the_window_open()
    {
        await OpenAsync("a.pdf", "b.pdf");
        _factory.Created[0].IsDirty = true;
        _factory.Created[1].IsDirty = true;
        _dialogs.AllAnswers.Enqueue(SaveChoice.Save);
        _factory.SaveResults.Enqueue(true);
        _factory.SaveResults.Enqueue(false);

        Assert.False(await _tabs.CloseWindowAsync());

        Assert.Equal(2, _tabs.Count);
        Assert.False(_factory.Created[0].IsDirty); // what was saved stays saved
        Assert.True(_factory.Created[1].IsDirty);
        Assert.All(_factory.Created, s => Assert.Equal(0, s.DisposeCount));
    }

    [Theory]
    [InlineData(SaveChoice.Discard, true)]
    [InlineData(SaveChoice.Cancel, false)]
    public async Task Window_close_Save_nothing_or_Cancel(SaveChoice answer, bool closes)
    {
        await OpenAsync("a.pdf", "b.pdf");
        _factory.Created[0].IsDirty = true;
        _factory.Created[1].IsDirty = true;
        _dialogs.AllAnswers.Enqueue(answer);

        Assert.Equal(closes, await _tabs.CloseWindowAsync());

        Assert.Equal(closes ? 0 : 2, _tabs.Count);
        Assert.Empty(_factory.Saved);
        Assert.All(_factory.Created, s => Assert.Equal(closes ? 1 : 0, s.DisposeCount));
    }

    [Fact]
    public async Task Window_close_with_running_work_asks_first()
    {
        await OpenAsync("a.pdf", "b.pdf");
        _factory.Created[0].IsBusy = true;
        _dialogs.CancelWorkAnswer = false;

        Assert.False(await _tabs.CloseWindowAsync());
        Assert.Equal(2, _tabs.Count);

        _dialogs.CancelWorkAnswer = true;
        Assert.True(await _tabs.CloseWindowAsync());
        Assert.Equal(1, _factory.Created[0].CancelCount);
    }

    // ---------------------------------------------------------------- order and keyboard navigation

    [Fact]
    public async Task Move_changes_the_order_and_keeps_the_active_tab()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf", "c.pdf");
        _tabs.Activate(tabs[0]);
        var changed = 0;
        _tabs.TabsChanged += (_, _) => changed++;

        Assert.True(_tabs.Move(tabs[0], 2));
        Assert.False(_tabs.Move(tabs[0], 2)); // already there
        Assert.True(_tabs.Move(tabs[2], -5)); // clamped

        Assert.Equal(new[] { "c.pdf", "b.pdf", "a.pdf" }, Names);
        Assert.Same(tabs[0], _tabs.ActiveTab);
        Assert.Equal(2, changed);
    }

    [Fact]
    public async Task Next_and_previous_cycle()
    {
        await OpenAsync("a.pdf", "b.pdf", "c.pdf");

        _tabs.ActivateNext();
        Assert.Equal("a.pdf", _tabs.ActiveTab!.DisplayName); // after the last: the first
        _tabs.ActivatePrevious();
        Assert.Equal("c.pdf", _tabs.ActiveTab!.DisplayName); // before the first: the last
        _tabs.ActivatePrevious();
        Assert.Equal("b.pdf", _tabs.ActiveTab!.DisplayName);
    }

    [Fact]
    public async Task ActivateAt_and_ActivateLast()
    {
        await OpenAsync("a.pdf", "b.pdf", "c.pdf");

        Assert.True(_tabs.ActivateAt(0));
        Assert.Equal("a.pdf", _tabs.ActiveTab!.DisplayName);
        Assert.False(_tabs.ActivateAt(7)); // Ctrl+8 without an 8th tab
        Assert.Equal("a.pdf", _tabs.ActiveTab!.DisplayName);
        Assert.True(_tabs.ActivateLast());
        Assert.Equal("c.pdf", _tabs.ActiveTab!.DisplayName);
    }

    [Fact]
    public void Navigation_without_tabs_does_nothing()
    {
        Assert.False(_tabs.ActivateNext());
        Assert.False(_tabs.ActivateLast());
        Assert.Null(_tabs.ActiveTab);
    }

    // ---------------------------------------------------------------- state, detach, dispose once

    [Fact]
    public async Task Dirty_change_raises_TabStateChanged()
    {
        var tabs = await OpenAsync("a.pdf");
        var changed = new List<DocumentTab<FakeSession>>();
        _tabs.TabStateChanged += (_, t) => changed.Add(t);

        _factory.Created[0].IsDirty = true;

        Assert.Equal(new[] { tabs[0] }, changed);
        Assert.True(tabs[0].IsDirty);
    }

    [Fact]
    public async Task Detach_removes_without_disposing_and_Add_takes_a_session_in()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf");
        var other = new TabManager<FakeSession>(_factory, _dialogs);

        var session = _tabs.Detach(tabs[1]);
        other.Add(session!);

        Assert.Equal(new[] { "a.pdf" }, Names);
        Assert.Equal(0, session!.DisposeCount);
        Assert.Same(session, other.ActiveSession);

        // The detached tab no longer reports the session's changes to the old window.
        var changed = 0;
        _tabs.TabStateChanged += (_, _) => changed++;
        session.IsDirty = true;
        Assert.Equal(0, changed);
    }

    [Fact]
    public async Task CanDetach_only_for_a_loaded_tab_of_this_window_without_running_work()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf");
        _factory.Pending["big.pdf"] = new TaskCompletionSource<FakeSession>();
        _ = _tabs.OpenAsync(Doc("big.pdf"));
        var loading = _tabs.ActiveTab!;
        var other = new TabManager<FakeSession>(_factory, _dialogs);

        Assert.True(_tabs.CanDetach(tabs[0]));
        Assert.False(_tabs.CanDetach(loading));
        _factory.Created[1].IsBusy = true; // saving or printing
        Assert.False(_tabs.CanDetach(tabs[1]));
        Assert.False(other.CanDetach(tabs[0]));
        _factory.Created[1].IsBusy = false;
        Assert.True(_tabs.CanDetach(tabs[1]));
    }

    [Fact]
    public async Task Attach_inserts_at_the_position_activates_and_allows_the_same_file_twice()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf");
        var other = new TabManager<FakeSession>(_factory, _dialogs);
        await other.OpenAsync(Doc("x.pdf"));
        await other.OpenAsync(Doc("a.pdf")); // the same file as an independent session there

        var moved = _tabs.Detach(tabs[0])!;
        var tab = other.Attach(moved, 1);

        Assert.Equal(new[] { "x.pdf", "a.pdf", "a.pdf" }, other.Tabs.Select(t => t.DisplayName));
        Assert.Same(tab, other.ActiveTab);
        Assert.Same(moved, other.ActiveSession);
        Assert.Equal(1, other.IndexOf(tab));
        Assert.Equal(0, moved.DisposeCount);
        Assert.Equal(new[] { "b.pdf" }, Names);
    }

    [Theory]
    [InlineData(0, "b.pdf")] // first: right neighbor
    [InlineData(1, "c.pdf")] // middle: right neighbor
    [InlineData(2, "b.pdf")] // last: left neighbor
    public async Task Detaching_the_active_tab_activates_right_else_left_neighbor_and_disposes_nothing(int index, string expected)
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf", "c.pdf");
        _tabs.Activate(tabs[index]);
        var session = _factory.Created[index];
        var events = new List<(FakeSession? Previous, FakeSession? Current, int Count)>();
        _tabs.ActiveSessionChanged += (_, e) => events.Add((e.Previous, e.Current, _tabs.Count));

        Assert.Same(session, _tabs.Detach(tabs[index]));

        Assert.Equal(expected, _tabs.ActiveTab!.DisplayName);
        Assert.Equal(2, _tabs.Count);
        var switched = Assert.Single(events);
        Assert.Same(session, switched.Previous); // the views let go of it …
        Assert.Equal(3, switched.Count); // … while it is still a tab here, before it leaves
        Assert.All(_factory.Created, s => Assert.Equal(0, s.DisposeCount));
    }

    [Fact]
    public async Task Detaching_an_inactive_tab_keeps_the_active_one()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf", "c.pdf");
        _tabs.Activate(tabs[2]);
        var switches = 0;
        _tabs.ActiveSessionChanged += (_, _) => switches++;

        _tabs.Detach(tabs[0]);

        Assert.Same(tabs[2], _tabs.ActiveTab);
        Assert.Equal(0, switches);
    }

    [Theory]
    [InlineData(-5, new[] { "moved.pdf", "x.pdf", "y.pdf" })]
    [InlineData(0, new[] { "moved.pdf", "x.pdf", "y.pdf" })]
    [InlineData(1, new[] { "x.pdf", "moved.pdf", "y.pdf" })]
    [InlineData(2, new[] { "x.pdf", "y.pdf", "moved.pdf" })]
    [InlineData(99, new[] { "x.pdf", "y.pdf", "moved.pdf" })]
    public async Task Attach_puts_the_tab_at_the_insertion_position(int index, string[] expected)
    {
        await OpenAsync("moved.pdf");
        var target = new TabManager<FakeSession>(_factory, _dialogs);
        await target.OpenAsync(Doc("x.pdf"));
        await target.OpenAsync(Doc("y.pdf"));
        target.ActivateAt(0);

        var session = _tabs.Detach(_tabs.Tabs[0])!;
        target.Attach(session, index);

        Assert.Equal(expected, target.Tabs.Select(t => t.DisplayName));
        Assert.Same(session, target.ActiveSession);
    }

    [Fact]
    public async Task The_last_tab_leaving_leaves_an_empty_window_that_closes_without_questions()
    {
        var tabs = await OpenAsync("a.pdf");
        _factory.Created[0].IsDirty = true;
        FakeSession? shown = _factory.Created[0];
        _tabs.ActiveSessionChanged += (_, e) => shown = e.Current;

        var session = _tabs.Detach(tabs[0])!;

        Assert.Equal(0, _tabs.Count);
        Assert.Null(_tabs.ActiveTab);
        Assert.Null(shown);
        Assert.True(await _tabs.CloseWindowAsync());
        Assert.Empty(_dialogs.Asked); // the changed document is no longer this window's
        Assert.Empty(_dialogs.AskedAll);
        Assert.Equal(0, session.DisposeCount);
    }

    [Fact]
    public async Task A_loading_tab_cannot_be_detached()
    {
        _factory.Pending["big.pdf"] = new TaskCompletionSource<FakeSession>();
        _ = _tabs.OpenAsync(Doc("big.pdf"));
        var loading = _tabs.ActiveTab!;

        Assert.Null(_tabs.Detach(loading));
        Assert.Equal(1, _tabs.Count);
        _factory.Complete("big.pdf");
    }

    [Fact]
    public async Task A_session_moved_back_and_forth_is_disposed_once_by_the_window_that_closes_it()
    {
        await OpenAsync("a.pdf", "b.pdf");
        var other = new TabManager<FakeSession>(_factory, _dialogs);
        var session = _factory.Created[0];

        for (var i = 0; i < 3; i++)
        {
            other.Attach(_tabs.Detach(_tabs.FindTab(session)!)!, 0);
            _tabs.Attach(other.Detach(other.FindTab(session)!)!, 1);
        }

        other.Attach(_tabs.Detach(_tabs.FindTab(session)!)!, 0);
        await _tabs.CloseWindowAsync();
        Assert.Equal(0, session.DisposeCount);
        await other.CloseWindowAsync();

        Assert.Equal(1, session.DisposeCount);
        Assert.All(_factory.Created, s => Assert.Equal(1, s.DisposeCount));
    }

    [Fact]
    public async Task The_dirty_marker_follows_the_session_into_its_new_window()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf");
        var other = new TabManager<FakeSession>(_factory, _dialogs);
        var oldWindow = new List<string>();
        var newWindow = new List<string>();
        _tabs.TabStateChanged += (_, t) => oldWindow.Add(t.DisplayName);
        other.TabStateChanged += (_, t) => newWindow.Add(t.DisplayName);

        var moved = other.Attach(_tabs.Detach(tabs[0])!, 0);
        _factory.Created[0].IsDirty = true;

        Assert.True(moved.IsDirty);
        Assert.Equal(new[] { "a.pdf" }, newWindow);
        Assert.Empty(oldWindow);
    }

    [Fact]
    public async Task Every_closed_session_is_disposed_exactly_once()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf", "c.pdf", "d.pdf", "e.pdf");

        var first = _tabs.CloseAsync(tabs[0]);
        var again = _tabs.CloseAsync(tabs[0]); // second request while the first runs
        await Task.WhenAll(first, again);
        await _tabs.CloseRightOfAsync(tabs[3]);
        await _tabs.CloseOthersAsync(tabs[2]);
        await _tabs.CloseWindowAsync();
        await _tabs.CloseAllAsync();

        Assert.All(_factory.Created, s => Assert.Equal(1, s.DisposeCount));
    }
}
