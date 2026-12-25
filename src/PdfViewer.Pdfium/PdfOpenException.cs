namespace PdfViewer.Pdfium;

public enum PdfOpenError
{
    Unknown,
    FileNotFound,
    InvalidFormat,

    /// <summary>The document is encrypted and needs a password (none was given).</summary>
    PasswordRequired,

    /// <summary>A password was given but does not open the document (L4).</summary>
    WrongPassword,
    UnsupportedSecurity,
    PageError,
    Unreadable,

    /// <summary>Beyond the resource limits (file size, pixels, pages, page size; decision 108): the message says why.</summary>
    TooLarge,

    /// <summary>The user said no to the question about an unusually large file: stop without an error message.</summary>
    Declined,

    /// <summary>The PDF worker could not be started with its restrictions (decision 166): nothing was parsed.</summary>
    SandboxUnavailable,

    /// <summary>The worker crashed, hung or ran out of memory while opening the file (decision 168).</summary>
    WorkerFailed,
}

/// <summary>
/// The outcome of <see cref="PdfiumDocument.TryOpen(string, string?)"/>: the opened document or why it could not be
/// opened (the exception is created, not thrown; decision 96).
/// </summary>
public sealed record PdfOpenResult(PdfiumDocument? Document, PdfOpenException? Error)
{
    /// <summary>The document needs a password: none was given or the given one is wrong.</summary>
    public bool IsPasswordProblem => Error?.IsPasswordProblem == true;

    /// <summary>The document, or the error thrown.</summary>
    /// <exception cref="PdfOpenException">Opening failed.</exception>
    public PdfiumDocument GetDocument() => Document ?? throw Error ?? new PdfOpenException(PdfOpenError.Unknown, "Das Dokument konnte nicht geöffnet werden.");
}

/// <summary>Opening a document failed; <see cref="Error"/> tells why (e.g. a password is needed).</summary>
/// <remarks>Messages never contain a password (L4).</remarks>
public sealed class PdfOpenException : Exception
{
    public PdfOpenException()
    {
    }

    public PdfOpenException(string message)
        : base(message)
    {
    }

    public PdfOpenException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public PdfOpenException(PdfOpenError error, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Error = error;
    }

    public PdfOpenError Error { get; }

    /// <summary>The document needs a password: none was given or the given one is wrong.</summary>
    public bool IsPasswordProblem => Error is PdfOpenError.PasswordRequired or PdfOpenError.WrongPassword;

    /// <summary>Maps FPDF_GetLastError codes (fpdfview.h); <paramref name="passwordGiven"/> separates "needed" from "wrong".</summary>
    internal static PdfOpenException FromPdfiumError(ulong code, bool passwordGiven = false) => code switch
    {
        2 => new PdfOpenException(PdfOpenError.FileNotFound, "Die Datei wurde nicht gefunden oder kann nicht geöffnet werden."),
        3 => new PdfOpenException(PdfOpenError.InvalidFormat, "Die Datei ist kein gültiges PDF oder ist beschädigt."),
        4 when passwordGiven => new PdfOpenException(PdfOpenError.WrongPassword, "Das Passwort ist falsch."),
        4 => new PdfOpenException(PdfOpenError.PasswordRequired, "Das Dokument ist passwortgeschützt."),
        5 => new PdfOpenException(PdfOpenError.UnsupportedSecurity, "Das Verschlüsselungsverfahren des Dokuments wird nicht unterstützt."),
        6 => new PdfOpenException(PdfOpenError.PageError, "Eine Seite des Dokuments ist fehlerhaft."),
        _ => new PdfOpenException(PdfOpenError.Unknown, $"Das Dokument konnte nicht geöffnet werden (PDFium-Fehler {code})."),
    };
}
