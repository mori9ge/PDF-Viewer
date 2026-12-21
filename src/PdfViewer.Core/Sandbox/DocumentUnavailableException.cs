namespace PdfViewer.Core.Sandbox;

/// <summary>
/// The document cannot be read at the moment: its worker failed and is not replaced on its own (decision 168). The tab shows
/// "Neu laden"; what is already loaded and every change stays. Not a broken page: nothing about the page may be remembered.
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
