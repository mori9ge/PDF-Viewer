using PdfViewer.Core.Sessions;

namespace PdfViewer.Tests;

/// <summary>
/// Phase J5.5: all tabs of a window into another one (<see cref="TabManager{TSession}.DetachAll"/>,
/// <see cref="TabManager{TSession}.AttachRange"/>, <see cref="TabManager{TSession}.TransferAllTo"/>) with fake sessions:
/// order, active tab, insertion position, nothing disposed, the source empty and asked to close, rollback.
/// </summary>
public partial class TabManagerTests
{
    private TabManager<FakeSession> NewWindow() => new(_factory, _dialogs);

    private static async Task<TabManager<FakeSession>> WindowWithAsync(TabManager<FakeSession> window, params string[] names)
    {
        foreach (var name in names)
        {
            await window.OpenAsync(Doc(name));
        }

        return window;
    }

    private static string[] NamesOf(TabManager<FakeSession> window) => window.Tabs.Select(t => t.DisplayName).ToArray();

    // ---------------------------------------------------------------- DetachAll

    [Fact]
    public async Task DetachAll_takes_every_tab_out_in_order_without_disposing_after_the_views_let_go()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf", "c.pdf");
        _tabs.Activate(tabs[1]);
        var events = new List<(FakeSession? Previous, FakeSession? Current, int Count)>();
        var changes = 0;
        _tabs.ActiveSessionChanged += (_, e) => events.Add((e.Previous, e.Current, _tabs.Count));
        _tabs.TabsChanged += (_, _) => changes++;

        var block = _tabs.DetachAll()!;

        Assert.Equal(new[] { "a.pdf", "b.pdf", "c.pdf" }, block.Sessions.Select(s => s.DisplayName));
        Assert.Equal(1, block.ActiveIndex);
        Assert.Equal(0, _tabs.Count);
        Assert.Null(_tabs.ActiveTab);
        var letGo = Assert.Single(events);
        Assert.Same(_factory.Created[1], letGo.Previous); // the view let go of the active document …
        Assert.Null(letGo.Current);
        Assert.Equal(3, letGo.Count); // … while all tabs were still here
        Assert.Equal(1, changes); // one step for the bar
        Assert.All(_factory.Created, s => Assert.Equal(0, s.DisposeCount));

        // The tabs no longer report the sessions' changes to this window.
        var reported = 0;
        _tabs.TabStateChanged += (_, _) => reported++;
        _factory.Created[0].IsDirty = true;
        Assert.Equal(0, reported);
    }

    [Fact]
    public async Task DetachAll_is_refused_as_a_whole_while_one_tab_may_not_leave()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf", "c.pdf");
        _factory.Created[2].IsBusy = true; // being saved or printed

        Assert.False(_tabs.CanDetachAll);
        Assert.Null(_tabs.DetachAll());
        Assert.Equal(new[] { "a.pdf", "b.pdf", "c.pdf" }, Names);
        Assert.Same(tabs[2], _tabs.ActiveTab);

        _factory.Created[2].IsBusy = false;
        _factory.Pending["big.pdf"] = new TaskCompletionSource<FakeSession>();
        _ = _tabs.OpenAsync(Doc("big.pdf")); // still loading: no session yet

        Assert.False(_tabs.CanDetachAll);
        Assert.Null(_tabs.DetachAll());
        Assert.Equal(4, _tabs.Count);
    }

    [Fact]
    public void An_empty_window_has_nothing_to_give_away()
    {
        Assert.False(_tabs.CanDetachAll);
        Assert.Null(_tabs.DetachAll());
        Assert.Equal(TabTransferOutcome.Refused, _tabs.TransferAllTo(NewWindow(), 0).Outcome);
    }

    // ---------------------------------------------------------------- AttachRange

    [Theory]
    [InlineData(-3, new[] { "a.pdf", "b.pdf", "c.pdf", "x.pdf", "y.pdf" })]
    [InlineData(0, new[] { "a.pdf", "b.pdf", "c.pdf", "x.pdf", "y.pdf" })]
    [InlineData(1, new[] { "x.pdf", "a.pdf", "b.pdf", "c.pdf", "y.pdf" })]
    [InlineData(2, new[] { "x.pdf", "y.pdf", "a.pdf", "b.pdf", "c.pdf" })]
    [InlineData(99, new[] { "x.pdf", "y.pdf", "a.pdf", "b.pdf", "c.pdf" })]
    public async Task AttachRange_inserts_the_block_adjacent_in_its_order(int index, string[] expected)
    {
        await OpenAsync("a.pdf", "b.pdf", "c.pdf");
        var target = await WindowWithAsync(NewWindow(), "x.pdf", "y.pdf");
        var block = _tabs.DetachAll()!;

        var added = target.AttachRange(block, index);

        Assert.Equal(expected, NamesOf(target));
        Assert.Equal(block.Sessions, added.Select(t => t.Session));
        Assert.Same(block.Sessions[2], target.ActiveSession); // c.pdf was active (opened last)
    }

    [Theory]
    [InlineData(0, "a.pdf")]
    [InlineData(2, "c.pdf")]
    [InlineData(-1, "a.pdf")] // no active tab known: the first of the block
    public async Task AttachRange_activates_the_tab_that_was_active_in_the_source(int activeIndex, string expected)
    {
        await OpenAsync("a.pdf", "b.pdf", "c.pdf");
        var target = await WindowWithAsync(NewWindow(), "x.pdf");
        var block = _tabs.DetachAll()! with { ActiveIndex = activeIndex };
        var shown = new List<FakeSession?>();
        target.ActiveSessionChanged += (_, e) => shown.Add(e.Current);

        target.AttachRange(block, 1);

        Assert.Equal(expected, target.ActiveTab!.DisplayName);
        Assert.Equal(expected, Assert.Single(shown)!.DisplayName); // one tab switch, directly to it
    }

    [Fact]
    public async Task A_closed_window_takes_no_block()
    {
        await OpenAsync("a.pdf");
        var target = await WindowWithAsync(NewWindow(), "x.pdf");
        Assert.True(await target.CloseWindowAsync());
        var block = _tabs.DetachAll()!;

        Assert.True(target.IsClosed);
        Assert.Throws<InvalidOperationException>(() => target.AttachRange(block, 0));
    }

    // ---------------------------------------------------------------- TransferAllTo

    [Fact]
    public async Task TransferAllTo_moves_all_tabs_as_a_block_keeps_the_active_one_and_asks_the_source_to_close()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf", "c.pdf");
        _tabs.Activate(tabs[1]);
        _factory.Created[1].IsDirty = true;
        var target = await WindowWithAsync(NewWindow(), "x.pdf", "y.pdf");
        var closeRequests = 0;
        _tabs.CloseRequested += (_, _) => closeRequests++;
        var sessions = _factory.Created.Take(3).ToList();

        var result = _tabs.TransferAllTo(target, 1);

        Assert.Equal(new TabTransferResult(TabTransferOutcome.Moved, 3, null), result);
        Assert.Equal(new[] { "x.pdf", "a.pdf", "b.pdf", "c.pdf", "y.pdf" }, NamesOf(target));
        Assert.Same(sessions[1], target.ActiveSession);
        Assert.True(target.ActiveTab!.IsDirty); // the dirty marker came along
        Assert.Equal(sessions, target.Sessions.Skip(1).Take(3));
        Assert.Equal(0, _tabs.Count);
        Assert.Null(_tabs.ActiveTab);
        Assert.Equal(1, closeRequests);
        Assert.All(_factory.Created, s => Assert.Equal(0, s.DisposeCount));

        // The emptied source closes without a question; the target owns the sessions from now on.
        Assert.True(await _tabs.CloseWindowAsync());
        Assert.Empty(_dialogs.Asked);
        Assert.Empty(_dialogs.AskedAll);
        var reported = new List<string>();
        target.TabStateChanged += (_, t) => reported.Add(t.DisplayName);
        sessions[0].IsDirty = true;
        Assert.Equal(new[] { "a.pdf" }, reported);
    }

    [Theory]
    [InlineData(0, new[] { "a.pdf", "b.pdf", "x.pdf", "y.pdf", "z.pdf" })] // front
    [InlineData(2, new[] { "x.pdf", "y.pdf", "a.pdf", "b.pdf", "z.pdf" })] // middle
    [InlineData(3, new[] { "x.pdf", "y.pdf", "z.pdf", "a.pdf", "b.pdf" })] // end
    public async Task TransferAllTo_inserts_at_the_front_in_the_middle_and_at_the_end(int index, string[] expected)
    {
        await OpenAsync("a.pdf", "b.pdf");
        var target = await WindowWithAsync(NewWindow(), "x.pdf", "y.pdf", "z.pdf");

        Assert.Equal(TabTransferOutcome.Moved, _tabs.TransferAllTo(target, index).Outcome);

        Assert.Equal(expected, NamesOf(target));
        Assert.Equal("b.pdf", target.ActiveTab!.DisplayName);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(30)]
    public async Task TransferAllTo_keeps_the_order_of_2_to_30_tabs_at_every_position(int count)
    {
        var names = Enumerable.Range(1, count).Select(i => $"s{i:00}.pdf").ToArray();
        for (var index = 0; index <= 3; index++)
        {
            var source = await WindowWithAsync(NewWindow(), names);
            source.ActivateAt(count / 2);
            var target = await WindowWithAsync(NewWindow(), "t1.pdf", "t2.pdf", "t3.pdf");

            Assert.Equal(TabTransferOutcome.Moved, source.TransferAllTo(target, index).Outcome);

            var expected = new[] { "t1.pdf", "t2.pdf", "t3.pdf" }.Take(index).Concat(names).Concat(new[] { "t1.pdf", "t2.pdf", "t3.pdf" }.Skip(index));
            Assert.Equal(expected, NamesOf(target));
            Assert.Equal(names[count / 2], target.ActiveTab!.DisplayName);
            Assert.Equal(0, source.Count);
        }
    }

    [Fact]
    public async Task The_same_file_in_both_windows_stays_two_independent_sessions()
    {
        await OpenAsync("a.pdf", "b.pdf");
        var target = await WindowWithAsync(NewWindow(), "a.pdf");
        var there = target.Tabs[0];

        Assert.Equal(TabTransferOutcome.Moved, _tabs.TransferAllTo(target, 1).Outcome);

        Assert.Equal(new[] { "a.pdf", "a.pdf", "b.pdf" }, NamesOf(target));
        Assert.NotSame(target.Tabs[0].Session, target.Tabs[1].Session);
        Assert.Same(there, target.Find(Doc("a.pdf"))); // opening the file again finds the first tab
    }

    [Fact]
    public async Task TransferAllTo_is_refused_without_any_change_for_the_same_window_a_closed_target_and_busy_or_loading_tabs()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf");
        var closeRequests = 0;
        _tabs.CloseRequested += (_, _) => closeRequests++;
        var closed = await WindowWithAsync(NewWindow(), "x.pdf");
        Assert.True(await closed.CloseWindowAsync());
        var target = await WindowWithAsync(NewWindow(), "y.pdf");

        Assert.Equal(TabTransferOutcome.Refused, _tabs.TransferAllTo(_tabs, 0).Outcome);
        Assert.Equal(TabTransferOutcome.Refused, _tabs.TransferAllTo(closed, 0).Outcome);
        _factory.Created[0].IsBusy = true;
        Assert.Equal(TabTransferOutcome.Refused, _tabs.TransferAllTo(target, 0).Outcome);
        _factory.Created[0].IsBusy = false;

        Assert.Equal(new[] { "a.pdf", "b.pdf" }, Names);
        Assert.Same(tabs[1], _tabs.ActiveTab);
        Assert.Equal(new[] { "y.pdf" }, NamesOf(target));
        Assert.Equal(0, closeRequests);
    }

    [Fact]
    public async Task A_failure_while_the_target_takes_the_block_in_puts_everything_back()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf", "c.pdf");
        _tabs.Activate(tabs[1]);
        var moving = _factory.Created.Take(3).ToList();
        var target = await WindowWithAsync(NewWindow(), "x.pdf", "y.pdf");
        target.ActivateAt(0);
        var failure = new InvalidOperationException("the view failed");
        var thrown = false;
        target.ActiveSessionChanged += (_, e) =>
        {
            if (!thrown && e.Current is { } s && moving.Contains(s))
            {
                thrown = true;
                throw failure;
            }
        };
        var closeRequests = 0;
        _tabs.CloseRequested += (_, _) => closeRequests++;

        var result = _tabs.TransferAllTo(target, 1);

        Assert.Equal(TabTransferOutcome.RolledBack, result.Outcome);
        Assert.Same(failure, result.Error);
        Assert.Equal(new[] { "a.pdf", "b.pdf", "c.pdf" }, Names); // back, in order …
        Assert.Same(moving[1], _tabs.ActiveSession); // … with the same active tab
        Assert.Equal(new[] { "x.pdf", "y.pdf" }, NamesOf(target));
        Assert.Equal("x.pdf", target.ActiveTab!.DisplayName);
        Assert.Equal(0, closeRequests);
        Assert.All(_factory.Created, s => Assert.Equal(0, s.DisposeCount));

        // Nothing is left behind half: the sessions report to the source window only.
        var reported = 0;
        target.TabStateChanged += (_, _) => reported++;
        moving[0].IsDirty = true;
        Assert.Equal(0, reported);
        moving[0].IsDirty = false;

        // Everything is disposed exactly once when both windows close.
        Assert.True(await _tabs.CloseWindowAsync());
        Assert.True(await target.CloseWindowAsync());
        Assert.All(_factory.Created, s => Assert.Equal(1, s.DisposeCount));
    }

    [Fact]
    public async Task A_failure_while_the_source_lets_go_keeps_the_tabs_in_the_source()
    {
        var tabs = await OpenAsync("a.pdf", "b.pdf");
        var target = await WindowWithAsync(NewWindow(), "x.pdf");
        var thrown = false;
        _tabs.ActiveSessionChanged += (_, e) =>
        {
            if (!thrown && e.Current is null)
            {
                thrown = true;
                throw new InvalidOperationException("capturing the view state failed");
            }
        };

        var result = _tabs.TransferAllTo(target, 0);

        Assert.Equal(TabTransferOutcome.RolledBack, result.Outcome);
        Assert.Equal(new[] { "a.pdf", "b.pdf" }, Names);
        Assert.Same(tabs[1], _tabs.ActiveTab);
        Assert.Equal(new[] { "x.pdf" }, NamesOf(target));
    }

    [Fact]
    public async Task Moved_back_and_forth_every_session_is_disposed_once_by_the_window_that_closes_it()
    {
        await OpenAsync("a.pdf", "b.pdf");
        var second = await WindowWithAsync(NewWindow(), "x.pdf");
        var third = NewWindow();

        Assert.Equal(TabTransferOutcome.Moved, _tabs.TransferAllTo(second, 1).Outcome);
        Assert.Equal(TabTransferOutcome.Moved, second.TransferAllTo(third, 0).Outcome);
        Assert.Equal(new[] { "x.pdf", "a.pdf", "b.pdf" }, NamesOf(third));

        Assert.True(await _tabs.CloseWindowAsync());
        Assert.True(await second.CloseWindowAsync());
        Assert.All(_factory.Created, s => Assert.Equal(0, s.DisposeCount));
        Assert.True(await third.CloseWindowAsync());
        Assert.All(_factory.Created, s => Assert.Equal(1, s.DisposeCount));
    }
}
