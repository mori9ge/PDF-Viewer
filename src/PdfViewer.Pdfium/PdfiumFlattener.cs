using System.IO;
using PDFiumCore;

namespace PdfViewer.Pdfium;

/// <summary>
/// Burns the form widgets of a page into its content without touching its other annotations (decision 43).
/// <c>FPDFPage_Flatten</c> alone would remove every annotation of the page (links, notes, markups). Instead:
/// <list type="number">
/// <item>the page is imported into a scratch document; there all annotations except widgets are removed and the page is
/// flattened (the widgets with their current normal appearance become page content);</item>
/// <item>that page becomes a form XObject of the target document (<c>FPDF_NewXObjectFromPage</c>), which replaces the
/// target page's content objects;</item>
/// <item>only the widgets are removed from the target page.</item>
/// </list>
/// The text layer stays extractable (text in form XObjects), nothing is rasterized. Caller does not hold the lock.
/// </summary>
internal static class PdfiumFlattener
{
    private const int SubtypeWidget = 20;
    private const int FlatPrint = 1;

    public static void FlattenWidgets(FpdfDocumentT document, int pageIndex)
    {
        lock (PdfiumLibrary.Sync)
        {
            if (!HasWidgets(document, pageIndex))
            {
                return;
            }

            var scratch = fpdf_edit.FPDF_CreateNewDocument();
            FpdfXobjectT? xobject = null;
            try
            {
                var index = pageIndex;
                if (fpdf_ppo.FPDF_ImportPagesByIndex(scratch, document, ref index, 1, 0) == 0)
                {
                    throw new PdfAssemblyException(Core.Sandbox.WorkerError.PagesNotCopied, $"Seite {pageIndex + 1}: Formularfelder konnten nicht eingebrannt werden.");
                }

                var copy = fpdfview.FPDF_LoadPage(scratch, 0);
                try
                {
                    RemoveAnnotations(copy, widgets: false);
                    fpdf_flatten.FPDFPageFlatten(copy, FlatPrint);
                }
                finally
                {
                    fpdfview.FPDF_ClosePage(copy);
                }

                xobject = fpdf_ppo.FPDF_NewXObjectFromPage(document, scratch, 0);
                var page = fpdfview.FPDF_LoadPage(document, pageIndex);
                try
                {
                    for (var i = fpdf_edit.FPDFPageCountObjects(page) - 1; i >= 0; i--)
                    {
                        var obj = fpdf_edit.FPDFPageGetObject(page, i);
                        if (fpdf_edit.FPDFPageRemoveObject(page, obj) != 0)
                        {
                            fpdf_edit.FPDFPageObjDestroy(obj);
                        }
                    }

                    fpdf_edit.FPDFPageInsertObject(page, fpdf_ppo.FPDF_NewFormObjectFromXObject(xobject));
                    if (fpdf_edit.FPDFPageGenerateContent(page) == 0)
                    {
                        throw new PdfAssemblyException(Core.Sandbox.WorkerError.PagesNotCopied, $"Seite {pageIndex + 1}: Seiteninhalt konnte nicht geschrieben werden.");
                    }

                    RemoveAnnotations(page, widgets: true);
                }
                finally
                {
                    fpdfview.FPDF_ClosePage(page);
                }
            }
            finally
            {
                if (xobject is not null)
                {
                    fpdf_ppo.FPDF_CloseXObject(xobject);
                }

                fpdfview.FPDF_CloseDocument(scratch);
            }
        }
    }

    private static bool HasWidgets(FpdfDocumentT document, int pageIndex)
    {
        var page = fpdfview.FPDF_LoadPage(document, pageIndex);
        try
        {
            for (var i = 0; i < fpdf_annot.FPDFPageGetAnnotCount(page); i++)
            {
                if (SubtypeOf(page, i) == SubtypeWidget)
                {
                    return true;
                }
            }

            return false;
        }
        finally
        {
            fpdfview.FPDF_ClosePage(page);
        }
    }

    /// <summary>Removes the widgets (or all other annotations) of a loaded page.</summary>
    private static void RemoveAnnotations(FpdfPageT page, bool widgets)
    {
        for (var i = fpdf_annot.FPDFPageGetAnnotCount(page) - 1; i >= 0; i--)
        {
            if ((SubtypeOf(page, i) == SubtypeWidget) == widgets)
            {
                fpdf_annot.FPDFPageRemoveAnnot(page, i);
            }
        }
    }

    private static int SubtypeOf(FpdfPageT page, int index)
    {
        var annot = fpdf_annot.FPDFPageGetAnnot(page, index);
        if (annot is null || annot.__Instance == IntPtr.Zero)
        {
            return -1;
        }

        try
        {
            return fpdf_annot.FPDFAnnotGetSubtype(annot);
        }
        finally
        {
            fpdf_annot.FPDFPageCloseAnnot(annot);
        }
    }
}
