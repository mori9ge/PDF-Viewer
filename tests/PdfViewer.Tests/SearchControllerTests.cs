using PdfViewer.Core.Search;
using PdfViewer.Core.Sessions;

namespace PdfViewer.Tests;

/// <summary>
/// The search popup logic (phase J2.7): debounce with a manual clock, cancellation on new input, incremental results and
/// the jump to the first hit after the reading position, counter and cycling, closing and restoring the last query, tab
/// switches. Background searches run for real (thread pool); their results reach the "UI thread" when the test drains
/// the <see cref="ManualDispatcher"/>.
/// </summary>
public sealed class SearchControllerTests : IDisposable
{
    private readonly ManualTimeProvider _time = new();
    private readonly ManualDispatcher _ui = new();
    private readonly SearchController _search;
    private readonly MemorySearchSource _doc = new("Haus am See", "kein haus hier", "das Haus und noch ein Haus", "Hausboot");
    private readonly RecordingSearchTarget _view;

    public SearchControllerTests()
    {
        _search = new SearchController(_time, _ui.Post);
        _view = new RecordingSearchTarget(_doc);
        _search.Attach(_view);
    }

    public void Dispose() => _search.Dispose();

    private async Task SettleAsync()
    {
        for (var i = 0; i < 5000; i++)
        {
            _ui.Drain();
            if (!_search.IsRunning && !_search.IsPending)
            {
                return;
            }

            await Task.Delay(1);
        }

        throw new TimeoutException("search did not finish");
    }

    private async Task OpenAndSearchAsync(string query)
    {
        _search.Open();
        _search.SetQuery(query);
        _time.Advance(SearchController.DebounceDelay);
        await SettleAsync();
    }

    // ---------------------------------------------------------------- debounce

    [Fact]
    public void Debounce_is_between_150_and_250_ms()
    {
        Assert.InRange(SearchController.DebounceMilliseconds, 150, 250);
    }

    [Fact]
    public async Task Typing_searches_only_after_the_pause()
    {
        _search.Open();
        _search.SetQuery("Ha");
        _time.Advance(TimeSpan.FromMilliseconds(120));
        _search.SetQuery("Hau");
        _time.Advance(TimeSpan.FromMilliseconds(120));
        _search.SetQuery("Haus");
        _time.Advance(TimeSpan.FromMilliseconds(SearchController.DebounceMilliseconds - 1));
        _ui.Drain();

        Assert.True(_search.IsPending);
        Assert.False(_search.IsRunning);
        Assert.Empty(_doc.Requested);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        _ui.Drain();
        Assert.False(_search.IsPending);
        Assert.True(_search.IsRunning || _search.Results!.IsComplete);

        await SettleAsync();
        Assert.Equal("Haus", _search.Results!.Query);
        Assert.Equal(5, _search.Results.Count);
    }

    [Fact]
    public async Task Timer_firing_before_the_due_time_still_searches_after_the_rest()
    {
        var early = new EarlyTimerTimeProvider(_time);
        using var search = new SearchController(early, _ui.Post);
        search.Attach(_view);
        search.Open();
        search.SetQuery("Haus");

        early.FireNow(); // a system timer that fires shortly before the clock reaches the due time
        _ui.Drain();
        Assert.True(search.IsPending);

        _time.Advance(SearchController.DebounceDelay);
        for (var i = 0; i < 5000 && (search.IsPending || search.IsRunning); i++)
        {
            _ui.Drain();
            await Task.Delay(1);
        }

        Assert.Equal(5, search.Results!.Count);
    }

    /// <summary>Uses the manual clock, but keeps the timer callback so the test can fire it early.</summary>
    private sealed class EarlyTimerTimeProvider : TimeProvider
    {
        private readonly ManualTimeProvider _clock;
        private TimerCallback? _callback;

        public EarlyTimerTimeProvider(ManualTimeProvider clock) => _clock = clock;

        public override DateTimeOffset GetUtcNow() => _clock.GetUtcNow();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _callback = callback;
            return _clock.CreateTimer(callback, state, dueTime, period);
        }

        public void FireNow() => _callback!(null);
    }

    [Fact]
    public async Task Enter_during_the_pause_searches_at_once()
    {
        _search.Open();
        _search.SetQuery("haus");

        _search.Next();
        await SettleAsync();

        Assert.Equal(5, _search.Results!.Count);
        Assert.Equal(0, _search.Results.CurrentIndex); // the search's own jump, not one further
    }

    [Fact]
    public async Task One_character_is_not_searched()
    {
        _search.Open();
        _search.SetQuery("H");
        _time.Advance(TimeSpan.FromSeconds(1));
        await SettleAsync();

        Assert.Null(_search.Results);
        Assert.Empty(_doc.Requested);
        Assert.Equal(SearchStatus.TooShort, _search.StatusText);
    }

    // ---------------------------------------------------------------- cancellation

    [Fact]
    public async Task New_input_cancels_the_running_search_at_once()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _doc.Gate = (_, ct) => gate.Task.WaitAsync(ct);
        _search.Open();
        _search.SetQuery("Haus");
        _time.Advance(SearchController.DebounceDelay);
        _ui.Drain();
        for (var i = 0; i < 1000 && _doc.Requested.IsEmpty; i++)
        {
            await Task.Delay(1);
        }

        var running = _doc.LastToken;
        Assert.False(running.IsCancellationRequested);

        _search.SetQuery("Hausb");

        Assert.True(running.IsCancellationRequested); // synchronously, before the debounce of the new input
        Assert.False(_search.IsRunning);

        _doc.Gate = null;
        gate.SetResult();
        _time.Advance(SearchController.DebounceDelay);
        await SettleAsync();
        Assert.Equal("Hausb", _search.Results!.Query);
        Assert.Single(_search.Results.Hits);
    }

    [Fact]
    public async Task Results_of_a_canceled_search_are_ignored()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _doc.Gate = (page, _) => page == 3 ? gate.Task : Task.CompletedTask; // the old search finishes late, ignoring its token
        _search.Open();
        _search.SetQuery("Hausboot");
        _time.Advance(SearchController.DebounceDelay);
        _ui.Drain();
        for (var i = 0; i < 1000 && !_doc.Requested.Contains(3); i++)
        {
            await Task.Delay(1);
        }

        _search.SetQuery("See");
        _doc.Gate = null;
        gate.SetResult();
        _time.Advance(SearchController.DebounceDelay);
        await SettleAsync();

        Assert.Equal("See", _search.Results!.Query);
        Assert.All(_search.Results.Hits, h => Assert.Equal(0, h.Page));
    }

    // ---------------------------------------------------------------- incremental results, jump, order

    [Fact]
    public async Task Hits_appear_page_by_page_and_the_first_hit_after_the_reading_position_is_shown_at_once()
    {
        var released = new SemaphoreSlim(0);
        _doc.Gate = (_, ct) => released.WaitAsync(ct);
        _view.Origin = new SearchOrigin(2); // the view shows page 3
        _search.Open();
        _search.SetQuery("haus");
        _time.Advance(SearchController.DebounceDelay);
        _ui.Drain();

        released.Release(); // page 2 only
        for (var i = 0; i < 1000 && _search.Results!.PagesSearched == 0; i++)
        {
            await Task.Delay(1);
            _ui.Drain();
        }

        Assert.Equal(1, _search.Results!.PagesSearched);
        Assert.Equal(2, _search.Results.Count);
        Assert.Equal(new SearchHit(2, 4, 8), _search.Results.Current);
        Assert.Equal(_search.Results.Current, Assert.Single(_view.Revealed));
        Assert.Same(_search.Results, _view.Shown);
        Assert.Equal("1 / 2 …", _search.StatusText);

        released.Release(3);
        await SettleAsync();
        Assert.Equal(new[] { 2, 3, 0, 1 }, _doc.Requested);
        Assert.Equal(5, _search.Results.Count);
        Assert.Equal("3 / 5", _search.StatusText); // the hits of pages 0 and 1 were inserted in front
        Assert.Single(_view.Revealed); // no further jump
    }

    [Fact]
    public async Task Next_and_previous_cycle_and_reveal()
    {
        await OpenAndSearchAsync("haus");
        _view.Revealed.Clear();

        for (var i = 0; i < 5; i++)
        {
            _search.Next();
        }

        Assert.Equal(0, _search.Results!.CurrentIndex); // around once
        _search.Previous();
        Assert.Equal(4, _search.Results.CurrentIndex);
        Assert.Equal("5 / 5", _search.StatusText);
        Assert.Equal(6, _view.Revealed.Count);
        Assert.Equal(new SearchHit(3, 0, 4), _view.Revealed[^1]);
    }

    [Fact]
    public async Task No_hits_shows_the_message_and_the_red_field()
    {
        await OpenAndSearchAsync("Garage");

        Assert.Equal(SearchStatus.NoMatches, _search.StatusText);
        Assert.True(_search.IsNoMatch);
        Assert.Empty(_view.Revealed);
    }

    [Fact]
    public async Task Match_case_searches_again_at_once()
    {
        await OpenAndSearchAsync("haus");
        Assert.Equal(5, _search.Results!.Count);

        _search.SetMatchCase(true);
        await SettleAsync();

        Assert.Equal(1, _search.Results!.Count); // only "haus" on page 2
        _search.SetQuery("Haus");
        _time.Advance(SearchController.DebounceDelay);
        await SettleAsync();
        Assert.Equal(4, _search.Results!.Count);
    }

    [Fact]
    public async Task Hit_limit_is_shown_with_a_plus()
    {
        using var search = new SearchController(_time, _ui.Post) { MaxHits = 3 };
        var view = new RecordingSearchTarget(_doc);
        search.Attach(view);
        search.Open();
        search.SetQuery("haus");
        search.SearchNow();
        for (var i = 0; i < 5000 && search.IsRunning; i++)
        {
            _ui.Drain();
            await Task.Delay(1);
        }

        Assert.Equal(3, search.Results!.Count);
        Assert.True(search.Results.LimitReached);
        Assert.Equal("1 / 3+", search.StatusText);
    }

    // ---------------------------------------------------------------- closing, reopening, tabs

    [Fact]
    public async Task Closing_hides_the_hits_and_reopening_restores_and_searches_the_last_query()
    {
        await OpenAndSearchAsync("Haus");
        _search.Close();

        Assert.False(_search.IsOpen);
        Assert.Null(_view.Shown);
        Assert.Null(_search.Results);
        Assert.Equal("Haus", _search.LastQuery);

        var requested = _doc.Requested.Count;
        Assert.True(_search.Open());
        Assert.Equal("Haus", _search.Query);
        Assert.True(_search.IsRunning); // immediately, no debounce
        await SettleAsync();
        Assert.Equal(5, _search.Results!.Count);
        Assert.True(_doc.Requested.Count > requested);
        Assert.False(_search.Open()); // already open: the caller only focuses the field
    }

    [Fact]
    public async Task Last_query_is_the_searched_one_when_the_field_was_cleared()
    {
        await OpenAndSearchAsync("Haus");
        _search.SetQuery(string.Empty);
        _search.Close();

        _search.Open();

        Assert.Equal("Haus", _search.Query);
    }

    [Fact]
    public async Task Tab_switch_with_the_popup_open_searches_the_new_document_and_keeps_the_old_hits()
    {
        await OpenAndSearchAsync("Haus");
        _search.Next();
        var keptA = _search.Detach();
        Assert.Null(_view.Shown);

        var docB = new MemorySearchSource("noch ein Haus", "Haus");
        var viewB = new RecordingSearchTarget(docB);
        _search.Attach(viewB, SearchState.Empty);
        await SettleAsync();
        Assert.Equal(2, _search.Results!.Count);
        Assert.Same(_search.Results, viewB.Shown);

        // Back to A: the complete search of A is shown at once, with its current hit, without searching.
        var keptB = _search.Detach();
        var requested = _doc.Requested.Count;
        _search.Attach(_view, keptA);
        Assert.False(_search.IsRunning);
        Assert.Equal(requested, _doc.Requested.Count);
        Assert.Equal(1, _search.Results!.CurrentIndex);
        Assert.Equal("2 / 5", _search.StatusText);
        Assert.Equal("Haus", keptB.Query);
    }

    [Fact]
    public async Task Kept_search_for_another_query_is_searched_again()
    {
        await OpenAndSearchAsync("Haus");
        var kept = _search.Detach();
        _search.SetQuery("See");
        _search.Attach(_view, kept);

        Assert.True(_search.IsRunning);
        await SettleAsync();
        Assert.Equal("See", _search.Results!.Query);
    }

    [Fact]
    public async Task A_torn_off_window_takes_the_popup_over_and_shows_the_tabs_kept_hits_without_searching()
    {
        await OpenAndSearchAsync("Haus");
        _search.Next();
        var kept = _search.Detach(); // the tab leaves this window

        using var other = new SearchController(_time, _ui.Post);
        other.CopyQueryFrom(_search);
        Assert.True(other.IsOpen);
        Assert.Equal("Haus", other.Query);
        Assert.False(other.IsPending);
        Assert.Null(other.Results);

        var requested = _doc.Requested.Count;
        var view = new RecordingSearchTarget(_doc);
        other.Attach(view, kept);

        Assert.False(other.IsRunning);
        Assert.Equal(requested, _doc.Requested.Count);
        Assert.Equal("2 / 5", other.StatusText);
        Assert.Same(other.Results, view.Shown);
    }

    [Fact]
    public async Task A_torn_off_window_of_a_closed_popup_keeps_only_the_last_query()
    {
        await OpenAndSearchAsync("Haus");
        _search.SetMatchCase(true);
        await SettleAsync();
        _search.Close();

        using var other = new SearchController(_time, _ui.Post);
        other.CopyQueryFrom(_search);
        other.Attach(new RecordingSearchTarget(_doc), _search.Detach());

        Assert.False(other.IsOpen);
        Assert.True(other.MatchCase);
        Assert.Null(other.Results);
        other.Open();
        Assert.Equal("Haus", other.Query);
    }

    [Fact]
    public async Task Attaching_with_the_popup_closed_shows_nothing()
    {
        await OpenAndSearchAsync("Haus");
        var kept = _search.Detach();
        _search.Close();

        _search.Attach(_view, kept);

        Assert.Null(_view.Shown);
        Assert.Null(_search.Results);
    }

    [Fact]
    public async Task Search_after_a_page_change_runs_again()
    {
        await OpenAndSearchAsync("Haus");
        var before = _doc.Requested.Count;

        _search.SearchNow();
        await SettleAsync();

        Assert.True(_doc.Requested.Count > before);
        Assert.Equal(5, _search.Results!.Count);
    }

    [Fact]
    public async Task Idle_task_completes_when_the_search_is_done()
    {
        _search.Open();
        _search.SetQuery("Haus");
        var idle = _search.WhenIdleAsync();
        Assert.False(idle.IsCompleted);

        _time.Advance(SearchController.DebounceDelay);
        await SettleAsync();

        await idle.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(_search.WhenIdleAsync().IsCompleted);
    }
}
