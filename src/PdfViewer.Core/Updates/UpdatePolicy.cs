namespace PdfViewer.Core.Updates;

/// <summary>Everything <see cref="UpdatePolicy"/> needs to know, over all windows and tabs of the process (decision 150).</summary>
public sealed record UpdateSituation
{
    /// <summary>Installed with the setup; false for the debug build and the ZIP, which never update.</summary>
    public bool Installed { get; init; }

    /// <summary>Setting "Automatisch nach Updates suchen".</summary>
    public bool AutomaticCheck { get; init; }

    /// <summary>The user asked for this check ("Jetzt nach Updates suchen"); works with the setting off too.</summary>
    public bool CheckRequested { get; init; }

    /// <summary>Documents with changes that are not in a file (also new documents that were never saved).</summary>
    public int UnsavedDocuments { get; init; }

    /// <summary>Running work: saving, exporting, printing, and documents still being opened.</summary>
    public int RunningTasks { get; init; }

    /// <summary>A dialog waits for an answer (password, printing, settings, a question, …).</summary>
    public bool DialogOpen { get; init; }

    /// <summary>An update is downloaded and checked.</summary>
    public bool UpdateReady { get; init; }

    /// <summary>What the user said to the ready update since the start of the program (decision 157).</summary>
    public UpdateAnswer Answer { get; init; }

    /// <summary>The last window has closed, after its question about unsaved documents.</summary>
    public bool Exiting { get; init; }

    /// <summary>
    /// Another process of the installed program runs (single instance switched off or not reachable): Velopack would end it
    /// with whatever it holds.
    /// </summary>
    public bool OtherInstance { get; init; }

    /// <summary>Windows signs out or shuts down: no time to replace the program safely.</summary>
    public bool SessionEnding { get; init; }
}

/// <summary>The user's answer to the question about a ready update (decision 157); kept until the program ends, never saved.</summary>
public enum UpdateAnswer
{
    /// <summary>Not asked yet.</summary>
    None,

    /// <summary>"Später erinnern": not installed at the end either, so the next start can ask again.</summary>
    Later,

    /// <summary>"Beenden und jetzt updaten", or the restart button in the status bar.</summary>
    Now,
}

/// <summary>What may happen with a downloaded update.</summary>
public enum UpdateAction
{
    /// <summary>There is nothing to install.</summary>
    None,

    /// <summary>No work is in danger: "Jetzt neu starten" may be offered and carried out. Never without the user's click.</summary>
    ApplyNow,

    /// <summary>Install when the program ends (while it runs: wait; when it is ending: now).</summary>
    ApplyOnExit,

    /// <summary>Not at this end of the program, because it would be unsafe or the user said "Später erinnern": keep the package for the next start.</summary>
    Postpone,
}

/// <summary>The verdict of <see cref="UpdatePolicy"/>.</summary>
/// <param name="Offer">The question about the update may appear now: not answered yet, and no work in danger (decision 157).</param>
public readonly record struct UpdateDecision(bool MayCheck, UpdateAction Action, bool Offer = false);

/// <summary>
/// When the app looks for updates and when it installs one (decision 150): pure logic without Velopack. Two rules stand
/// above all: without an installation nothing happens, and an update never interrupts work. Anything unsaved, running or
/// waiting for an answer moves it to the end of the program, and what still speaks against it there to the next time.
/// </summary>
public static class UpdatePolicy
{
    public static UpdateDecision Decide(UpdateSituation situation)
    {
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentOutOfRangeException.ThrowIfNegative(situation.UnsavedDocuments);
        ArgumentOutOfRangeException.ThrowIfNegative(situation.RunningTasks);
        if (!situation.Installed)
        {
            return new UpdateDecision(false, UpdateAction.None);
        }

        // With an update ready there is nothing to look for; the next version is found after this one is installed.
        var mayCheck = (situation.AutomaticCheck || situation.CheckRequested) && !situation.UpdateReady && !situation.Exiting;
        var action = situation.UpdateReady ? Apply(situation) : UpdateAction.None;
        return new UpdateDecision(mayCheck, action, Offer: action == UpdateAction.ApplyNow && situation.Answer == UpdateAnswer.None);
    }

    private static UpdateAction Apply(UpdateSituation situation)
    {
        var safe = situation is { UnsavedDocuments: 0, RunningTasks: 0, DialogOpen: false, OtherInstance: false, SessionEnding: false };
        if (safe && !situation.Exiting)
        {
            return UpdateAction.ApplyNow;
        }

        // "Später erinnern" keeps the package beyond the end, otherwise the next start would have nothing to ask about.
        return situation.Answer == UpdateAnswer.Later || (situation.Exiting && !safe) ? UpdateAction.Postpone : UpdateAction.ApplyOnExit;
    }
}
