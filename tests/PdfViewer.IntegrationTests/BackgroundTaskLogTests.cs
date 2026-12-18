using System.Runtime.CompilerServices;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decision 134 with the real runtime: a failed task nobody observes raises <see cref="TaskScheduler.UnobservedTaskException"/>
/// when the garbage collector finalizes it; the app's handler writes it to the release log with type and cleaned
/// message only.
/// </summary>
[Collection(AppLogTestGroup.Name)]
public sealed class BackgroundTaskLogTests
{
    private const string Marker = "unbeobachtet-im-integrationstest";

    /// <summary>Starts a failing task and waits for its end without reading the exception; no reference survives.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FailUnobserved()
    {
        var task = Task.Run(() => Fail());
        ((IAsyncResult)task).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(10));
    }

    private static void Fail() => throw new InvalidOperationException($@"{Marker} in C:\Users\Beispiel\Vertraulich\a.pdf");

    [Fact]
    public void An_unobserved_task_failure_reaches_the_release_log_without_directories()
    {
        using var log = new LogCapture(LogPolicy.Release);
        TaskScheduler.UnobservedTaskException += BackgroundTasks.OnUnobservedTaskException;
        try
        {
            FailUnobserved();
            var found = SpinWait.SpinUntil(
                () =>
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    AppLog.Flush(TimeSpan.FromSeconds(1));
                    return log.Text().Contains(Marker, StringComparison.Ordinal);
                },
                TimeSpan.FromSeconds(20));

            var text = log.Text();
            Assert.True(found, "no log entry for the unobserved task");
            Assert.Contains($"unobserved task exception: System.InvalidOperationException: {Marker} in a.pdf", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Vertraulich", text, StringComparison.Ordinal);
            Assert.DoesNotContain(" at ", text, StringComparison.Ordinal);
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= BackgroundTasks.OnUnobservedTaskException;
        }
    }

    [Fact]
    public async Task A_forgotten_task_failure_reaches_the_log_and_the_caller_goes_on()
    {
        using var log = new LogCapture(LogPolicy.Release);
        var gate = new TaskCompletionSource();

        BackgroundTasks.Run(async () =>
        {
            await gate.Task.ConfigureAwait(false);
            throw new System.IO.IOException(@"vergessen: C:\Daten\Privat\b.pdf");
        }, "integration test");
        gate.SetResult(); // the caller is not blocked and sees nothing
        await Task.Yield();

        Assert.True(SpinWait.SpinUntil(() => AppLog.Flush(TimeSpan.FromSeconds(1)) && log.Text().Contains("vergessen", StringComparison.Ordinal), TimeSpan.FromSeconds(10)));
        Assert.Contains("background task failed (integration test): System.IO.IOException: vergessen: b.pdf", log.Text(), StringComparison.Ordinal);
    }
}
