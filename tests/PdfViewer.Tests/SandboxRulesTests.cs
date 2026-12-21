using PdfViewer.Core.Sandbox;

namespace PdfViewer.Tests;

/// <summary>The rules around a PDF worker (decisions 165, 168): order and cancellation of work, time limits, restarts, memory.</summary>
public sealed class SandboxRulesTests
{
    // ---------------------------------------------------------------- order of work

    [Fact]
    public void Tiles_in_view_go_first_then_in_order_of_arrival()
    {
        var work = new PendingWork();
        work.Add(1, new TextRequest(WorkPriority.Background, 0, 0, false));
        work.Add(2, new LinksRequest(WorkPriority.Normal, 0));
        work.Add(3, new LinksRequest(WorkPriority.Thumbnail, 0));
        work.Add(4, new LinksRequest(WorkPriority.Visible, 0));
        work.Add(5, new LinksRequest(WorkPriority.Visible, 0));
        Assert.Equal(new[] { 4, 5, 2, 3, 1 }, Enumerable.Range(0, 5).Select(_ => work.Take()!.RequestId));
    }

    [Fact]
    public void A_canceled_request_is_answered_next_and_never_runs()
    {
        var work = new PendingWork();
        work.Add(1, new LinksRequest(WorkPriority.Visible, 0));
        work.Add(2, new LinksRequest(WorkPriority.Background, 0));
        work.Cancel(2);
        var first = work.Take()!;
        Assert.Equal((2, true), (first.RequestId, first.IsCanceled));
        work.Finish(first);
        Assert.Equal(1, work.Take()!.RequestId);
        work.Cancel(2); // already answered
        work.Cancel(77); // never seen
        Assert.Equal(1, work.Count);
        work.Complete();
        Assert.Null(work.Take()); // the old entry of request 2 does not come back
    }

    [Fact]
    public void Canceling_a_running_request_reaches_its_token()
    {
        var work = new PendingWork();
        work.Add(1, new LinksRequest(WorkPriority.Visible, 0));
        var running = work.Take()!;
        Assert.False(running.Token.IsCancellationRequested);
        work.Cancel(1);
        Assert.True(running.Token.IsCancellationRequested);
    }

    [Fact]
    public void An_id_used_twice_breaks_the_protocol()
    {
        var work = new PendingWork();
        work.Add(1, new LinksRequest(WorkPriority.Visible, 0));
        Assert.Throws<WireFormatException>(() => work.Add(1, new LinksRequest(WorkPriority.Visible, 0)));
        work.Add(0, new ReleasePagesRequest()); // messages without an answer have no id
        work.Add(0, new ReleasePagesRequest());
    }

    [Fact]
    public async Task Whoever_waits_for_work_gets_it_or_the_end()
    {
        var work = new PendingWork();
        var waiting = Task.Run(work.Take);
        work.Add(1, new LinksRequest(WorkPriority.Visible, 0));
        Assert.Equal(1, (await waiting.WaitAsync(TimeSpan.FromSeconds(30)))!.RequestId);
        var end = Task.Run(work.Take);
        work.Complete();
        Assert.Null(await end.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    // ---------------------------------------------------------------- time limits

    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void A_worker_is_stuck_when_nothing_comes_back_while_requests_wait()
    {
        var dog = new WorkerWatchdog();
        Assert.False(dog.IsExpired(S(1)));
        dog.OnSent(1, WorkerMessage.Render, S(2));
        for (var t = 3; t <= 62; t++)
        {
            Assert.False(dog.IsExpired(S(t)));
        }

        Assert.True(dog.IsExpired(S(62.5)));
    }

    [Fact]
    public void Every_answer_starts_the_time_anew_and_an_idle_worker_never_expires()
    {
        var dog = new WorkerWatchdog();
        dog.OnSent(1, WorkerMessage.Render, S(0));
        dog.OnSent(2, WorkerMessage.Render, S(0));
        Check(dog, 1, 50);
        dog.OnAnswered(1, S(50)); // the second one waited for the first
        Check(dog, 51, 105);
        dog.OnAnswered(2, S(105));
        Check(dog, 106, 400); // idle
        dog.OnSent(3, WorkerMessage.Text, S(400));
        Check(dog, 401, 459);
        Assert.True(dog.IsExpired(S(461)));

        static void Check(WorkerWatchdog dog, int from, int to)
        {
            for (var t = from; t <= to; t++)
            {
                Assert.False(dog.IsExpired(S(t)), $"at {t} s");
            }
        }
    }

    [Fact]
    public void Opening_may_take_longer_and_sleep_does_not_count()
    {
        var dog = new WorkerWatchdog();
        dog.OnSent(1, WorkerMessage.Open, S(0));
        dog.OnSent(2, WorkerMessage.Render, S(0)); // waits for the opening
        for (var t = 1; t <= 179; t++)
        {
            Assert.False(dog.IsExpired(S(t)));
        }

        Assert.False(dog.IsExpired(S(10_000))); // the computer slept
        Assert.False(dog.IsExpired(S(10_001)));
        Assert.True(dog.IsExpired(S(10_004)));
    }

    // ---------------------------------------------------------------- restarts

    [Fact]
    public void A_worker_is_replaced_once_and_then_the_user_decides()
    {
        var policy = new WorkerRestartPolicy();
        Assert.Equal(WorkerRecovery.Restart, policy.OnFailure(WorkerFailure.Crashed));
        Assert.Equal(WorkerRecovery.ShowError, policy.OnFailure(WorkerFailure.TimedOut));
        Assert.Equal(WorkerRecovery.ShowError, policy.OnFailure(WorkerFailure.Crashed));
        policy.OnReload();
        Assert.Equal(WorkerRecovery.Restart, policy.OnFailure(WorkerFailure.OutOfMemory));
        Assert.Equal(WorkerRecovery.ShowError, policy.OnFailure(WorkerFailure.OutOfMemory));
        Assert.Equal((5, WorkerFailure.OutOfMemory), (policy.Failures, policy.LastFailure!.Value));
    }

    [Theory]
    [InlineData(WorkerFailure.StartFailed)]
    [InlineData(WorkerFailure.InvalidResponse)]
    public void Some_failures_are_never_repeated_unasked(WorkerFailure failure) =>
        Assert.Equal(WorkerRecovery.ShowError, new WorkerRestartPolicy().OnFailure(failure));

    [Fact]
    public void Every_failure_has_a_message_that_promises_the_changes_are_kept()
    {
        foreach (var failure in Enum.GetValues<WorkerFailure>())
        {
            Assert.NotEmpty(WorkerFailureText.Title(failure));
            Assert.EndsWith("bleiben erhalten.", WorkerFailureText.Detail(failure), StringComparison.Ordinal);
            Assert.NotEmpty(WorkerFailureText.OpenFailed(failure));
        }
    }

    // ---------------------------------------------------------------- memory

    [Theory]
    [InlineData(1L << 30, 1L << 30)]
    [InlineData(4L << 30, 2L << 30)]
    [InlineData(8L << 30, 4L << 30)]
    [InlineData(64L << 30, 4L << 30)]
    [InlineData(0L, 1L << 30)]
    public void A_worker_gets_half_of_the_memory_within_limits(long physical, long expected) => Assert.Equal(expected, WorkerMemory.LimitFor(physical));

    [Fact]
    public void Close_to_the_limit_counts_as_out_of_memory()
    {
        Assert.True(WorkerMemory.LooksExhausted(95, 100));
        Assert.False(WorkerMemory.LooksExhausted(80, 100));
        Assert.False(WorkerMemory.LooksExhausted(5, 0));
    }
}
