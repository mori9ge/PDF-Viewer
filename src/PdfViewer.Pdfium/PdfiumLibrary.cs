using System.Runtime.InteropServices;
using PDFiumCore;
using PdfViewer.Pdfium.Sandbox;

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

    /// <summary>
    /// Like <see cref="EnsureInitialized"/>, but PDFium does not get GDI+ (the print worker, decision 174). PDFium loads that library
    /// while it initializes and uses it for dashed and half-transparent paths, if it is there; into a metafile it draws them for the
    /// resolution of the screen. Without it PDFium takes its other way: dashed pens, and transparency mixed into a picture.
    /// PDFium has no option for it. So this thread has no rights to open any file while PDFium initializes. pdfium.dll itself is
    /// loaded before.
    /// </summary>
    /// <returns>False if GDI+ is there all the same: pages that need it are then refused, never printed wrongly.</returns>
    internal static unsafe bool InitializeWithoutGdiPlus()
    {
        lock (Sync)
        {
            if (_initialized)
            {
                throw new InvalidOperationException("PDFium is already initialized.");
            }

            var library = NativeLibrary.Load("pdfium", typeof(PdfiumLibrary).Assembly, null);
            var initialize = (delegate* unmanaged[Cdecl]<void>)NativeLibrary.GetExport(library, "FPDF_InitLibrary");
            var restricted = SandboxNative.ImpersonateAnonymousToken(SandboxNative.GetCurrentThread());
            try
            {
                initialize();
            }
            finally
            {
                if (restricted && !SandboxNative.RevertToSelf())
                {
                    Environment.FailFast(null); // never go on with half of the rights
                }
            }

            _initialized = true;
            return SandboxNative.GetModuleHandleW("gdiplus.dll") == IntPtr.Zero;
        }
    }
}
