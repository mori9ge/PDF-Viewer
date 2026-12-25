using System.IO;
using PDFiumCore;

namespace PdfViewer.Pdfium;

/// <summary>
/// A source document open in this process for the page import of <see cref="PdfiumAssembler"/>. One of the listed exceptions
/// (decision 167): until part 2 of the sandbox, saving, extracting, dragging pages and printing parse the file here, only
/// while they run.
/// </summary>
internal sealed class ImportSource(PdfiumDocument document, bool isOwner) : IDisposable
{
    public PdfiumDocument Document { get; } = document;

    public void Dispose()
    {
        if (isOwner)
        {
            Document.Dispose();
        }
    }
}

/// <summary>A native working copy (<see cref="ISourceDocument.OpenWorkingCopy"/>); disposing closes it and lets go of the file data.</summary>
internal sealed class WorkingCopy : IDisposable
{
    private readonly IDisposable? _data;
    private bool _disposed;

    private WorkingCopy(FpdfDocumentT document, IDisposable? data)
    {
        Document = document;
        _data = data;
    }

    public FpdfDocumentT Document { get; }

    /// <summary>Opens the copy; caller holds the PDFium lock. <paramref name="data"/> keeps the buffer alive (disposed with the copy, also on failure).</summary>
    public static WorkingCopy Load(IntPtr buffer, long length, string? password, IDisposable? data)
    {
        var copy = PdfiumPasswords.LoadMemDocument(buffer, length, password);
        if (copy is null || copy.__Instance == IntPtr.Zero)
        {
            data?.Dispose();
            throw new IOException("Die Arbeitskopie des Dokuments konnte nicht geöffnet werden.");
        }

        return new WorkingCopy(copy, data);
    }

    public void Dispose()
    {
        lock (PdfiumLibrary.Sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            fpdfview.FPDF_CloseDocument(Document);
        }

        _data?.Dispose();
    }
}
