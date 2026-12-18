namespace PdfViewer.Core.Diagnostics;

/// <summary>
/// Tasks nobody awaits (fire-and-forget, decision 134): their failure is written to the log instead of vanishing. A
/// cancellation (<see cref="OperationCanceledException"/>, also inside an <see cref="AggregateException"/>) is the normal
/// end of such work (search, tiles, closing a tab) and writes nothing. The task itself, and with it the app, goes on as
/// before: nothing is shown to the user, nothing is rethrown.
/// <para>
/// <paramref name="operation"/> everywhere is a fixed English label of the work (no file names, no user input); the
/// exception is logged by <see cref="AppLog.Unhandled"/>, in the release build only its type and cleaned message.
/// </para>
/// </summary>
public static class BackgroundTasks
{
    /// <summary>Writes the failure of <paramref name="task"/> to the log once it ends; returns at once.</summary>
    public static void Forget(this Task task, string operation)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentException.ThrowIfNullOrEmpty(operation);
        if (task.IsCompleted)
        {
            Observe(task, operation);
            return;
        }

        task.ContinueWith(
            static (t, state) => Observe(t, (string)state!),
            operation,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary><see cref="Task.Run(Action, CancellationToken)"/> whose failure is logged (<see cref="Forget"/>).</summary>
    public static void Run(Action action, string operation, CancellationToken cancellationToken = default) =>
        Task.Run(action, cancellationToken).Forget(operation);

    /// <summary><see cref="Task.Run(Func{Task}, CancellationToken)"/> whose failure is logged (<see cref="Forget"/>).</summary>
    public static void Run(Func<Task> action, string operation, CancellationToken cancellationToken = default) =>
        Task.Run(action, cancellationToken).Forget(operation);

    /// <summary>
    /// True if <paramref name="exception"/> only says that work was canceled: an <see cref="OperationCanceledException"/>
    /// (or <see cref="TaskCanceledException"/>), or an <see cref="AggregateException"/> whose exceptions are all such.
    /// </summary>
    public static bool IsCancellation(Exception? exception) => exception switch
    {
        null => false,
        OperationCanceledException => true,
        AggregateException aggregate => aggregate.Flatten().InnerExceptions is { Count: > 0 } inner && inner.All(IsCancellation),
        _ => false,
    };

    /// <summary>
    /// The handler for <see cref="TaskScheduler.UnobservedTaskException"/>: a failed task whose exception nobody read is
    /// logged (a cancellation is not) and marked observed. The process goes on as before.
    /// </summary>
    public static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (!IsCancellation(e.Exception))
        {
            AppLog.Unhandled("unobserved task exception", Unwrap(e.Exception));
        }

        e.SetObserved();
    }

    /// <summary>The only exception of a task failure itself (the usual case), else the whole aggregate.</summary>
    private static Exception Unwrap(AggregateException exception) =>
        exception.InnerExceptions.Count == 1 ? exception.InnerExceptions[0] : exception;

    private static void Observe(Task task, string operation)
    {
        if (task.IsFaulted && task.Exception is { } exception && !IsCancellation(exception))
        {
            AppLog.Unhandled($"background task failed ({operation})", Unwrap(exception));
        }
    }
}
