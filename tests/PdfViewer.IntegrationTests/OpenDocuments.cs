using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.IntegrationTests;

/// <summary>Source documents open in the process, whichever way they are read (leak checks).</summary>
internal static class OpenDocuments
{
    public static int Count => PdfiumDocument.LiveCount + SandboxedDocument.LiveCount;
}
