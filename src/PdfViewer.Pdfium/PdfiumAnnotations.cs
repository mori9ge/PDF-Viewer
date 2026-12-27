using System.Globalization;
using System.Text;

using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Security;
using PdfViewer.Core.Text;
using PDFiumCore;

namespace PdfViewer.Pdfium;

/// <summary>
/// Reads and writes PDF Highlight, Ink and FreeText annotations and the comments on them with PDFium's annotation API. All methods expect the caller to
/// hold <see cref="PdfiumLibrary.Sync"/> and a loaded page; every FPDF_ANNOTATION handle is closed in a finally block.
/// <list type="bullet">
/// <item>Coordinates: annotations of the viewer are in page coordinates (top-left origin, own /Rotate and CropBox
/// applied, see <c>PageTransform</c>); PDF annotations are in user space. The conversion uses the same page matrix as
/// text extraction (<see cref="PdfiumDocument.GetPageToDisplayMatrix"/>).</item>
/// <item>/QuadPoints are written in the order viewers use (upper left, upper right, lower left, lower right per line);
/// PDFium's appearance generator takes points 2 and 3 as opposite corners, which holds for this order.</item>
/// <item>Appearance streams: PDFium generates them (Highlight with blend mode Multiply, Ink as round strokes) when it
/// lists the page's annotations for rendering; <see cref="GenerateAppearances"/> triggers that once for those written here, so the
/// saved file carries them and viewers that do not generate appearances show the annotations as well.</item>
/// </list>
/// </summary>
internal static class PdfiumAnnotations
{
    private const int SubtypeText = 1;
    private const int SubtypeFreeText = 3;
    private const int SubtypeLine = 4;
    private const int SubtypePolyline = 8;
    private const int SubtypeHighlight = 9;
    private const int SubtypeUnderline = 10;
    private const int SubtypeCaret = 14;
    private const int SubtypeInk = 15;
    private const int SubtypeFileAttachment = 17;
    private const int SubtypeWidget = 20;
    private const int FlagPrint = 4;

    private const int SubtypePopup = 16;
    private const int FlagHidden = 2;

    /// <summary>Hidden or NoView: not on the screen, so not in the viewer either. It stays in the file as it is.</summary>
    private const int FlagsInvisible = 2 | 32;

    /// <summary>ReadOnly, Locked or LockedContents.</summary>
    private const int FlagsLocked = 64 | 128 | 512;

    /// <summary>Hidden, Print, NoZoom, NoRotate: what other programs give answers.</summary>
    private const int FlagsOfAnswer = 2 | 4 | 8 | 16;

    /// <summary>Status of a comment as in PDF 32000-1, 12.5.6.3.</summary>
    private const string ReviewModel = "Review";
    private const string ResolvedState = "Completed";
    private const string OpenState = "None";

    /// <summary>
    /// Private key of text boxes written here: alignment and text rotation ("q=1 r=90"). PDFium has no function to set
    /// number values of annotations, so /Q and /Rotate cannot be written; the appearance stream carries both anyway.
    /// </summary>
    private const string TextBoxKey = "PdfViewerTextBox";

    /// <summary>
    /// Reads all Highlight, Ink and supported FreeText annotations of the page and removes them from it (the viewer
    /// draws and writes them from now on, so they are neither rendered twice nor saved twice). Other annotations stay
    /// on the page, also FreeText with rich text or callouts (shown by PDFium, kept unchanged); of those with a comment
    /// (sticky notes, underlined text, shapes, stamps) the text is read (<see cref="ForeignComment"/>, decision 182).
    /// </summary>
    /// <param name="userToPage">PDF user space to page coordinates.</param>
    /// <param name="pageRotation">The page's own /Rotate in degrees (text boxes store their rotation relative to user space).</param>
    public static List<Annotation> ReadAndRemove(FpdfPageT page, Affine userToPage, int pageRotation = 0)
    {
        var result = new List<Annotation>();
        var remove = new SortedSet<int>();
        var positions = Positions(page);
        var answers = ReadAnswers(page, positions);
        var ofComments = answers.Values.SelectMany(a => a).Select(a => a.Index).ToHashSet();
        for (var k = 0; k < positions.Count; k++)
        {
            if (ofComments.Contains(k))
            {
                continue;
            }

            var annot = fpdf_annot.FPDFPageGetAnnot(page, positions[k]);
            try
            {
                var flags = fpdf_annot.FPDFAnnotGetFlags(annot);
                if ((flags & FlagsInvisible) != 0 || fpdf_annot.FPDFAnnotHasKey(annot, "State") != 0)
                {
                    continue;
                }

                var subtype = fpdf_annot.FPDFAnnotGetSubtype(annot);
                Annotation? annotation = subtype switch
                {
                    SubtypeHighlight => ReadHighlight(annot, userToPage),
                    SubtypeInk => ReadInk(annot, userToPage),
                    SubtypeFreeText => ReadFreeText(annot, userToPage, pageRotation),
                    _ => null,
                };
                if (annotation is not null)
                {
                    remove.Add(positions[k]);
                }
                else if (!CanCarryComment(subtype))
                {
                    continue;
                }
                else
                {
                    annotation = ReadForeignComment(annot, subtype, userToPage);
                }

                var (comment, cut) = subtype == SubtypeFreeText ? (string.Empty, false) : CommentText.FromFile(GetString(annot, "Contents"));
                if (annotation is HighlightAnnotation or InkAnnotation or TextBoxAnnotation || (annotation is not null && (!string.IsNullOrWhiteSpace(comment) || answers.ContainsKey(k))))
                {
                    // An answer whose comment is not shown stands for itself. Programs often put it exactly on its parent: below it, a click there opens the parent.
                    result.Insert(annotation is ForeignComment && IsReply(page, annot) ? 0 : result.Count,
                        (subtype == SubtypeFreeText ? annotation : WithComment(annot, annotation, comment, cut)) with { FileIndex = k, IsReadOnly = cut || annotation is ForeignComment || (flags & FlagsLocked) != 0, Thread = ThreadOf(answers.GetValueOrDefault(k)) });
                    remove.UnionWith((answers.GetValueOrDefault(k) ?? new List<Answer>()).Where(a => a.State is null).Select(a => positions[a.Index])); // the card shows them
                }
            }
            finally
            {
                fpdf_annot.FPDFPageCloseAnnot(annot);
            }
        }

        foreach (var position in remove.Reverse())
        {
            fpdf_annot.FPDFPageRemoveAnnot(page, position);
        }

        return result;
    }

    // ---------------------------------------------------------------- answers and status (decision 187)

    /// <summary>A Text annotation that refers to another one: an answer, or an entry about the status of a comment.</summary>
    /// <param name="Index">Where it stands (<see cref="Annotation.FileIndex"/>).</param>
    /// <param name="Parent">What it refers to directly.</param>
    /// <param name="State">/State of a status entry; null for an answer.</param>
    private sealed record Answer(int Index, int Parent, CommentReply Reply, string? State, string Model);

    /// <summary>The answers of a page by the comment they belong to in the end; those to comments that are not shown are left out.</summary>
    private static Dictionary<int, List<Answer>> ReadAnswers(FpdfPageT page, List<int> positions)
    {
        var found = new Dictionary<int, Answer>();
        var indexOf = new Dictionary<int, int>();
        for (var k = 0; k < positions.Count; k++)
        {
            indexOf[positions[k]] = k;
        }

        for (var k = 0; k < positions.Count; k++)
        {
            var annot = fpdf_annot.FPDFPageGetAnnot(page, positions[k]);
            try
            {
                if (fpdf_annot.FPDFAnnotGetSubtype(annot) == SubtypeText && fpdf_annot.FPDFAnnotHasKey(annot, "IRT") != 0
                    && indexOf.TryGetValue(LinkedPosition(page, annot, "IRT"), out var parent))
                {
                    found.Add(k, ReadAnswer(annot, k, parent));
                }
            }
            finally
            {
                fpdf_annot.FPDFPageCloseAnnot(annot);
            }
        }

        var result = new Dictionary<int, List<Answer>>();
        foreach (var answer in found.Values)
        {
            var root = answer.Parent;
            for (var steps = 0; steps < found.Count && found.TryGetValue(root, out var next); steps++)
            {
                root = next.Parent;
            }

            if (!found.ContainsKey(root) && ShowsComment(page, positions[root]))
            {
                if (!result.TryGetValue(root, out var list))
                {
                    result.Add(root, list = new List<Answer>());
                }

                list.Add(answer);
            }
        }

        return result;
    }

    private static bool ShowsComment(FpdfPageT page, int position)
    {
        var annot = fpdf_annot.FPDFPageGetAnnot(page, position);
        try
        {
            return CanCarryComment(fpdf_annot.FPDFAnnotGetSubtype(annot)) && (fpdf_annot.FPDFAnnotGetFlags(annot) & FlagsInvisible) == 0;
        }
        finally
        {
            fpdf_annot.FPDFPageCloseAnnot(annot);
        }
    }

    private static Answer ReadAnswer(FpdfAnnotationT annot, int index, int parent)
    {
        var (text, cut) = CommentText.FromFile(GetString(annot, "Contents"));
        var content = cut || text.Length == 0 ? CommentContent.Plain(text) : CommentRichText.FromFile(GetString(annot, "RC"), text);
        var reply = new CommentReply(AnnotationIds.Next(), content, CommentByline.NormalizeName(GetString(annot, "T")), ReadDate(annot))
        {
            FileIndex = index,
            IsReadOnly = cut || (fpdf_annot.FPDFAnnotGetFlags(annot) & FlagsLocked) != 0,
        };
        return new Answer(index, parent, reply, fpdf_annot.FPDFAnnotHasKey(annot, "State") != 0 ? GetString(annot, "State") : null, GetString(annot, "StateModel"));
    }

    private static DateTimeOffset? ReadDate(FpdfAnnotationT annot) =>
        CommentByline.FromFile(GetString(annot, "M")) ?? CommentByline.FromFile(GetString(annot, "CreationDate"));

    /// <summary>
    /// In the order of the file, which is the one they were written in: the date of an answer changes when it is edited. The status is what
    /// the latest entry about the comment itself says.
    /// </summary>
    private static CommentThread ThreadOf(List<Answer>? answers)
    {
        if (answers is null)
        {
            return CommentThread.Empty;
        }

        var ordered = answers.OrderBy(a => a.Reply.Modified ?? DateTimeOffset.MinValue).ThenBy(a => a.Index).ToList();
        var replies = new List<CommentReply>();
        var idOf = new Dictionary<int, long>();
        foreach (var answer in answers.Where(a => a.State is null).OrderBy(a => a.Index))
        {
            replies.Add(answer.Reply with { InReplyTo = idOf.TryGetValue(answer.Parent, out var id) ? id : null });
            idOf.Add(answer.Index, answer.Reply.Id);
        }

        var all = answers.Select(a => a.Index).ToHashSet();
        var last = ordered.LastOrDefault(a => a.State is not null && a.Model == ReviewModel && !all.Contains(a.Parent));
        var status = last is null ? CommentStatus.Open : new CommentStatus(last.State == ResolvedState, last.Reply.Author, last.Reply.Modified);
        return CommentThread.Create(replies, status, ordered.Where(a => a.State is not null).Select(a => a.Index));
    }

    /// <summary>
    /// Writes the new answers of a comment and its status. Like other programs do it they are hidden on the page (nothing covers the
    /// text, nothing is printed); viewers show them with the comment.
    /// </summary>
    private static void WriteAnswers(FpdfPageT page, Annotation annotation, bool newStatus, int parent, List<AnnotationLink> links)
    {
        void Write(CommentContent content, string author, DateTimeOffset? modified, string? state)
        {
            var annot = Create(page, SubtypeText);
            try
            {
                using var rect = new FS_RECTF_();
                var comment = fpdf_annot.FPDFPageGetAnnot(page, parent);
                fpdf_annot.FPDFAnnotGetRect(comment, rect);
                fpdf_annot.FPDFPageCloseAnnot(comment);
                fpdf_annot.FPDFAnnotSetRect(annot, rect);
                fpdf_annot.FPDFAnnotSetFlags(annot, FlagsOfAnswer);
                WriteComment(annot, content, author, modified, isNew: true);
                if (state is not null)
                {
                    SetString(annot, "StateModel", ReviewModel);
                    SetString(annot, "State", state);
                }

                var link = AnnotationLink.Create(parent, fpdf_annot.FPDFPageGetAnnotCount(page) - 1);
                SetString(annot, "IRT", link.Placeholder);
                links.Add(link);
            }
            finally
            {
                fpdf_annot.FPDFPageCloseAnnot(annot);
            }
        }

        foreach (var reply in annotation.Thread.Replies.Where(r => r.FileIndex < 0))
        {
            Write(reply.Content, reply.Author, reply.Modified, null);
        }

        if (newStatus)
        {
            var status = annotation.Thread.Status;
            Write(CommentContent.Plain(status.IsResolved ? "Gelöst" : "Wieder geöffnet"), status.Author, status.Modified, status.IsResolved ? ResolvedState : OpenState);
        }
    }

    /// <summary>Another text for an answer of the file.</summary>
    private static void UpdateAnswer(FpdfPageT page, int position, CommentReply reply)
    {
        var annot = fpdf_annot.FPDFPageGetAnnot(page, position);
        if (fpdf_annot.FPDFAnnotGetSubtype(annot) == SubtypeText)
        {
            WriteComment(annot, reply.Content, reply.Author, reply.Modified, isNew: false);
        }

        fpdf_annot.FPDFPageCloseAnnot(annot);
    }

    /// <summary>
    /// Where the page's annotations stand, without form fields and pop-up windows: the position in this list is
    /// <see cref="Annotation.FileIndex"/>. Those two do not count because they can be gone when the annotations are written (flattened
    /// form, <see cref="DetachLostPopups"/>); an edit would then hit the wrong annotation.
    /// </summary>
    private static List<int> Positions(FpdfPageT page)
    {
        var result = new List<int>();
        var count = fpdf_annot.FPDFPageGetAnnotCount(page);
        for (var i = 0; i < count; i++)
        {
            var annot = fpdf_annot.FPDFPageGetAnnot(page, i);
            if (annot is null || annot.__Instance == IntPtr.Zero)
            {
                continue;
            }

            if (fpdf_annot.FPDFAnnotGetSubtype(annot) is not (SubtypeWidget or SubtypePopup))
            {
                result.Add(i);
            }

            fpdf_annot.FPDFPageCloseAnnot(annot);
        }

        return result;
    }

    /// <summary>
    /// Changes the annotations of a page as the user has (decision 183). Whatever <paramref name="edits"/> do not mention is not touched.
    /// </summary>
    /// <param name="pageToUser">Page coordinates to PDF user space.</param>
    /// <param name="pageRotation">/Rotate of the page whose page coordinates the annotations use (the source page's own one).</param>
    /// <returns>What new answers refer to: PDFium cannot write references (<see cref="AnnotationLink"/>).</returns>
    public static IReadOnlyList<AnnotationLink> Apply(FpdfPageT page, IReadOnlyList<AnnotationEdit> edits, Affine pageToUser, int pageRotation = 0)
    {
        // All positions are those before the first change.
        var positions = Positions(page);
        var add = new List<AnnotationEdit>();
        var updated = new List<(int Position, AnnotationEdit Edit)>();
        var remove = new SortedSet<int>();
        var recolored = new List<int>();
        foreach (var edit in edits)
        {
            var position = edit.FileIndex >= 0 && edit.FileIndex < positions.Count ? positions[edit.FileIndex] : -1;
            switch (edit.Kind)
            {
                case AnnotationEditKind.Remove when position >= 0:
                    MarkForRemoval(page, position, remove);
                    break;
                case AnnotationEditKind.UpdateReply when position >= 0:
                    UpdateAnswer(page, position, edit.Reply!);
                    break;
                case AnnotationEditKind.Update when position < 0 || !Update(page, position, edit):
                case AnnotationEditKind.Add:
                    add.Add(edit);
                    break;
                case AnnotationEditKind.Update:
                    updated.Add((position, edit));
                    if (edit.NewColor)
                    {
                        recolored.Add(position);
                    }

                    break;
            }
        }

        foreach (var position in remove.Reverse())
        {
            fpdf_annot.FPDFPageRemoveAnnot(page, position);
        }

        int Now(int position) => position - remove.Count(r => r < position);
        var made = recolored.Select(Now).ToHashSet();
        var answered = updated.Select(u => (Position: Now(u.Position), u.Edit)).ToList();
        var before = fpdf_annot.FPDFPageGetAnnotCount(page);
        foreach (var edit in add)
        {
            answered.Add((fpdf_annot.FPDFPageGetAnnotCount(page), edit));
            switch (edit.Annotation)
            {
                case HighlightAnnotation h:
                    WriteHighlight(page, h, pageToUser);
                    break;
                case InkAnnotation ink:
                    WriteInk(page, ink, pageToUser);
                    break;
                case TextBoxAnnotation box:
                    WriteFreeText(page, box, pageToUser, pageRotation);
                    break;
            }
        }

        made.UnionWith(Enumerable.Range(before, fpdf_annot.FPDFPageGetAnnotCount(page) - before));
        var links = new List<AnnotationLink>();
        foreach (var (position, edit) in answered)
        {
            WriteAnswers(page, edit.Annotation!, edit.NewStatus, position, links);
        }

        if (made.Count > 0 || links.Count > 0)
        {
            GenerateAppearances(page, made); // also makes every annotation an object of its own that a reference can name
        }

        return links;
    }

    /// <summary>
    /// PDFium does not follow /Parent when it imports a page: in the new file a pop-up window would belong to whatever object has the
    /// old number now, and other viewers would show that one's text. Such a window is taken off the page together with the reference to
    /// it. It holds no text, only a position; viewers open one of their own.
    /// </summary>
    public static void DetachLostPopups(FpdfDocumentT document, int pageIndex)
    {
        lock (PdfiumLibrary.Sync)
        {
            var page = fpdfview.FPDF_LoadPage(document, pageIndex);
            if (page is null || page.__Instance == IntPtr.Zero)
            {
                return;
            }

            try
            {
                var popups = new Dictionary<int, int>(); // position of each window and of what it says it belongs to
                var count = fpdf_annot.FPDFPageGetAnnotCount(page);
                for (var i = 0; i < count; i++)
                {
                    var annot = fpdf_annot.FPDFPageGetAnnot(page, i);
                    if (annot is not null && annot.__Instance != IntPtr.Zero)
                    {
                        if (fpdf_annot.FPDFAnnotGetSubtype(annot) == SubtypePopup)
                        {
                            popups.Add(i, LinkedPosition(page, annot, "Parent"));
                        }

                        fpdf_annot.FPDFPageCloseAnnot(annot);
                    }
                }

                // Copies of a page share the annotations themselves: the reference may be gone already.
                foreach (var i in popups.Count == 0 ? Array.Empty<int>() : Positions(page).ToArray())
                {
                    var annot = fpdf_annot.FPDFPageGetAnnot(page, i);
                    if (LinkedPosition(page, annot, "Popup") is >= 0 and var popup)
                    {
                        if (popups.GetValueOrDefault(popup, -1) == i)
                        {
                            popups.Remove(popup); // they belong together
                        }
                        else
                        {
                            SetString(annot, "Popup", string.Empty); // PDFium cannot remove a key
                        }
                    }

                    fpdf_annot.FPDFPageCloseAnnot(annot);
                }

                foreach (var popup in popups.Keys.OrderDescending())
                {
                    fpdf_annot.FPDFPageRemoveAnnot(page, popup);
                }
            }
            finally
            {
                fpdfview.FPDF_ClosePage(page);
            }
        }
    }


    /// <summary>The annotation and the pop-up window that belongs to it. Only kinds the viewer manages and answers are ever removed.</summary>
    private static void MarkForRemoval(FpdfPageT page, int position, SortedSet<int> remove)
    {
        var annot = fpdf_annot.FPDFPageGetAnnot(page, position);
        try
        {
            if (fpdf_annot.FPDFAnnotGetSubtype(annot) is not (SubtypeHighlight or SubtypeInk or SubtypeFreeText) && fpdf_annot.FPDFAnnotHasKey(annot, "IRT") == 0)
            {
                return;
            }

            remove.Add(position);
            if (LinkedPosition(page, annot, "Popup") is >= 0 and var popup)
            {
                remove.Add(popup);
            }
        }
        finally
        {
            fpdf_annot.FPDFPageCloseAnnot(annot);
        }
    }

    /// <summary>New color or comment for an annotation of the file; false if it is not the one that was read.</summary>
    private static bool Update(FpdfPageT page, int position, AnnotationEdit edit)
    {
        var annot = fpdf_annot.FPDFPageGetAnnot(page, position);
        try
        {
            var subtype = fpdf_annot.FPDFAnnotGetSubtype(annot);
            if (edit.Annotation is ForeignComment)
            {
                return CanCarryComment(subtype); // only answered: it stays as it is
            }

            if (subtype != (edit.Annotation is InkAnnotation ? SubtypeInk : SubtypeHighlight))
            {
                return false;
            }

            if (edit.NewColor)
            {
                // PDFium sets no color while there is an appearance; GenerateAppearances makes the new one.
                _ = NativeMethods.FPDFAnnotSetAP(annot.__Instance, 0 /* normal */, IntPtr.Zero);
                var c = edit.Annotation!.Color;
                var opacity = edit.Annotation is InkAnnotation ink ? AnnotationPalette.ClampOpacity(ink.Opacity) : 1;
                fpdf_annot.FPDFAnnotSetColor(annot, FPDFANNOT_COLORTYPE.FPDFANNOT_COLORTYPE_Color, c.R, c.G, c.B, (uint)Math.Round(opacity * 255));
            }

            if (edit.NewComment)
            {
                WriteComment(annot, edit.Annotation!, isNew: false);
            }
            else if (edit.NewColor && fpdf_annot.FPDFAnnotHasKey(annot, "M") != 0)
            {
                SetString(annot, "M", CommentByline.ToFile(DateTimeOffset.UtcNow));
            }

            return true;
        }
        finally
        {
            fpdf_annot.FPDFPageCloseAnnot(annot);
        }
    }

    /// <summary>Two pages of a new document have the same list of annotations: a change to one is a change to the other.</summary>
    public static bool ShareList(FpdfDocumentT document, int pageA, int pageB)
    {
        lock (PdfiumLibrary.Sync)
        {
            var (a, b) = (fpdfview.FPDF_LoadPage(document, pageA), fpdfview.FPDF_LoadPage(document, pageB));
            try
            {
                var before = fpdf_annot.FPDFPageGetAnnotCount(b);
                fpdf_annot.FPDFPageCloseAnnot(Create(a, SubtypeHighlight));
                var shared = fpdf_annot.FPDFPageGetAnnotCount(b) != before;
                fpdf_annot.FPDFPageRemoveAnnot(a, fpdf_annot.FPDFPageGetAnnotCount(a) - 1);
                return shared;
            }
            finally
            {
                fpdfview.FPDF_ClosePage(b);
                fpdfview.FPDF_ClosePage(a);
            }
        }
    }

    // ---------------------------------------------------------------- comments of other programs (decision 182)

    /// <summary>Markup annotations whose /Contents is a comment. FreeText shows its text itself.</summary>
    private static bool CanCarryComment(int subtype) => subtype is SubtypeText or (>= SubtypeLine and <= SubtypeInk) or SubtypeFileAttachment;

    /// <summary>An answer to another annotation of the page.</summary>
    private static bool IsReply(FpdfPageT page, FpdfAnnotationT annot) => LinkedPosition(page, annot, "IRT") >= 0;

    /// <summary>Position on the page of the annotation another one refers to, or -1.</summary>
    private static int LinkedPosition(FpdfPageT page, FpdfAnnotationT annot, string key)
    {
        var linked = fpdf_annot.FPDFAnnotGetLinkedAnnot(annot, key);
        if (linked is null || linked.__Instance == IntPtr.Zero)
        {
            return -1;
        }

        try
        {
            return fpdf_annot.FPDFPageGetAnnotIndex(page, linked);
        }
        finally
        {
            fpdf_annot.FPDFPageCloseAnnot(linked);
        }
    }

    private static ForeignComment? ReadForeignComment(FpdfAnnotationT annot, int subtype, Affine userToPage)
    {
        var quads = ReadQuads(annot, userToPage);
        return quads.Count == 0 ? null : new ForeignComment(AnnotationIds.Next(), AnnotationPalette.DefaultHighlight, quads, subtype is SubtypeText or SubtypeCaret);
    }

    // ---------------------------------------------------------------- FreeText (text boxes, decision 44)

    /// <summary>
    /// FreeText this viewer can edit: no callout (/CL, /IT /FreeTextCallout), only characters the Base-14 Helvetica path
    /// appearance can draw, and plain text, or rich text this viewer wrote itself (its formats are in the private key;
    /// rich text /RC of other programs cannot be reproduced). Everything else stays in the file unchanged.
    /// </summary>
    private static bool IsSupportedFreeText(FpdfAnnotationT annot)
    {
        if (fpdf_annot.FPDFAnnotHasKey(annot, "CL") != 0 || (fpdf_annot.FPDFAnnotGetFlags(annot) & FlagsLocked) != 0)
        {
            return false;
        }

        if (fpdf_annot.FPDFAnnotHasKey(annot, "RC") != 0 && fpdf_annot.FPDFAnnotHasKey(annot, TextBoxKey) == 0)
        {
            return false;
        }

        var intent = GetString(annot, "IT");
        if (intent.Contains("Callout", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return StandardFontMetrics.Unsupported(GetString(annot, "Contents")).Count == 0;
    }

    private static string GetString(FpdfAnnotationT annot, string key) =>
        PdfiumForms.Read((ref ushort b, ulong n) => fpdf_annot.FPDFAnnotGetStringValue(annot, key, ref b, n));

    private static TextBoxAnnotation? ReadFreeText(FpdfAnnotationT annot, Affine userToPage, int pageRotation)
    {
        if (!IsSupportedFreeText(annot))
        {
            return null;
        }

        using var rect = new FS_RECTF_();
        if (fpdf_annot.FPDFAnnotGetRect(annot, rect) == 0)
        {
            return null;
        }

        var bounds = userToPage.TransformRect(rect.Left, rect.Top, rect.Right, rect.Bottom);
        if (bounds.IsEmpty)
        {
            return null;
        }

        var (font, size, color) = ParseDefaultAppearance(GetString(annot, "DA"));
        int alignment, userRotation;
        var own = GetString(annot, TextBoxKey);
        string? runs = null;
        if (own.Length > 0)
        {
            alignment = ReadInt(own, "q");
            userRotation = ReadInt(own, "r");
            runs = ReadString(own, "runs");
        }
        else
        {
            float q = 0, r = 0;
            _ = fpdf_annot.FPDFAnnotGetNumberValue(annot, "Q", ref q);
            _ = fpdf_annot.FPDFAnnotGetNumberValue(annot, "Rotate", ref r);
            (alignment, userRotation) = ((int)q, (int)r);
        }

        // Stored counter-clockwise in user space (like /Rotate); the model keeps it clockwise in page coordinates.
        var rotation = PageRef.NormalizeRotation(pageRotation - PageRef.NormalizeRotation(userRotation));
        var text = GetString(annot, "Contents").Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var box = new TextBoxAnnotation(AnnotationIds.Next(), color, bounds, text, TextBoxAnnotation.ClampFontSize(size), font,
            (TextBoxAlignment)Math.Clamp(alignment, 0, 2), rotation);
        return runs is not null && StyledText.ParseRuns(text, runs, box.BaseStyle) is { } styled ? box.WithContent(styled) : box;
    }

    private static int ReadInt(string properties, string key) =>
        int.TryParse(ReadString(properties, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private static string? ReadString(string properties, string key)
    {
        foreach (var part in properties.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length == 2 && kv[0] == key)
            {
                return kv[1];
            }
        }

        return null;
    }

    /// <summary>Font, size and color of a /DA string such as "/Helv 18 Tf 1 0 0 rg" (gray "g" and CMYK "k" too).</summary>
    internal static (TextBoxFont Font, double Size, AnnotationColor Color) ParseDefaultAppearance(string da)
    {
        var font = TextBoxFont.Helvetica;
        double size = TextBoxAnnotation.DefaultFontSize;
        var color = new AnnotationColor(0, 0, 0);
        var tokens = da.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        static double N(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        static byte B(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
        for (var i = 0; i < tokens.Length; i++)
        {
            switch (tokens[i])
            {
                case "Tf" when i >= 2:
                    font = StandardFontMetrics.FromName(tokens[i - 2].TrimStart('/'));
                    size = N(tokens[i - 1]) > 0 ? N(tokens[i - 1]) : size;
                    break;
                case "rg" when i >= 3:
                    color = new AnnotationColor(B(N(tokens[i - 3])), B(N(tokens[i - 2])), B(N(tokens[i - 1])));
                    break;
                case "g" when i >= 1:
                    var gray = B(N(tokens[i - 1]));
                    color = new AnnotationColor(gray, gray, gray);
                    break;
                case "k" when i >= 4:
                    var k = N(tokens[i - 1]);
                    color = new AnnotationColor(B((1 - N(tokens[i - 4])) * (1 - k)), B((1 - N(tokens[i - 3])) * (1 - k)), B((1 - N(tokens[i - 2])) * (1 - k)));
                    break;
            }
        }

        return (font, size, color);
    }

    /// <summary>
    /// A text box as FreeText: /Contents, /DA (style of the first character), the private key with alignment, rotation
    /// and the character formats, for mixed formats also /RC (XHTML rich text, so Acrobat keeps them when the box is
    /// edited there) and /DS, no border, and an appearance stream made of the glyph outlines (<see cref="TextBoxPaths"/>,
    /// the same paths the viewer shows, one fill per color), clipped to the box.
    /// </summary>
    private static void WriteFreeText(FpdfPageT page, TextBoxAnnotation box, Affine pageToUser, int pageRotation)
    {
        var annot = Create(page, SubtypeFreeText);
        try
        {
            var userRect = pageToUser.TransformRect(box.Rect.Left, box.Rect.Top, box.Rect.Right, box.Rect.Bottom);
            SetRect(annot, userRect);
            fpdf_annot.FPDFAnnotSetFlags(annot, FlagPrint);
            fpdf_annot.FPDFAnnotSetBorder(annot, 0, 0, 0);
            var c = box.Color;
            var inv = CultureInfo.InvariantCulture;
            var userRotation = PageRef.NormalizeRotation(pageRotation - box.Rotation);
            SetString(annot, "Contents", box.Text.Replace("\n", "\r", StringComparison.Ordinal));
            SetString(annot, "DA", string.Create(inv, $"/{StandardFontMetrics.ResourceName(box.Font)} {F(box.FontSize)} Tf {F(c.R / 255.0)} {F(c.G / 255.0)} {F(c.B / 255.0)} rg"));
            var content = box.Content;
            var properties = string.Create(inv, $"q={(int)box.Alignment} r={userRotation}");
            if (!content.IsUniform)
            {
                properties += " runs=" + content.SerializeRuns();
                SetString(annot, "RC", RichText(content, box.Alignment));
                SetString(annot, "DS", string.Create(inv, $"font: Helvetica,sans-serif {F(box.FontSize)}pt; text-align:{CssAlign(box.Alignment)}; color:{c.ToHex()}"));
            }

            SetString(annot, TextBoxKey, properties);
            SetString(annot, "NM", string.Create(inv, $"pdfviewer-textbox-{box.Id}"));
            SetString(annot, "IT", "FreeTextTypeWriter");

            var ap = new StringBuilder();
            ap.Append(inv, $"q {F(userRect.Left)} {F(userRect.Top)} {F(userRect.Width)} {F(userRect.Height)} re W n ");
            foreach (var group in TextBoxPaths.Build(box, PdfiumGlyphOutlines.Get()))
            {
                var gc = group.Color;
                ap.Append(inv, $"{F(gc.R / 255.0)} {F(gc.G / 255.0)} {F(gc.B / 255.0)} rg ");
                foreach (var cmd in group.Commands)
                {
                    switch (cmd.Verb)
                    {
                        case PathVerb.MoveTo:
                            Point(ap, pageToUser.Transform(cmd.P1)).Append("m ");
                            break;
                        case PathVerb.LineTo:
                            Point(ap, pageToUser.Transform(cmd.P1)).Append("l ");
                            break;
                        case PathVerb.CubicTo:
                            Point(ap, pageToUser.Transform(cmd.P1));
                            Point(ap, pageToUser.Transform(cmd.P2));
                            Point(ap, pageToUser.Transform(cmd.P3)).Append("c ");
                            break;
                        case PathVerb.Close:
                            ap.Append("h ");
                            break;
                    }
                }

                ap.Append("f ");
            }

            ap.Append('Q');
            var utf16 = PdfiumForms.ToUtf16(ap.ToString());
            if (fpdf_annot.FPDFAnnotSetAP(annot, 0, ref utf16[0]) == 0)
            {
                throw new InvalidOperationException("PDFium konnte das Aussehen des Textfelds nicht schreiben.");
            }
        }
        finally
        {
            fpdf_annot.FPDFPageCloseAnnot(annot);
        }
    }

    private static string CssAlign(TextBoxAlignment alignment) => alignment switch
    {
        TextBoxAlignment.Center => "center",
        TextBoxAlignment.Right => "right",
        _ => "left",
    };

    /// <summary>
    /// The formats as XHTML rich text (/RC, PDF 32000-1 12.7.3.4): one paragraph per line break, one span per run.
    /// Only written; this viewer reads its own boxes from the private key.
    /// </summary>
    internal static string RichText(StyledText content, TextBoxAlignment alignment)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("<?xml version=\"1.0\"?><body xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0/\" xfa:APIVersion=\"Acrobat:11.0.0\" xfa:spec=\"2.0.2\">");
        var text = content.NormalizeNewlines();
        var paragraphOpen = false;
        void OpenParagraph()
        {
            sb.Append(inv, $"<p dir=\"ltr\" style=\"text-align:{CssAlign(alignment)}\">");
            paragraphOpen = true;
        }

        var pos = 0;
        foreach (var run in text.Runs)
        {
            var s = run.Style;
            var css = string.Create(inv, $"font-family:Helvetica;font-size:{s.FontSize:0.##}pt;font-weight:{(s.IsBold ? "bold" : "normal")};font-style:{(s.IsItalic ? "italic" : "normal")};color:{s.Color.ToHex()}");
            var parts = text.Text.Substring(pos, run.Length).Split('\n');
            for (var k = 0; k < parts.Length; k++)
            {
                if (k > 0)
                {
                    if (!paragraphOpen)
                    {
                        OpenParagraph();
                    }

                    sb.Append("</p>");
                    paragraphOpen = false;
                }

                if (parts[k].Length > 0)
                {
                    if (!paragraphOpen)
                    {
                        OpenParagraph();
                    }

                    sb.Append("<span style=\"").Append(css).Append("\">").Append(System.Security.SecurityElement.Escape(parts[k])).Append("</span>");
                }
            }

            pos += run.Length;
        }

        if (!paragraphOpen)
        {
            OpenParagraph();
        }

        return sb.Append("</p></body>").ToString();
    }

    private static void SetString(FpdfAnnotationT annot, string key, string value)
    {
        var utf16 = PdfiumForms.ToUtf16(value);
        fpdf_annot.FPDFAnnotSetStringValue(annot, key, ref utf16[0]);
    }

    private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    private static StringBuilder Point(StringBuilder sb, PointD p) => sb.Append(F(p.X)).Append(' ').Append(F(p.Y)).Append(' ');

    /// <summary>
    /// Lets PDFium create the missing appearance streams of the annotations at <paramref name="made"/> (rendering into 1 x 1 px). It
    /// would do so for all of the page; the others are hidden meanwhile, because a file of another program stays as it is.
    /// </summary>
    private static void GenerateAppearances(FpdfPageT page, HashSet<int> made)
    {
        var bitmap = fpdfview.FPDFBitmapCreate(1, 1, 0);
        if (bitmap is null || bitmap.__Instance == IntPtr.Zero)
        {
            return;
        }

        var hidden = new List<(int Position, int Flags)>();
        try
        {
            foreach (var position in Positions(page).Where(p => !made.Contains(p)))
            {
                var annot = fpdf_annot.FPDFPageGetAnnot(page, position);
                var flags = fpdf_annot.FPDFAnnotGetFlags(annot);
                if (fpdf_annot.FPDFAnnotHasKey(annot, "AP") == 0 && (flags & FlagHidden) == 0 && CanCarryComment(fpdf_annot.FPDFAnnotGetSubtype(annot)))
                {
                    fpdf_annot.FPDFAnnotSetFlags(annot, flags | FlagHidden);
                    hidden.Add((position, flags));
                }

                fpdf_annot.FPDFPageCloseAnnot(annot);
            }

            fpdfview.FPDF_RenderPageBitmap(bitmap, page, 0, 0, 1, 1, 0, 0x01 /* FPDF_ANNOT */);
        }
        finally
        {
            foreach (var (position, flags) in hidden)
            {
                var annot = fpdf_annot.FPDFPageGetAnnot(page, position);
                fpdf_annot.FPDFAnnotSetFlags(annot, flags);
                fpdf_annot.FPDFPageCloseAnnot(annot);
            }

            fpdfview.FPDFBitmapDestroy(bitmap);
        }
    }

    /// <summary>Appearance stream of the annotation at <paramref name="index"/> (diagnostics and tests).</summary>
    public static string GetAppearance(FpdfPageT page, int index)
    {
        var annot = fpdf_annot.FPDFPageGetAnnot(page, index);
        if (annot is null || annot.__Instance == IntPtr.Zero)
        {
            return string.Empty;
        }

        try
        {
            ushort dummy = 0;
            var bytes = (int)fpdf_annot.FPDFAnnotGetAP(annot, 0, ref dummy, 0);
            if (bytes <= 2)
            {
                return string.Empty;
            }

            var buffer = new ushort[bytes / 2];
            fpdf_annot.FPDFAnnotGetAP(annot, 0, ref buffer[0], (ulong)bytes);
            return new string(buffer.Select(u => (char)u).ToArray()).TrimEnd('\0');
        }
        finally
        {
            fpdf_annot.FPDFPageCloseAnnot(annot);
        }
    }

    /// <summary>
    /// /C and /CA of the annotation. PDFium refuses to read the color while a normal appearance stream exists (the color
    /// would be inside the stream), so the stream is removed first; the annotation is taken over and removed anyway.
    /// </summary>
    private static AnnotationColor ReadColor(FpdfAnnotationT annot, AnnotationColor fallback, out double opacity)
    {
        uint r = 0, g = 0, b = 0, a = 255;
        opacity = 1;
        _ = NativeMethods.FPDFAnnotSetAP(annot.__Instance, 0 /* normal */, IntPtr.Zero);
        if (fpdf_annot.FPDFAnnotGetColor(annot, FPDFANNOT_COLORTYPE.FPDFANNOT_COLORTYPE_Color, ref r, ref g, ref b, ref a) == 0)
        {
            return fallback;
        }

        opacity = Math.Clamp(a / 255.0, 0, 1);
        return new AnnotationColor((byte)r, (byte)g, (byte)b);
    }

    private static HighlightAnnotation? ReadHighlight(FpdfAnnotationT annot, Affine userToPage)
    {
        var quads = ReadQuads(annot, userToPage);
        return quads.Count == 0 ? null : new HighlightAnnotation(AnnotationIds.Next(), ReadColor(annot, AnnotationPalette.DefaultHighlight, out _), quads);
    }

    /// <summary>The marked lines (/QuadPoints), else the rectangle of the annotation; empty if it has neither.</summary>
    private static List<Quad> ReadQuads(FpdfAnnotationT annot, Affine userToPage)
    {
        var quads = new List<Quad>();
        var count = fpdf_annot.FPDFAnnotCountAttachmentPoints(annot);
        for (ulong k = 0; k < count; k++)
        {
            using var q = new FS_QUADPOINTSF();
            if (fpdf_annot.FPDFAnnotGetAttachmentPoints(annot, k, q) == 0)
            {
                continue;
            }

            // Use the bounds of the four points: robust against viewers that write the points in another order.
            var points = new[] { userToPage.Transform(q.X1, q.Y1), userToPage.Transform(q.X2, q.Y2), userToPage.Transform(q.X3, q.Y3), userToPage.Transform(q.X4, q.Y4) };
            var bounds = RectD.FromLtrb(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
            if (!bounds.IsEmpty)
            {
                quads.Add(Quad.FromRect(bounds));
            }
        }

        if (quads.Count == 0)
        {
            // No /QuadPoints: the annotation rectangle is the highlighted area.
            using var rect = new FS_RECTF_();
            if (fpdf_annot.FPDFAnnotGetRect(annot, rect) != 0)
            {
                var bounds = userToPage.TransformRect(rect.Left, rect.Top, rect.Right, rect.Bottom);
                if (!bounds.IsEmpty)
                {
                    quads.Add(Quad.FromRect(bounds));
                }
            }
        }

        return quads;
    }

    private static InkAnnotation? ReadInk(FpdfAnnotationT annot, Affine userToPage)
    {
        if (fpdf_annot.FPDFAnnotGetInkListCount(annot) == 0)
        {
            return null; // before ReadColor, which removes the appearance
        }

        var color = ReadColor(annot, AnnotationPalette.DefaultPen, out var opacity);
        float h = 0, v = 0, w = 0;
        var width = fpdf_annot.FPDFAnnotGetBorder(annot, ref h, ref v, ref w) != 0 && w > 0 ? w : 1.0;
        var strokes = new List<IReadOnlyList<PointD>>();
        var paths = fpdf_annot.FPDFAnnotGetInkListCount(annot);
        for (uint k = 0; k < paths; k++)
        {
            var floats = ReadInkPath(annot, k);
            var stroke = new List<PointD>(floats.Length / 2);
            for (var i = 0; i + 1 < floats.Length; i += 2)
            {
                stroke.Add(userToPage.Transform(new PointD(floats[i], floats[i + 1])));
            }

            // Strokes of a file are polylines (often densely sampled): reduce them without visible change.
            if (stroke.Count > 0)
            {
                strokes.Add(InkGeometry.ReduceImported(stroke));
            }
        }

        return strokes.Count == 0 ? null : new InkAnnotation(AnnotationIds.Next(), color, width, strokes, opacity, IsSmooth: false);
    }

    private static unsafe float[] ReadInkPath(FpdfAnnotationT annot, uint pathIndex)
    {
        var count = NativeMethods.FPDFAnnotGetInkListPath(annot.__Instance, pathIndex, null, 0);
        if (count == 0 || count > 1_000_000)
        {
            return Array.Empty<float>();
        }

        var floats = new float[count * 2];
        fixed (float* buffer = floats)
        {
            var copied = NativeMethods.FPDFAnnotGetInkListPath(annot.__Instance, pathIndex, buffer, count);
            if (copied != count)
            {
                return Array.Empty<float>();
            }
        }

        return floats;
    }

    private static unsafe void AddInkStroke(FpdfAnnotationT annot, List<PointD> points)
    {
        var floats = new float[points.Count * 2];
        for (var i = 0; i < points.Count; i++)
        {
            floats[2 * i] = (float)points[i].X;
            floats[(2 * i) + 1] = (float)points[i].Y;
        }

        fixed (float* buffer = floats)
        {
            if (NativeMethods.FPDFAnnotAddInkStroke(annot.__Instance, buffer, (nuint)points.Count) < 0)
            {
                throw new InvalidOperationException("PDFium konnte den Strich nicht schreiben.");
            }
        }
    }

    /// <summary>The annotation with its comment, its formats, author and date. A text that was cut has no formats: it is only read.</summary>
    private static Annotation WithComment(FpdfAnnotationT annot, Annotation annotation, string comment, bool cut) => annotation with
    {
        CommentContent = cut || comment.Length == 0 ? CommentContent.Plain(comment) : CommentRichText.FromFile(GetString(annot, "RC"), comment),
        Author = CommentByline.NormalizeName(GetString(annot, "T")),
        Modified = ReadDate(annot),
    };

    /// <summary>
    /// The comment of a new or changed annotation: plain text, the formatted version, author and date. A formatted version that is already
    /// there is replaced in any case: other viewers prefer it, so the old text would stay there.
    /// </summary>
    private static void WriteComment(FpdfAnnotationT annot, CommentContent content, string author, DateTimeOffset? modified, bool isNew)
    {
        SetString(annot, "Contents", CommentText.ToFile(content.Text));
        if (content.IsFormatted || fpdf_annot.FPDFAnnotHasKey(annot, "RC") != 0)
        {
            SetString(annot, "RC", CommentRichText.ToFile(content));
        }

        if (author.Length > 0)
        {
            SetString(annot, "T", author);
        }

        var date = CommentByline.ToFile(modified ?? DateTimeOffset.UtcNow);
        SetString(annot, "M", date);
        if (isNew)
        {
            SetString(annot, "CreationDate", date);
        }
    }

    private static void WriteComment(FpdfAnnotationT annot, Annotation annotation, bool isNew) =>
        WriteComment(annot, annotation.CommentContent, annotation.Author, annotation.Modified, isNew);

    private static FpdfAnnotationT Create(FpdfPageT page, int subtype)
    {
        var annot = fpdf_annot.FPDFPageCreateAnnot(page, subtype);
        if (annot is null || annot.__Instance == IntPtr.Zero)
        {
            throw new InvalidOperationException("PDFium konnte keine Annotation anlegen.");
        }

        return annot;
    }

    private static void SetRect(FpdfAnnotationT annot, RectD userBounds)
    {
        using var rect = new FS_RECTF_ { Left = (float)userBounds.Left, Bottom = (float)userBounds.Top, Right = (float)userBounds.Right, Top = (float)userBounds.Bottom };
        fpdf_annot.FPDFAnnotSetRect(annot, rect);
    }

    private static void WriteHighlight(FpdfPageT page, HighlightAnnotation highlight, Affine pageToUser)
    {
        var annot = Create(page, SubtypeHighlight);
        try
        {
            if (!string.IsNullOrWhiteSpace(highlight.Comment))
            {
                WriteComment(annot, highlight, isNew: true);
            }

            var c = highlight.Color;
            fpdf_annot.FPDFAnnotSetColor(annot, FPDFANNOT_COLORTYPE.FPDFANNOT_COLORTYPE_Color, c.R, c.G, c.B, 255);
            fpdf_annot.FPDFAnnotSetFlags(annot, FlagPrint);
            var bounds = RectD.Empty;
            foreach (var quad in highlight.Quads)
            {
                var ul = pageToUser.Transform(quad.UpperLeft);
                var ur = pageToUser.Transform(quad.UpperRight);
                var ll = pageToUser.Transform(quad.LowerLeft);
                var lr = pageToUser.Transform(quad.LowerRight);
                using var q = new FS_QUADPOINTSF
                {
                    X1 = (float)ul.X, Y1 = (float)ul.Y, X2 = (float)ur.X, Y2 = (float)ur.Y,
                    X3 = (float)ll.X, Y3 = (float)ll.Y, X4 = (float)lr.X, Y4 = (float)lr.Y,
                };
                fpdf_annot.FPDFAnnotAppendAttachmentPoints(annot, q);
                var r = RectD.FromLtrb(Math.Min(ul.X, lr.X), Math.Min(ul.Y, lr.Y), Math.Max(ul.X, lr.X), Math.Max(ul.Y, lr.Y));
                bounds = bounds.IsEmpty ? r : bounds.Union(r);
            }

            // Y in user space grows upwards: Top of RectD is the lower edge here (see SetRect).
            SetRect(annot, bounds);
        }
        finally
        {
            fpdf_annot.FPDFPageCloseAnnot(annot);
        }
    }

    private static void WriteInk(FpdfPageT page, InkAnnotation ink, Affine pageToUser)
    {
        var annot = Create(page, SubtypeInk);
        try
        {
            if (!string.IsNullOrWhiteSpace(ink.Comment))
            {
                WriteComment(annot, ink, isNew: true);
            }

            var c = ink.Color;
            fpdf_annot.FPDFAnnotSetColor(annot, FPDFANNOT_COLORTYPE.FPDFANNOT_COLORTYPE_Color, c.R, c.G, c.B, (uint)Math.Round(AnnotationPalette.ClampOpacity(ink.Opacity) * 255));
            fpdf_annot.FPDFAnnotSetFlags(annot, FlagPrint);
            fpdf_annot.FPDFAnnotSetBorder(annot, 0, 0, (float)ink.Width);
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var stroke in ink.Strokes)
            {
                // Drawn here: the smooth curve the viewer shows, sampled densely (viewers draw /InkList as straight
                // segments). Read from a file: already a polyline, written back unchanged (no growth on every save).
                var points = (ink.IsSmooth ? InkGeometry.SmoothSamples(stroke) : stroke).Select(pageToUser.Transform).ToList();
                if (points.Count == 0)
                {
                    continue;
                }

                AddInkStroke(annot, points);
                foreach (var p in points)
                {
                    (minX, minY) = (Math.Min(minX, p.X), Math.Min(minY, p.Y));
                    (maxX, maxY) = (Math.Max(maxX, p.X), Math.Max(maxY, p.Y));
                }
            }

            if (minX <= maxX)
            {
                var reach = (ink.Width / 2) + 1;
                SetRect(annot, RectD.FromLtrb(minX, minY, maxX, maxY).Inflate(reach, reach));
            }
        }
        finally
        {
            fpdf_annot.FPDFPageCloseAnnot(annot);
        }
    }
}
