using System.Net.Http;
using PdfViewer.App.Updates;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Updates;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decision 151: the update service with a fake source and a clock of the test, without network: found, up to date, errors,
/// a canceled download, the rhythm, and that a ready update is installed only when the policy allows it.
/// </summary>
[Collection(AppLogTestGroup.Name)]
public sealed class UpdateServiceTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task Found_is_downloaded_and_ready()
    {
        var client = new FakeClient { Next = () => "1.1.1" };
        using var service = new UpdateService(client, a => a());
        var seen = new List<UpdateStatus>();
        service.Changed += (_, _) => seen.Add(service.Status);

        await service.CheckNowAsync(); // the setting is off: the button works all the same

        Assert.Equal(new[] { UpdatePhase.Checking, UpdatePhase.Downloading, UpdatePhase.Ready }, seen.Select(s => s.Phase));
        Assert.Equal("1.1.1", service.Status.Version);
        Assert.Equal(1, client.Downloads);
        Assert.Equal(0, client.Installations); // ready is not installed

        await service.CheckNowAsync();
        Assert.Equal(1, client.Checks); // nothing to look for while one is ready
    }

    [Fact]
    public async Task Nothing_found_is_up_to_date()
    {
        var client = new FakeClient();
        using var service = new UpdateService(client, a => a());

        await service.CheckNowAsync();

        Assert.Equal(new UpdateStatus(UpdatePhase.Idle, UpdateOutcome.UpToDate), service.Status);
        Assert.Equal(0, client.Downloads);
        Assert.False(service.Finish(new UpdateSituation(), restart: false, Patience));
        Assert.Equal(0, client.Installations);
    }

    [Fact]
    public async Task Errors_are_silent_and_logged_without_content()
    {
        using var log = new LogCapture(LogPolicy.Release);
        var client = new FakeClient { Next = () => throw new HttpRequestException("https://example.org/geheim C:\\Users\\x", null, System.Net.HttpStatusCode.Forbidden) };
        using var service = new UpdateService(client, a => a());

        await service.CheckNowAsync();
        Assert.Equal(UpdateOutcome.CheckFailed, service.Status.Outcome);
        Assert.Empty(service.Status.StatusBarText);

        client.Next = () => "1.1.1";
        client.Download = _ => throw new System.IO.IOException("C:\\Users\\x\\paket");
        await service.CheckNowAsync();
        Assert.Equal(new UpdateStatus(UpdatePhase.Idle, UpdateOutcome.DownloadFailed, "1.1.1"), service.Status);
        Assert.False(service.Finish(new UpdateSituation(), restart: false, Patience));
        Assert.Equal(0, client.Installations);

        var text = log.Text();
        Assert.Contains("update: check failed: HttpRequestException (HTTP 403)", text, StringComparison.Ordinal);
        Assert.Contains("update: download failed: IOException", text, StringComparison.Ordinal);
        Assert.DoesNotContain("geheim", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Users", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_download_canceled_by_the_end_of_the_program_installs_nothing()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new FakeClient
        {
            Next = () => "1.1.1",
            Download = async ct =>
            {
                started.SetResult();
                await Task.Delay(Timeout.Infinite, ct);
            },
        };
        using var service = new UpdateService(client, a => a());
        var check = service.CheckNowAsync();
        await started.Task.WaitAsync(Patience);
        Assert.Equal(UpdatePhase.Downloading, service.Status.Phase);

        Assert.False(service.Finish(new UpdateSituation(), restart: false, Patience));

        await check.WaitAsync(Patience); // ended, without an exception
        Assert.Equal(UpdatePhase.Idle, service.Status.Phase);
        Assert.Equal(0, client.Installations);
    }

    [Fact]
    public async Task A_source_that_hangs_does_not_hold_up_the_end()
    {
        var hang = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new FakeClient { Next = () => "1.1.1", Download = _ => hang.Task };
        using var service = new UpdateService(client, a => a());
        var check = service.CheckNowAsync();

        Assert.False(service.Finish(new UpdateSituation(), restart: false, TimeSpan.FromMilliseconds(50)));

        hang.SetResult();
        await check.WaitAsync(Patience);
        Assert.Equal(0, client.Installations);
    }

    /// <summary>Every combination of work at the end: installed exactly when the policy says so.</summary>
    [Fact]
    public async Task Installing_follows_the_policy_in_every_situation()
    {
        var both = new[] { false, true };
        foreach (var work in from unsaved in new[] { 0, 2 }
                             from tasks in new[] { 0, 1 }
                             from dialog in both
                             from other in both
                             from ending in both
                             select new UpdateSituation { UnsavedDocuments = unsaved, RunningTasks = tasks, DialogOpen = dialog, OtherInstance = other, SessionEnding = ending })
        {
            var client = new FakeClient { Next = () => "1.1.1" };
            using var service = new UpdateService(client, a => a());
            await service.CheckNowAsync();

            var safe = work == new UpdateSituation();
            Assert.Equal(safe ? UpdateAction.ApplyNow : UpdateAction.ApplyOnExit, service.Decide(work).Action);
            Assert.Equal(0, client.Installations); // deciding installs nothing

            Assert.Equal(safe, service.Finish(work, restart: true, Patience));
            Assert.Equal(safe ? 1 : 0, client.Installations);
        }
    }

    [Fact]
    public async Task A_failing_installer_lets_the_program_end()
    {
        var client = new FakeClient { Next = () => "1.1.1", Install = () => throw new System.IO.FileNotFoundException("Update.exe") };
        using var service = new UpdateService(client, a => a());
        await service.CheckNowAsync();

        Assert.False(service.Finish(new UpdateSituation(), restart: false, Patience));
    }

    [Fact]
    public async Task Without_an_installation_nothing_is_looked_for()
    {
        using var service = new UpdateService(null, a => a()) { AutomaticCheck = true };
        service.Start();
        await service.CheckNowAsync();

        Assert.False(service.Installed);
        Assert.Same(UpdateStatus.Initial, service.Status);
        Assert.False(service.Finish(new UpdateSituation(), restart: true, Patience));
    }

    [Fact]
    public async Task A_package_from_an_earlier_run_is_ready_without_a_check()
    {
        var client = new FakeClient { Pending = "1.1.1" };
        using var service = new UpdateService(client, a => a()) { AutomaticCheck = true };
        service.Start();

        await Until(() => service.Status.Phase == UpdatePhase.Ready);

        Assert.Equal(0, client.Checks);
        Assert.True(service.Finish(new UpdateSituation(), restart: false, Patience));
        Assert.False(client.Restart);
    }

    /// <summary>Decision 157: the answer belongs to one run of the program; the package waits for the next one.</summary>
    [Fact]
    public async Task Remind_me_later_keeps_the_package_and_the_next_start_asks_again()
    {
        var client = new FakeClient { Pending = "1.1.1" };
        using (var service = new UpdateService(client, a => a()))
        {
            service.SetAnswer(UpdateAnswer.Later);
            Assert.Same(UpdateStatus.Initial, service.Status); // nothing ready, nothing to answer

            service.Start();
            await Until(() => service.Status.Phase == UpdatePhase.Ready);
            Assert.True(service.Decide(new UpdateSituation()).Offer);

            service.SetAnswer(UpdateAnswer.Later);
            Assert.False(service.Decide(new UpdateSituation()).Offer);
            Assert.False(service.Finish(new UpdateSituation(), restart: false, Patience));
            Assert.Equal(0, client.Installations);
        }

        using var next = new UpdateService(client, a => a());
        next.Start();
        await Until(() => next.Status.Phase == UpdatePhase.Ready);
        Assert.True(next.Decide(new UpdateSituation()).Offer);

        next.SetAnswer(UpdateAnswer.Now);
        Assert.True(next.Finish(new UpdateSituation(), restart: true, Patience));
        Assert.True(client.Restart);
    }

    [Fact]
    public async Task Automatic_checks_keep_the_rhythm_and_wait_longer_after_errors()
    {
        var time = new Clock();
        var client = new FakeClient();
        using var service = new UpdateService(client, a => a(), time) { AutomaticCheck = true };
        service.Start();

        await time.PassAsync(TimeSpan.FromSeconds(29));
        Assert.Equal(0, client.Checks);
        await time.PassAsync(TimeSpan.FromSeconds(1));
        await Until(() => service.Status.Outcome == UpdateOutcome.UpToDate);
        Assert.Equal(1, client.Checks);

        client.Next = () => throw new HttpRequestException("offline");
        await time.PassAsync(TimeSpan.FromHours(6));
        await Until(() => service.Status.Outcome == UpdateOutcome.CheckFailed);
        Assert.Equal(2, client.Checks);

        client.Next = () => null;
        await time.PassAsync(TimeSpan.FromHours(6)); // after an error not yet
        await time.PassAsync(TimeSpan.FromHours(5));
        Assert.Equal(2, client.Checks);
        await time.PassAsync(TimeSpan.FromHours(1));
        await Until(() => client.Checks == 3 && service.Status.Outcome == UpdateOutcome.UpToDate);
    }

    [Fact]
    public async Task Switched_off_nothing_is_checked_until_it_is_switched_on_again()
    {
        var time = new Clock();
        var client = new FakeClient();
        using var service = new UpdateService(client, a => a(), time);
        service.Start();

        time.Advance(TimeSpan.FromDays(2));
        await Task.Delay(100);
        Assert.Equal(0, client.Checks);

        service.AutomaticCheck = true; // overdue: at once
        await Until(() => client.Checks == 1);
    }

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "not reached in time");
            await Task.Delay(5);
        }
    }

    internal sealed class FakeClient : IUpdateClient
    {
        private int _checks;

        public string? Pending { get; init; }

        public Func<string?> Next { get; set; } = () => null;

        public Func<CancellationToken, Task> Download { get; set; } = _ => Task.CompletedTask;

        public Action Install { get; set; } = () => { };

        public int Checks => Volatile.Read(ref _checks);

        public int Downloads { get; private set; }

        public int Installations { get; private set; }

        public bool Restart { get; private set; }

        public string? FindReady() => Pending;

        public Task<AvailableUpdate?> CheckAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _checks);
            return Task.FromResult(Next() is { } version ? new AvailableUpdate(version, this) : null);
        }

        public async Task DownloadAsync(AvailableUpdate update, CancellationToken cancellationToken)
        {
            Downloads++;
            await Download(cancellationToken);
        }

        public void InstallAfterExit(bool restart)
        {
            Install();
            Installations++;
            Restart = restart;
        }
    }

    /// <summary>A clock that moves only when the test says so; safe for a loop on another thread.</summary>
    private sealed class Clock : TimeProvider
    {
        private readonly object _gate = new();
        private readonly List<Timer> _timers = new();
        private DateTimeOffset _now = new(2026, 12, 18, 8, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow()
        {
            lock (_gate)
            {
                return _now;
            }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(this, callback, state);
            timer.Change(dueTime, period);
            return timer;
        }

        /// <summary>Waits until the loop has set its timer, then moves the clock.</summary>
        public async Task PassAsync(TimeSpan by)
        {
            await Until(() =>
            {
                lock (_gate)
                {
                    return _timers.Count > 0;
                }
            });
            Advance(by);
        }

        public void Advance(TimeSpan by)
        {
            List<Timer> due;
            lock (_gate)
            {
                _now += by;
                due = _timers.Where(t => t.Due <= _now).ToList();
                _timers.RemoveAll(due.Contains);
            }

            due.ForEach(t => t.Fire());
        }

        private sealed class Timer(Clock owner, TimerCallback callback, object? state) : ITimer
        {
            public DateTimeOffset Due { get; private set; }

            public void Fire() => callback(state);

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (owner._gate)
                {
                    owner._timers.Remove(this);
                    if (dueTime != Timeout.InfiniteTimeSpan)
                    {
                        Due = owner._now + dueTime;
                        owner._timers.Add(this);
                    }
                }

                return true;
            }

            public void Dispose()
            {
                lock (owner._gate)
                {
                    owner._timers.Remove(this);
                }
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
