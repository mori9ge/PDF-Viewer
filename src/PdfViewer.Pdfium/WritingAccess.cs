using System.IO;
using PDFiumCore;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Sandbox;

namespace PdfViewer.Pdfium;

/// <summary>A source as <see cref="PageAssembly"/> needs it: in the writing worker a file mapped there, in the app only its own pages.</summary>
internal interface IAssemblySource
{
    /// <summary>The form fields (its source id is the one of the pages), or null if forms are not handled.</summary>
    FormModel? Model { get; }

    /// <summary>Edited values, under the same source id.</summary>
    FormFieldValueStore Values { get; }

    /// <summary>The document for importing its pages.</summary>
    ImportSource OpenForImport();

    /// <summary>
    /// A document of its own on the file as it is on disk, without the changes of the session (taken-over annotations, form
    /// values): the base of a save that keeps the form fillable (decision 43) or the structure of a whole document (decision 81).
    /// </summary>
    WorkingCopy OpenWorkingCopy();
}

/// <summary>PDFium could not put the pages together. The worker sends only <see cref="Error"/>.</summary>
internal sealed class PdfAssemblyException(WorkerError error, string message) : IOException(message)
{
    public WorkerError Error { get; } = error;
}

/// <summary>A source document open for the page import of <see cref="PageAssembly"/>.</summary>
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

/// <summary>A native working copy (<see cref="IAssemblySource.OpenWorkingCopy"/>); disposing closes it. The file data belongs to the caller.</summary>
internal sealed class WorkingCopy : IDisposable
{
    private bool _disposed;

    private WorkingCopy(FpdfDocumentT document) => Document = document;

    public FpdfDocumentT Document { get; }

    /// <summary>The opened copy; caller holds the PDFium lock.</summary>
    public static WorkingCopy Of(FpdfDocumentT? document) => document is not null && document.__Instance != IntPtr.Zero
        ? new WorkingCopy(document)
        : throw new PdfAssemblyException(WorkerError.SourceUnreadable, "Die Arbeitskopie des Dokuments konnte nicht geöffnet werden.");

    public void Dispose()
    {
        lock (PdfiumLibrary.Sync)
        {
            if (!_disposed)
            {
                _disposed = true;
                fpdfview.FPDF_CloseDocument(Document);
            }
        }
    }
}
