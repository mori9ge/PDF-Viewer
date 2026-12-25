using PdfViewer.Core.Sandbox;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>The worker is gone while a request was waiting (decision 168). <see cref="SandboxedDocument"/> decides what follows.</summary>
internal sealed class WorkerLostException(WorkerFailure failure) : Exception($"PDF worker lost: {failure}")
{
    public WorkerFailure Failure { get; } = failure;
}
