using System.IO;
using PdfViewer.Core.Sandbox;

namespace PdfViewer.Pdfium;

/// <summary>
/// A file could not be put together in its worker process (decision 171). The message is for the user and names no file. Nothing
/// of the document changed, and it may be tried again; it is never tried in this process instead.
/// </summary>
public sealed class WritingFailedException : IOException
{
    public WritingFailedException()
        : this(WorkerFailure.Crashed)
    {
    }

    public WritingFailedException(string message)
        : base(message)
    {
    }

    public WritingFailedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public WritingFailedException(WorkerFailure failure, Exception? innerException = null)
        : base(WorkerFailureText.WriteFailed(failure), innerException) => Failure = failure;

    /// <summary>Why the worker is gone; null: it answered that PDFium cannot do it.</summary>
    public WorkerFailure? Failure { get; }
}
