using PdfViewer.Core.Sandbox;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>The worker is gone while a request was waiting (decision 168). <see cref="SandboxedDocument"/> decides what follows.</summary>
internal sealed class WorkerLostException(WorkerFailure failure) : Exception($"PDF worker lost: {failure}")
{
    public WorkerFailure Failure { get; } = failure;
}

/// <summary>
/// The document cannot be read at the moment: its worker failed and is not replaced on its own (decision 168). The tab shows
/// "Neu laden"; what is already loaded and every change stays.
/// </summary>
public sealed class DocumentUnavailableException : InvalidOperationException
{
    public DocumentUnavailableException()
        : this(WorkerFailure.Crashed)
    {
    }

    public DocumentUnavailableException(string message)
        : base(message)
    {
    }

    public DocumentUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public DocumentUnavailableException(WorkerFailure failure)
        : base(WorkerFailureText.Title(failure)) => Failure = failure;

    public WorkerFailure Failure { get; }
}
