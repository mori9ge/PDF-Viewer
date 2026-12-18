using System.Runtime.InteropServices;
using System.Text;
using PdfViewer.Core;
using PdfViewer.Core.Links;
using PDFiumCore;

namespace PdfViewer.Pdfium;

/// <summary>
/// Reads the links of a page with PDFium (J4.1): /Link annotations with their action or destination
/// (<c>FPDFAnnot_GetLink</c>, <c>FPDFLink_GetAction</c>, <c>FPDFAction_GetURIPath</c>, <c>FPDFLink_GetDest</c>) and URLs
/// PDFium recognizes in the text layer (<c>FPDFLink_LoadWebLinks</c>). The caller holds <see cref="PdfiumLibrary.Sync"/>
/// and a loaded page; every FPDF_ANNOTATION, FPDF_TEXTPAGE and FPDF_PAGELINK handle is closed in a finally block.
/// <para>
/// Annotations are enumerated through the annotation API instead of <c>FPDFLink_Enumerate</c>: same objects, but the
/// PDFiumCore wrapper of the latter has no usable out parameter for the link handle.
/// </para>
/// </summary>
internal static class PdfiumLinks
{
    private const int SubtypeLink = 2;

    // FPDFAction_GetType results.
    private const uint ActionGoTo = 1;
    private const uint ActionUri = 3;
    private const uint ActionRemoteGoTo = 2;
    private const uint ActionLaunch = 4;
    private const uint ActionEmbeddedGoTo = 5;

    /// <summary>Longest address read from a file; longer ones are cut (and then rejected by <see cref="LinkPolicy"/>).</summary>
    private const int MaxTargetLength = 8192;

    /// <summary>
    /// All links of the page in page coordinates, clipped to <paramref name="visible"/> (the CropBox); links outside of it
    /// are dropped. Annotation links come first in file order, then the URLs of the text.
    /// </summary>
    /// <param name="userToPage">PDF user space to page coordinates (the page matrix of text extraction).</param>
    public static List<PageLink> Read(FpdfDocumentT document, FpdfPageT page, Affine userToPage, RectD visible, CancellationToken cancellationToken)
    {
        var result = new List<PageLink>();
        ReadAnnotationLinks(document, page, userToPage, visible, result, cancellationToken);
        ReadTextLinks(page, userToPage, visible, result);
        return result;
    }

    private static void ReadAnnotationLinks(FpdfDocumentT document, FpdfPageT page, Affine userToPage, RectD visible, List<PageLink> result, CancellationToken cancellationToken)
    {
        var count = fpdf_annot.FPDFPageGetAnnotCount(page);
        for (var i = 0; i < count; i++)
        {
            if ((i & 63) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var annot = fpdf_annot.FPDFPageGetAnnot(page, i);
            if (annot is null || annot.__Instance == IntPtr.Zero)
            {
                continue;
            }

            try
            {
                if (fpdf_annot.FPDFAnnotGetSubtype(annot) != SubtypeLink)
                {
                    continue;
                }

                var link = fpdf_annot.FPDFAnnotGetLink(annot);
                if (link is null || link.__Instance == IntPtr.Zero)
                {
                    continue;
                }

                var rects = ReadAreas(annot, link, userToPage, visible);
                if (rects.Count == 0)
                {
                    continue;
                }

                var (kind, target, destination) = ReadTarget(document, link);
                result.Add(new PageLink(kind, rects, target, destination, PageLinkOrigin.Annotation));
            }
            finally
            {
                fpdf_annot.FPDFPageCloseAnnot(annot);
            }
        }
    }

    /// <summary>The active areas: the /QuadPoints (each as its bounding box) when they lie inside /Rect, else /Rect.</summary>
    private static List<RectD> ReadAreas(FpdfAnnotationT annot, FpdfLinkT link, Affine userToPage, RectD visible)
    {
        var rects = new List<RectD>();
        using var r = new FS_RECTF_();
        if (fpdf_annot.FPDFAnnotGetRect(annot, r) == 0)
        {
            return rects;
        }

        var bounds = userToPage.TransformRect(r.Left, r.Top, r.Right, r.Bottom);
        var quads = fpdf_doc.FPDFLinkCountQuadPoints(link);
        for (var k = 0; k < quads; k++)
        {
            using var q = new FS_QUADPOINTSF();
            if (fpdf_doc.FPDFLinkGetQuadPoints(link, k, q) == 0)
            {
                continue;
            }

            var p = new[] { userToPage.Transform(q.X1, q.Y1), userToPage.Transform(q.X2, q.Y2), userToPage.Transform(q.X3, q.Y3), userToPage.Transform(q.X4, q.Y4) };
            var quad = RectD.FromLtrb(p.Min(v => v.X), p.Min(v => v.Y), p.Max(v => v.X), p.Max(v => v.Y));

            // PDF 32000-1, 12.5.6.5: quadrilaterals outside /Rect are ignored (and then /Rect counts).
            if (quad.IsEmpty || !bounds.Inflate(1, 1).Contains(new PointD(quad.Left, quad.Top)) || !bounds.Inflate(1, 1).Contains(new PointD(quad.Right, quad.Bottom)))
            {
                rects.Clear();
                break;
            }

            rects.Add(quad);
        }

        if (rects.Count == 0)
        {
            rects.Add(bounds);
        }

        return Clip(rects, visible);
    }

    /// <summary>Kind, address and destination of a link annotation (its /A action, else its /Dest).</summary>
    private static (PageLinkKind Kind, string? Target, LinkDestination? Destination) ReadTarget(FpdfDocumentT document, FpdfLinkT link)
    {
        var action = fpdf_doc.FPDFLinkGetAction(link);
        if (action is not null && action.__Instance != IntPtr.Zero)
        {
            switch (fpdf_doc.FPDFActionGetType(action))
            {
                case ActionUri:
                    var uri = ReadUri(document, action);
                    return uri is null ? (PageLinkKind.Unsupported, null, null) : (PageLinkKind.Uri, uri, null);
                case ActionGoTo:
                    var goTo = ReadDestination(document, fpdf_doc.FPDFActionGetDest(document, action));
                    return goTo is null ? (PageLinkKind.Unsupported, "GoTo", null) : (PageLinkKind.Internal, null, goTo);
                case ActionRemoteGoTo:
                case ActionLaunch:
                case ActionEmbeddedGoTo:
                    return (PageLinkKind.Unsupported, ReadFilePath(action), null);
                default:
                    // JavaScript, Named, SubmitForm, … (PDFACTION_UNSUPPORTED)
                    return (PageLinkKind.Unsupported, null, null);
            }
        }

        var destination = ReadDestination(document, fpdf_doc.FPDFLinkGetDest(document, link));
        return destination is null ? (PageLinkKind.Unsupported, null, null) : (PageLinkKind.Internal, null, destination);
    }

    /// <summary>
    /// The URI of an action. PDF stores it as a byte string (7-bit ASCII by the standard); UTF-8 is accepted, any other
    /// byte sequence is read as Latin-1, so nothing is lost silently (the policy then sees the real characters).
    /// </summary>
    private static string? ReadUri(FpdfDocumentT document, FpdfActionT action)
    {
        var length = (int)Math.Min(fpdf_doc.FPDFActionGetURIPath(document, action, IntPtr.Zero, 0), MaxTargetLength + 1);
        if (length <= 1)
        {
            return length == 1 ? string.Empty : null;
        }

        var buffer = Marshal.AllocHGlobal(length);
        try
        {
            var written = (int)Math.Min(fpdf_doc.FPDFActionGetURIPath(document, action, buffer, (ulong)length), (ulong)length);
            var bytes = new byte[Math.Max(0, written)];
            Marshal.Copy(buffer, bytes, 0, bytes.Length);
            var end = Array.IndexOf(bytes, (byte)0);
            return DecodeBytes(bytes.AsSpan(0, end < 0 ? bytes.Length : end));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>UTF-8 if the bytes are valid UTF-8, else Latin-1 (every byte one character).</summary>
    internal static string DecodeBytes(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    /// <summary>The file of a Launch or GoToR action (shown in diagnostics only, never opened).</summary>
    private static string? ReadFilePath(FpdfActionT action)
    {
        var length = (int)Math.Min(fpdf_doc.FPDFActionGetFilePath(action, IntPtr.Zero, 0), MaxTargetLength + 1);
        if (length <= 1)
        {
            return null;
        }

        var buffer = Marshal.AllocHGlobal(length);
        try
        {
            var written = (int)Math.Min(fpdf_doc.FPDFActionGetFilePath(action, buffer, (ulong)length), (ulong)length);
            var bytes = new byte[Math.Max(0, written)];
            Marshal.Copy(buffer, bytes, 0, bytes.Length);
            var end = Array.IndexOf(bytes, (byte)0);
            return DecodeBytes(bytes.AsSpan(0, end < 0 ? bytes.Length : end));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>Page and position of a destination (explicit or named; PDFium resolves names), or null.</summary>
    internal static LinkDestination? ReadDestination(FpdfDocumentT document, FpdfDestT? dest)
    {
        if (dest is null || dest.__Instance == IntPtr.Zero)
        {
            return null;
        }

        var pageIndex = fpdf_doc.FPDFDestGetDestPageIndex(document, dest);
        if (pageIndex < 0)
        {
            return null;
        }

        int hasX = 0, hasY = 0, hasZoom = 0;
        float x = 0, y = 0, zoom = 0;
        if (fpdf_doc.FPDFDestGetLocationInPage(dest, ref hasX, ref hasY, ref hasZoom, ref x, ref y, ref zoom) == 0)
        {
            return new LinkDestination(pageIndex, null, null);
        }

        return new LinkDestination(pageIndex, hasX != 0 && float.IsFinite(x) ? x : null, hasY != 0 && float.IsFinite(y) ? y : null);
    }

    /// <summary>
    /// URLs PDFium recognizes in the text (<c>FPDFLink_LoadWebLinks</c>): one link per URL, one rectangle per text line.
    /// PDFium completes "www.example.com" to "http://www.example.com"; such a link keeps the words as written, so
    /// <see cref="LinkPolicy"/> normalizes them to https and shows the final address (J4.2). E-mail addresses arrive as
    /// "mailto:" and are rejected by the policy.
    /// </summary>
    private static void ReadTextLinks(FpdfPageT page, Affine userToPage, RectD visible, List<PageLink> result)
    {
        var textPage = fpdf_text.FPDFTextLoadPage(page);
        if (textPage is null || textPage.__Instance == IntPtr.Zero)
        {
            return;
        }

        try
        {
            var webLinks = fpdf_text.FPDFLinkLoadWebLinks(textPage);
            if (webLinks is null || webLinks.__Instance == IntPtr.Zero)
            {
                return;
            }

            try
            {
                var count = fpdf_text.FPDFLinkCountWebLinks(webLinks);
                for (var i = 0; i < count; i++)
                {
                    var url = ReadWebLinkUrl(webLinks, i);
                    if (string.IsNullOrEmpty(url))
                    {
                        continue;
                    }

                    var rects = new List<RectD>();
                    var rectCount = fpdf_text.FPDFLinkCountRects(webLinks, i);
                    for (var k = 0; k < rectCount; k++)
                    {
                        double left = 0, top = 0, right = 0, bottom = 0;
                        if (fpdf_text.FPDFLinkGetRect(webLinks, i, k, ref left, ref top, ref right, ref bottom) != 0)
                        {
                            rects.Add(userToPage.TransformRect(left, top, right, bottom));
                        }
                    }

                    rects = Clip(rects, visible);
                    if (rects.Count == 0)
                    {
                        continue;
                    }

                    var written = ReadWebLinkText(textPage, webLinks, i);
                    var target = written is not null && url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                                 written.StartsWith("www.", StringComparison.OrdinalIgnoreCase) && !written.Contains("://", StringComparison.Ordinal)
                        ? written
                        : url;
                    result.Add(new PageLink(PageLinkKind.Uri, rects, target, null, PageLinkOrigin.Text));
                }
            }
            finally
            {
                fpdf_text.FPDFLinkCloseWebLinks(webLinks);
            }
        }
        finally
        {
            fpdf_text.FPDFTextClosePage(textPage);
        }
    }

    private static string? ReadWebLinkUrl(FpdfPagelinkT webLinks, int index)
    {
        ushort probe = 0;
        var length = fpdf_text.FPDFLinkGetURL(webLinks, index, ref probe, 0);
        if (length <= 1)
        {
            return null;
        }

        length = Math.Min(length, MaxTargetLength + 1);
        var buffer = new ushort[length];
        var written = fpdf_text.FPDFLinkGetURL(webLinks, index, ref buffer[0], length);
        return Utf16(buffer, written);
    }

    /// <summary>The characters of the URL as they stand in the text (trimmed), or null.</summary>
    private static string? ReadWebLinkText(FpdfTextpageT textPage, FpdfPagelinkT webLinks, int index)
    {
        int start = 0, count = 0;
        if (fpdf_text.FPDFLinkGetTextRange(webLinks, index, ref start, ref count) == 0 || count <= 0 || count > MaxTargetLength)
        {
            return null;
        }

        var buffer = new ushort[count + 1];
        var written = fpdf_text.FPDFTextGetText(textPage, start, count, ref buffer[0]);
        return Utf16(buffer, written)?.Trim();
    }

    /// <summary>A UTF-16 buffer of <paramref name="written"/> code units including the terminating zero.</summary>
    private static string? Utf16(ushort[] buffer, int written)
    {
        var length = Math.Min(Math.Max(0, written - 1), buffer.Length);
        if (length == 0)
        {
            return null;
        }

        var chars = new char[length];
        for (var i = 0; i < length; i++)
        {
            chars[i] = (char)buffer[i];
        }

        var end = Array.IndexOf(chars, '\0');
        return new string(chars, 0, end < 0 ? length : end);
    }

    /// <summary>Rectangles clipped to the visible page; empty ones (outside the CropBox) are dropped.</summary>
    private static List<RectD> Clip(List<RectD> rects, RectD visible)
    {
        var clipped = new List<RectD>(rects.Count);
        foreach (var r in rects)
        {
            var c = r.Intersect(visible);
            if (!c.IsEmpty)
            {
                clipped.Add(c);
            }
        }

        return clipped;
    }
}
