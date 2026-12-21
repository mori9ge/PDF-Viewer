namespace PdfViewer.Pdfium.Sandbox;

/// <summary>
/// The worker process could not be started with its restrictions (decision 166). There is no other way to read a file: the
/// caller shows the message, nothing is parsed in this process instead. <see cref="Step"/> and <see cref="Code"/> go to the log.
/// </summary>
public sealed class SandboxStartException : Exception
{
    public SandboxStartException()
    {
    }

    public SandboxStartException(string message)
        : base(message)
    {
    }

    public SandboxStartException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public SandboxStartException(string step, int code, Exception? innerException = null)
        : base(MessageFor(step, code), innerException)
    {
        Step = step;
        Code = code;
    }

    /// <summary>What failed, in English and without any path.</summary>
    public string Step { get; } = string.Empty;

    /// <summary>Win32 error, HRESULT or exit code.</summary>
    public int Code { get; }

    private static string MessageFor(string step, int code) =>
        "Der abgeschottete Leseprozess (PdfViewer.Worker.exe) ließ sich nicht starten. Ohne ihn öffnet PDF-Viewer keine PDF-Dateien.\n\n"
        + "Bitte prüfen Sie, ob ein Virenschutz die Datei blockiert, oder installieren Sie PDF-Viewer neu."
        + $"\n\nTechnische Angabe: {step}, 0x{code:X8}";
}
