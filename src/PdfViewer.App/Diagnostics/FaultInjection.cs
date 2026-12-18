using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Input;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Debug help for decision 134 (debug build only, like everything in this folder): Ctrl+Alt+Shift+F12 in a main window
/// makes a background task fail and leaves a failed task unobserved. Both must reach the log through
/// <see cref="BackgroundTasks"/> and <see cref="TaskScheduler.UnobservedTaskException"/> while the app goes on. The
/// exception messages contain a made-up path; so that the release rule can be checked without a release build, the
/// entry the release log would write is added to the debug log ("release log would write: …"). The tasks fail without a
/// throw: an exception thrown inside <c>Task.Run</c> halts the Visual Studio debugger (decision 96), and while the app
/// stands still nothing reaches the log.
/// </summary>
internal static class FaultInjection
{
    /// <summary>A path that is not on any disk, to show that the release log removes directories.</summary>
    private const string MadeUpPath = @"C:\Users\Beispiel\Ordner\datei.pdf";

    /// <summary>The label of the injected background failure.</summary>
    internal const string Operation = "debug fault injection";

    internal static void Attach(Window window) => window.PreviewKeyDown += (_, e) =>
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.F12 && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift))
        {
            e.Handled = true;
            Trigger();
        }
    };

    /// <summary>Starts both failures; returns at once.</summary>
    internal static void Trigger()
    {
        var background = new IOException($"Test: Datei '{MadeUpPath}' nicht gefunden.");
        WriteReleaseForm($"background task failed ({Operation})", background);
        BackgroundTasks.Run(() => Failed(background), Operation);

        var unobserved = new InvalidOperationException($"Test: unbeobachteter Fehler beim Lesen von '{MadeUpPath}'.");
        WriteReleaseForm("unobserved task exception", unobserved);
        StartUnobserved(unobserved);

        // The event comes when the failed task is finalized: collect once it has ended.
        BackgroundTasks.Run(
            async () =>
            {
                await Task.Delay(300).ConfigureAwait(false);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            },
            Operation + " (collect)");
    }

    /// <summary>A task that fails and is referenced by nobody, so its exception is never read.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void StartUnobserved(Exception exception) => _ = Failed(exception);

    /// <summary>A failed task with a stack trace, as if the exception had been thrown.</summary>
    private static Task Failed(Exception exception) => Task.FromException(ExceptionDispatchInfo.SetCurrentStackTrace(exception));

    private static void WriteReleaseForm(string message, Exception exception) =>
        AppLog.Info(LogCategory.General, "release log would write: " + LogPolicy.Release.Prepare(
            message + ": " + LogSanitizer.Summarize(exception), Array.Empty<KeyValuePair<string, string>>()));
}
