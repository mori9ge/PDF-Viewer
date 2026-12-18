using PDFiumCore;

namespace PdfViewer.Pdfium;

/// <summary>
/// Process-wide PDFium entry point.
/// <para>
/// Threading decision: PDFium is not thread-safe. Besides per-document state it keeps global state
/// (font cache, CPDF_ModuleMgr, the last-error code) that is shared by all documents. Locking per
/// document, or giving each worker its own document instance, would still race on that global state.
/// Therefore every PDFium call in the process, for rendering and for text extraction alike, runs under
/// <see cref="Sync"/>. Parallel workers still pay off: bitmap conversion and freezing run outside the lock.
/// </para>
/// </summary>
public static class PdfiumLibrary
{
    public static readonly object Sync = new();
    private static bool _initialized;

    public static void EnsureInitialized()
    {
        lock (Sync)
        {
            if (_initialized)
            {
                return;
            }

            fpdfview.FPDF_InitLibrary();
            _initialized = true;
        }
    }
}
