using System.IO;
using System.Text;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.Tests;

/// <summary>Tests that start <see cref="AppLog"/> (one per process) run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AppLogTestGroup
{
    public const string Name = "AppLog (not parallel)";
}

/// <summary>
/// Decision 134: failures of tasks nobody awaits are logged through <see cref="BackgroundTasks"/>, cancellations are not;
/// the release log gets type and cleaned message only.
/// </summary>
[Collection(AppLogTestGroup.Name)]
public sealed class BackgroundTasksTests : IDisposable
{
    private const string SecretFolder = @"C:\Users\Beispiel\Vertraulich";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "PdfViewerBackgroundTasks-" + Guid.NewGuid().ToString("N"));

    public BackgroundTasksTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        AppLog.Stop(TimeSpan.FromSeconds(10));
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // a scanner may hold the file for a moment; the folder is in %TEMP%
        }
    }

    /// <summary>Runs <paramref name="act"/> with a log of <paramref name="policy"/>; waits for <paramref name="entries"/> written entries.</summary>
    private string Log(LogPolicy policy, int entries, Action act)
    {
        var path = Path.Combine(_folder, policy.FileName);
        var file = new LogFile(path, policy, new ProtectedDocuments());
        AppLog.Start(file);
        act();
        Assert.True(SpinWait.SpinUntil(() => file.Flush(TimeSpan.FromSeconds(1)) && file.Written >= entries, TimeSpan.FromSeconds(10)), "log entries not written in time");
        AppLog.Stop(TimeSpan.FromSeconds(10));
        return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : string.Empty;
    }

    private static void Wait(Task task)
    {
        try
        {
            task.Wait(TimeSpan.FromSeconds(10));
        }
        catch (AggregateException)
        {
            // the failure is what the test is about
        }
    }

    private static Task Failing(string label) => Task.Run(() => throw new IOException($"{label}: '{SecretFolder}\\geheim.pdf' fehlt"));

    [Fact]
    public void A_failure_is_logged_in_release_with_type_and_message_only()
    {
        var text = Log(LogPolicy.Release, 1, () =>
        {
            var task = Failing("release-fall");
            task.Forget("release test");
            Wait(task);
        });

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("background task failed (release test): System.IO.IOException: release-fall: 'geheim.pdf' fehlt", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Vertraulich", text, StringComparison.Ordinal);
        Assert.DoesNotContain(":\\", text, StringComparison.Ordinal);
        Assert.DoesNotContain(" at ", text, StringComparison.Ordinal); // no stack trace
    }

    [Fact]
    public void A_failure_is_logged_in_debug_with_the_stack_trace()
    {
        var text = Log(LogPolicy.Debug, 1, () =>
        {
            var task = Failing("debug-fall");
            task.Forget("debug test");
            Wait(task);
        });

        Assert.Contains("background task failed (debug test)", text, StringComparison.Ordinal);
        Assert.Contains("debug-fall", text, StringComparison.Ordinal);
        Assert.Contains(" at ", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_task_that_already_failed_and_run_are_logged_too()
    {
        var text = Log(LogPolicy.Release, 3, () =>
        {
            Task.FromException(new InvalidOperationException("schon-vorbei")).Forget("finished test");
            BackgroundTasks.Run(() => throw new InvalidOperationException("per-run"), "run test");
            BackgroundTasks.Run(async () =>
            {
                await Task.Yield();
                throw new InvalidOperationException("per-run-async");
            }, "async run test");
        });

        Assert.Contains("background task failed (finished test): System.InvalidOperationException: schon-vorbei", text, StringComparison.Ordinal);
        Assert.Contains("background task failed (run test): System.InvalidOperationException: per-run", text, StringComparison.Ordinal);
        Assert.Contains("background task failed (async run test): System.InvalidOperationException: per-run-async", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Cancellations_are_not_logged()
    {
        var text = Log(LogPolicy.Debug, 1, () =>
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var thrown = Task.Run(() => cts.Token.ThrowIfCancellationRequested());
            thrown.Forget("cancel thrown");
            var canceled = Task.FromCanceled(cts.Token);
            canceled.Forget("cancel state");
            var aggregate = Task.FromException(new AggregateException(new OperationCanceledException(), new TaskCanceledException()));
            aggregate.Forget("cancel aggregate");
            BackgroundTasks.Run(() => cts.Token.ThrowIfCancellationRequested(), "cancel run");
            Wait(thrown);
            Task.Delay(200).Wait();
            AppLog.Warning(LogCategory.General, "end marker");
        });

        Assert.DoesNotContain("cancel", text, StringComparison.Ordinal);
        Assert.Contains("end marker", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_cancellations_count_as_cancellation()
    {
        Assert.True(BackgroundTasks.IsCancellation(new OperationCanceledException()));
        Assert.True(BackgroundTasks.IsCancellation(new TaskCanceledException()));
        Assert.True(BackgroundTasks.IsCancellation(new AggregateException(new OperationCanceledException(), new AggregateException(new TaskCanceledException()))));
        Assert.False(BackgroundTasks.IsCancellation(new AggregateException(new OperationCanceledException(), new IOException())));
        Assert.False(BackgroundTasks.IsCancellation(new AggregateException()));
        Assert.False(BackgroundTasks.IsCancellation(new IOException()));
        Assert.False(BackgroundTasks.IsCancellation(null));
    }

    [Fact]
    public void The_unobserved_task_handler_logs_failures_and_marks_them_observed()
    {
        var failure = new UnobservedTaskExceptionEventArgs(new AggregateException(new InvalidOperationException($"verloren in {SecretFolder}\\a.pdf")));
        var cancellation = new UnobservedTaskExceptionEventArgs(new AggregateException(new OperationCanceledException("abgebrochen-unbeobachtet")));

        var text = Log(LogPolicy.Release, 1, () =>
        {
            BackgroundTasks.OnUnobservedTaskException(null, failure);
            BackgroundTasks.OnUnobservedTaskException(null, cancellation);
        });

        Assert.True(failure.Observed);
        Assert.True(cancellation.Observed);
        Assert.Contains("unobserved task exception: System.InvalidOperationException: verloren in a.pdf", text, StringComparison.Ordinal);
        Assert.DoesNotContain("abgebrochen-unbeobachtet", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Vertraulich", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_a_log_nothing_happens()
    {
        AppLog.Stop(TimeSpan.FromSeconds(1));
        var task = Failing("ohne-log");
        task.Forget("no log");
        Wait(task);
        BackgroundTasks.OnUnobservedTaskException(null, new UnobservedTaskExceptionEventArgs(new AggregateException(new IOException())));
    }
}
