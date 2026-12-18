using System.Runtime.InteropServices;
using PdfViewer.Core.Links;
using PDFiumCore;

namespace PdfViewer.Pdfium;

/// <summary>
/// The bookmarks (outline) of a document through PDFium (L5, decision 95): <c>FPDFBookmark_GetFirstChild</c>,
/// <c>FPDFBookmark_GetNextSibling</c>, <c>FPDFBookmark_GetTitle</c> (UTF-16LE, PDFium decodes PDFDocEncoding and UTF-16
/// titles), the target from <c>FPDFBookmark_GetDest</c> or, without one, a GoTo action (<c>FPDFBookmark_GetAction</c> +
/// <c>FPDFAction_GetDest</c>); page and position like the links (<c>FPDFDest_GetDestPageIndex</c>,
/// <c>FPDFDest_GetLocationInPage</c>). Cycles and limits are handled by <see cref="OutlineBuilder"/>. Caller holds the
/// PDFium lock for the whole walk (handles are only valid while the document is open).
/// </summary>
internal sealed class PdfiumOutline(FpdfDocumentT document) : IOutlineSource<FpdfBookmarkT>
{
    private const uint ActionGoTo = 1;

    public FpdfBookmarkT? FirstChild(FpdfBookmarkT? parent) => Valid(fpdf_doc.FPDFBookmarkGetFirstChild(document, parent));

    public FpdfBookmarkT? NextSibling(FpdfBookmarkT node) => Valid(fpdf_doc.FPDFBookmarkGetNextSibling(document, node));

    public long Identity(FpdfBookmarkT node) => node.__Instance.ToInt64();

    public string Title(FpdfBookmarkT node)
    {
        var length = (int)Math.Min(fpdf_doc.FPDFBookmarkGetTitle(node, IntPtr.Zero, 0), 4 * OutlineBuilder.MaxTitleLength);
        if (length <= 2)
        {
            return string.Empty;
        }

        var buffer = Marshal.AllocHGlobal(length);
        try
        {
            var written = (int)Math.Min(fpdf_doc.FPDFBookmarkGetTitle(node, buffer, (ulong)length), (ulong)length);
            var chars = Math.Max(0, (written / 2) - 1); // without the terminating 0
            return Marshal.PtrToStringUni(buffer, Math.Min(chars, length / 2)) ?? string.Empty;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public LinkDestination? Destination(FpdfBookmarkT node)
    {
        var dest = fpdf_doc.FPDFBookmarkGetDest(document, node);
        if (dest is not null && dest.__Instance != IntPtr.Zero)
        {
            return PdfiumLinks.ReadDestination(document, dest);
        }

        var action = fpdf_doc.FPDFBookmarkGetAction(node);
        return action is not null && action.__Instance != IntPtr.Zero && fpdf_doc.FPDFActionGetType(action) == ActionGoTo
            ? PdfiumLinks.ReadDestination(document, fpdf_doc.FPDFActionGetDest(document, action))
            : null;
    }

    private static FpdfBookmarkT? Valid(FpdfBookmarkT? node) => node is null || node.__Instance == IntPtr.Zero ? null : node;
}
