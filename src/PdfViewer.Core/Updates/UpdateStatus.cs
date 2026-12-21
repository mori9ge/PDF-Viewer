namespace PdfViewer.Core.Updates;

/// <summary>What the update service is doing.</summary>
public enum UpdatePhase
{
    Idle,
    Checking,
    Downloading,

    /// <summary>The update is on the disk and checked.</summary>
    Ready,
}

/// <summary>How the last check ended.</summary>
public enum UpdateOutcome
{
    /// <summary>No check yet.</summary>
    None,
    UpToDate,
    CheckFailed,
    DownloadFailed,
}

/// <summary>State of the update service and its German texts for the status bar and the settings window (decision 151).</summary>
/// <param name="Version">Version being downloaded or ready.</param>
/// <param name="Answer">What the user said to the ready update.</param>
public sealed record UpdateStatus(UpdatePhase Phase, UpdateOutcome Outcome = UpdateOutcome.None, string? Version = null, UpdateAnswer Answer = UpdateAnswer.None)
{
    public static UpdateStatus Initial { get; } = new(UpdatePhase.Idle);

    /// <summary>Text in the status bar; empty when there is nothing to say (checks and failures stay silent there).</summary>
    public string StatusBarText => Phase switch
    {
        UpdatePhase.Downloading => "Update wird heruntergeladen",
        UpdatePhase.Ready when Answer == UpdateAnswer.Later => "Update bereit",
        UpdatePhase.Ready => "Update bereit, wird beim Beenden installiert",
        _ => string.Empty,
    };

    /// <summary>Text below "Jetzt nach Updates suchen".</summary>
    public string SettingsText(bool installed) => (installed, Phase, Outcome) switch
    {
        (false, _, _) => "Updates gibt es nur für die mit dem Setup installierte Version.",
        (_, UpdatePhase.Checking, _) => "Suche nach Updates …",
        (_, UpdatePhase.Downloading, _) => $"Version {Version} gefunden, wird heruntergeladen …",
        (_, UpdatePhase.Ready, _) when Answer == UpdateAnswer.Later => $"Version {Version} ist bereit. Installiert wird mit „Jetzt neu starten“ in der Statusleiste.",
        (_, UpdatePhase.Ready, _) => $"Version {Version} ist bereit und wird beim Beenden installiert.",
        (_, _, UpdateOutcome.UpToDate) => "PDF-Viewer ist aktuell.",
        (_, _, UpdateOutcome.CheckFailed) => "Die Suche nach Updates ist fehlgeschlagen. Bitte später noch einmal versuchen.",
        (_, _, UpdateOutcome.DownloadFailed) => $"Version {Version} konnte nicht heruntergeladen werden. Bitte später noch einmal versuchen.",
        _ => string.Empty,
    };
}
