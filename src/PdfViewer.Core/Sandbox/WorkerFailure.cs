namespace PdfViewer.Core.Sandbox;

/// <summary>Why a PDF worker is gone (decision 168). The log gets only this name.</summary>
public enum WorkerFailure
{
    /// <summary>The process could not be started, or not with its restrictions.</summary>
    StartFailed,

    /// <summary>The process ended by itself (an error in PDFium).</summary>
    Crashed,

    /// <summary>No answer within the time limit.</summary>
    TimedOut,

    /// <summary>The process needed more memory than its job object allows.</summary>
    OutOfMemory,

    /// <summary>A message broke the protocol: the worker counts as taken over.</summary>
    InvalidResponse,
}

/// <summary>What happens after a failure.</summary>
public enum WorkerRecovery
{
    /// <summary>Start a new worker without asking and repeat the request.</summary>
    Restart,

    /// <summary>Show the error with "Neu laden".</summary>
    ShowError,
}

/// <summary>
/// Whether a failed worker is replaced on its own (decision 168): at most once between two loads by the user, and never after
/// <see cref="WorkerFailure.StartFailed"/> (it would fail again) or <see cref="WorkerFailure.InvalidResponse"/> (a file that
/// takes over the worker gets no second try unasked). "Neu laden" starts counting anew. Not thread-safe; the owner locks.
/// </summary>
public sealed class WorkerRestartPolicy
{
    public const int MaxAutomaticRestarts = 1;

    /// <summary>Automatic restarts since the document was opened or reloaded.</summary>
    public int AutomaticRestarts { get; private set; }

    /// <summary>All failures since the document was opened (saving asks first when there were any).</summary>
    public int Failures { get; private set; }

    public WorkerFailure? LastFailure { get; private set; }

    public WorkerRecovery OnFailure(WorkerFailure failure)
    {
        Failures++;
        LastFailure = failure;
        if (failure is WorkerFailure.StartFailed or WorkerFailure.InvalidResponse || AutomaticRestarts >= MaxAutomaticRestarts)
        {
            return WorkerRecovery.ShowError;
        }

        AutomaticRestarts++;
        return WorkerRecovery.Restart;
    }

    /// <summary>The user chose "Neu laden".</summary>
    public void OnReload() => AutomaticRestarts = 0;
}

/// <summary>The messages for the user (German). None names the file or its content.</summary>
public static class WorkerFailureText
{
    public static string Title(WorkerFailure failure) => failure switch
    {
        WorkerFailure.StartFailed => "Der Leseprozess ließ sich nicht starten",
        WorkerFailure.TimedOut => "Das Dokument reagiert nicht mehr",
        WorkerFailure.OutOfMemory => "Das Dokument braucht zu viel Arbeitsspeicher",
        WorkerFailure.InvalidResponse => "Das Dokument wurde aus Sicherheitsgründen angehalten",
        _ => "Die Anzeige des Dokuments ist abgestürzt",
    };

    /// <summary>The file could not even be opened.</summary>
    public static string OpenFailed(WorkerFailure failure) => failure switch
    {
        WorkerFailure.TimedOut => "Die Datei ließ sich nicht in angemessener Zeit lesen. Der abgeschottete Leseprozess wurde beendet.",
        WorkerFailure.OutOfMemory => "Die Datei braucht zum Öffnen mehr Arbeitsspeicher, als PDF-Viewer einem Dokument erlaubt.",
        WorkerFailure.InvalidResponse => "Die Datei wurde aus Sicherheitsgründen nicht geöffnet: Der abgeschottete Leseprozess hat ungültige Daten geliefert. Sie ist beschädigt oder präpariert.",
        _ => "Beim Lesen der Datei ist der abgeschottete Leseprozess abgestürzt. Vermutlich ist sie beschädigt.",
    };

    /// <summary>A file could not be written (saving, extracting, dragging, preparing a print; decision 171). Nothing was changed.</summary>
    public static string WriteFailed(WorkerFailure failure) => (failure switch
    {
        WorkerFailure.StartFailed => "Der abgeschottete Prozess zum Schreiben ließ sich nicht starten. Bitte prüfen Sie, ob ein Virenschutz ihn blockiert.",
        WorkerFailure.TimedOut => "Der abgeschottete Prozess zum Schreiben hat zu lange nicht geantwortet und wurde beendet.",
        WorkerFailure.OutOfMemory => "Zum Zusammensetzen der Seiten reicht der Arbeitsspeicher nicht, den PDF-Viewer dafür erlaubt.",
        WorkerFailure.InvalidResponse => "Der abgeschottete Prozess zum Schreiben hat ungültige Daten geliefert. Das Dokument ist beschädigt oder präpariert.",
        _ => "Der abgeschottete Prozess zum Schreiben wurde unerwartet beendet. Vermutlich ist das Dokument beschädigt.",
    }) + " Ihre Änderungen bleiben erhalten, Sie können es erneut versuchen.";

    /// <summary>A document could not be printed (decision 176). The job was taken back as a whole.</summary>
    public static string PrintFailed(WorkerFailure failure) => (failure switch
    {
        WorkerFailure.StartFailed => "Der abgeschottete Prozess zum Drucken ließ sich nicht starten. Bitte prüfen Sie, ob ein Virenschutz ihn blockiert.",
        WorkerFailure.TimedOut => "Der abgeschottete Prozess zum Drucken hat zu lange nicht geantwortet und wurde beendet.",
        WorkerFailure.OutOfMemory => "Zum Drucken reicht der Arbeitsspeicher nicht, den PDF-Viewer dafür erlaubt. „Als Bild drucken“ mit niedrigerer Qualität braucht weniger.",
        WorkerFailure.InvalidResponse => "Der abgeschottete Prozess zum Drucken hat ungültige Daten geliefert. Das Dokument ist beschädigt oder präpariert.",
        _ => "Der abgeschottete Prozess zum Drucken wurde unerwartet beendet. Vermutlich ist das Dokument beschädigt.",
    }) + PrintAborted;

    /// <summary>What every failure while printing means for the user.</summary>
    public const string PrintAborted = " Der Druckauftrag wurde abgebrochen, Ihr Dokument ist unverändert. Sie können es erneut versuchen.";

    public static string Detail(WorkerFailure failure) => (failure switch
    {
        WorkerFailure.StartFailed => "PDF-Dateien liest nur ein abgeschotteter Hilfsprozess. Ohne ihn zeigt PDF-Viewer nichts an.",
        WorkerFailure.TimedOut => "Der abgeschottete Leseprozess hat zu lange nicht geantwortet und wurde beendet.",
        WorkerFailure.OutOfMemory => "Der abgeschottete Leseprozess hat seine Speichergrenze erreicht und wurde beendet.",
        WorkerFailure.InvalidResponse => "Der abgeschottete Leseprozess hat ungültige Daten geliefert. Die Datei ist beschädigt oder präpariert.",
        _ => "Der abgeschottete Leseprozess wurde unerwartet beendet. Vermutlich ist die Datei beschädigt.",
    }) + " Andere Dokumente sind nicht betroffen, Ihre Änderungen an diesem bleiben erhalten.";
}
