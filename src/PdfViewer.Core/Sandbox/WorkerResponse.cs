using System.Buffers.Binary;
using System.Runtime.InteropServices;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Links;
using PdfViewer.Core.Text;

namespace PdfViewer.Core.Sandbox;

/// <summary>What the worker reports about an opened document; the numbers are checked, everything else follows from them.</summary>
public sealed record OpenedDocument(int PageCount, FormKind FormKind, int SecurityRevision, bool HasOwnerRights);

/// <summary>
/// The answers of a PDF worker on the wire (decision 165): <c>Write…</c> runs in the worker, <c>Read…</c> in the app. The
/// worker counts as taken over: each <c>Read…</c> gets what the app knows itself (page index, page count, page size) and throws
/// <see cref="WireFormatException"/> for anything that does not fit; the app then ends the worker. The honest worker never sends
/// such values: what a damaged file gives (not a number, beyond the limits) is made harmless in <c>Write…</c>.
/// </summary>
public static class WorkerResponse
{
    // ---------------------------------------------------------------- opening

    public static void WriteHello(WireWriter writer) => writer.Number(WireLimits.ProtocolVersion);

    public static void ReadHello(ReadOnlySpan<byte> payload)
    {
        var reader = new WireReader(payload);
        reader.Number(WireLimits.ProtocolVersion, WireLimits.ProtocolVersion, "protocol version");
        reader.End();
    }

    public static void WriteError(WireWriter writer, WorkerError error) => writer.Small((byte)error);

    public static WorkerError ReadError(ReadOnlySpan<byte> payload)
    {
        var reader = new WireReader(payload);
        var error = (WorkerError)reader.Choice((int)WorkerError.NotPrintable, "error");
        reader.End();
        return error == WorkerError.None ? throw new WireFormatException("invalid error") : error;
    }

    public static void WriteOpened(WireWriter writer, OpenedDocument document) => writer
        .Flag(true).Number(document.PageCount).Small((byte)document.FormKind).Number(document.SecurityRevision).Flag(document.HasOwnerRights);

    /// <summary>The file could not be opened: PDFium's error code (FPDF_GetLastError).</summary>
    public static void WriteNotOpened(WireWriter writer, int pdfiumError) => writer.Flag(false).Number(pdfiumError);

    /// <summary>The document, or PDFium's error code.</summary>
    public static (OpenedDocument? Document, int Error) ReadOpened(ReadOnlySpan<byte> payload)
    {
        var reader = new WireReader(payload);
        OpenedDocument? document = null;
        var error = 0;
        if (reader.Flag())
        {
            document = new OpenedDocument(
                reader.Number(0, int.MaxValue, "page count"), (FormKind)reader.Choice((int)FormKind.XfaFull, "form kind"), reader.Number(-1, 1000, "security revision"), reader.Flag());
        }
        else
        {
            error = reader.Number(0, int.MaxValue, "error code");
        }

        reader.End();
        return (document, error);
    }

    public static void WritePageSizes(WireWriter writer, IReadOnlyList<SizeD> sizes)
    {
        writer.Number(sizes.Count);
        foreach (var size in sizes)
        {
            writer.Real(size.Width).Real(size.Height);
        }
    }

    /// <summary>Exactly one positive, finite size per page (<see cref="Limits.ResourceLimits"/> judges them afterwards).</summary>
    public static SizeD[] ReadPageSizes(ReadOnlySpan<byte> payload, int pageCount)
    {
        var reader = new WireReader(payload);
        if (reader.Count(pageCount, 16, "page size") != pageCount)
        {
            throw new WireFormatException("page size count differs from the page count");
        }

        var sizes = new SizeD[pageCount];
        for (var i = 0; i < sizes.Length; i++)
        {
            var size = new SizeD(reader.Real(), reader.Real());
            sizes[i] = double.IsFinite(size.Width) && double.IsFinite(size.Height) && size is { Width: > 0, Height: > 0 }
                ? size
                : throw new WireFormatException("invalid page size");
        }

        reader.End();
        return sizes;
    }

    /// <summary>An answer without content (a tile lies in the shared buffer, a page was loaded).</summary>
    public static void ReadEmpty(ReadOnlySpan<byte> payload) => new WireReader(payload).End();

    /// <summary>Progress of an assembly from 0 to 1, in thousandths.</summary>
    public static void WriteProgress(WireWriter writer, double value) => writer.Number((int)(Math.Clamp(double.IsFinite(value) ? value : 0, 0, 1) * 1000));

    public static double ReadProgress(ReadOnlySpan<byte> payload)
    {
        var reader = new WireReader(payload);
        var value = reader.Number(0, 1000, "progress") / 1000.0;
        reader.End();
        return value;
    }

    /// <summary>The prepared print must have exactly the pages of the job.</summary>
    public static void ReadPreparedPages(ReadOnlySpan<byte> payload, int expected)
    {
        var reader = new WireReader(payload);
        reader.Number(expected, expected, "page count");
        reader.End();
    }

    public static bool ReadFlag(ReadOnlySpan<byte> payload)
    {
        var reader = new WireReader(payload);
        var value = reader.Flag();
        reader.End();
        return value;
    }

    // ---------------------------------------------------------------- text

    /// <summary>Characters, then a box (4 floats) and metrics (2 floats, 1 flag) for each.</summary>
    public static void WriteText(WireWriter writer, RawPageText text)
    {
        var count = Math.Min(text.Length, WireLimits.MaxCharsPerPage);
        writer.Reserve(16 + (count * (2 + BoxBytes + MetricsBytes)));
        writer.Number(text.PageIndex).Flag(text.IsScanWithTextLayer).Text(count == text.Length ? text.Text : text.Text[..count]);

        // In one piece each: thousands of characters per page, and the search index reads every page.
        var boxes = MemoryMarshal.Cast<byte, CharBox>(writer.Grow(count * BoxBytes));
        for (var i = 0; i < count; i++)
        {
            boxes[i] = IsComplete(text.Boxes[i]) ? text.Boxes[i] : CharBox.None;
        }

        var metrics = writer.Grow(count * MetricsBytes);
        for (var i = 0; i < count; i++)
        {
            var m = text.Metrics[i];
            var entry = metrics.Slice(i * MetricsBytes, MetricsBytes);
            BinaryPrimitives.WriteSingleLittleEndian(entry, m.Angle is >= 0 and < 360 ? m.Angle : float.NaN);
            BinaryPrimitives.WriteSingleLittleEndian(entry[4..], IsCoordinate(m.FontSize) && m.FontSize > 0 ? m.FontSize : 0);
            entry[8] = m.IsGenerated ? (byte)1 : (byte)0;
        }
    }

    private const int BoxBytes = 16;
    private const int MetricsBytes = 9;

    /// <summary>One box and one metrics entry per character; a box is complete and ordered or missing (all four not a number).</summary>
    public static RawPageText ReadText(ReadOnlySpan<byte> payload, int pageIndex)
    {
        var reader = new WireReader(payload);
        reader.Number(pageIndex, pageIndex, "text page");
        var isScan = reader.Flag();
        var text = reader.Text(WireLimits.MaxCharsPerPage, "text");
        if (reader.Remaining != (long)text.Length * (BoxBytes + MetricsBytes))
        {
            throw new WireFormatException("text and boxes differ in length");
        }

        var boxes = MemoryMarshal.Cast<byte, CharBox>(reader.Take(text.Length * BoxBytes)).ToArray();
        foreach (var box in boxes)
        {
            var missing = float.IsNaN(box.Left) && float.IsNaN(box.Top) && float.IsNaN(box.Right) && float.IsNaN(box.Bottom);
            if (!missing && !(IsComplete(box) && box.Right >= box.Left && box.Bottom >= box.Top))
            {
                throw new WireFormatException("invalid character box");
            }
        }

        var entries = reader.Take(text.Length * MetricsBytes);
        var metrics = new CharMetrics[text.Length];
        for (var i = 0; i < metrics.Length; i++)
        {
            var entry = entries.Slice(i * MetricsBytes, MetricsBytes);
            var (angle, size, generated) = (BinaryPrimitives.ReadSingleLittleEndian(entry), BinaryPrimitives.ReadSingleLittleEndian(entry[4..]), entry[8]);
            if (!(float.IsNaN(angle) || angle is >= 0 and < 360) || !IsCoordinate(size) || size < 0 || generated > 1)
            {
                throw new WireFormatException("invalid character metrics");
            }

            metrics[i] = new CharMetrics(angle, size, generated == 1);
        }

        reader.End();
        return new RawPageText(pageIndex, text, boxes, metrics, isScan);
    }

    private static bool IsComplete(CharBox box) => IsCoordinate(box.Left) && IsCoordinate(box.Top) && IsCoordinate(box.Right) && IsCoordinate(box.Bottom);

    private static bool IsCoordinate(float value) => Math.Abs(value) <= WireLimits.MaxCoordinate;

    // ---------------------------------------------------------------- links and outline

    public static void WriteLinks(WireWriter writer, IReadOnlyList<PageLink> links)
    {
        writer.Number(Math.Min(links.Count, WireLimits.MaxLinksPerPage));
        foreach (var link in links.Take(WireLimits.MaxLinksPerPage))
        {
            writer.Small((byte)link.Kind).Small((byte)link.Origin).Number(Math.Min(link.Rects.Count, WireLimits.MaxRectsPerLink));
            foreach (var rect in link.Rects.Take(WireLimits.MaxRectsPerLink))
            {
                writer.Rect(rect);
            }

            var target = link.Target;
            writer.Flag(target is not null);
            if (target is not null)
            {
                writer.Text(target.Length <= WireLimits.MaxTargetLength ? target : target[..WireLimits.MaxTargetLength]);
            }

            WriteDestination(writer, link.Destination);
        }
    }

    /// <summary>The links of a page. A file may name a page that does not exist: such a link leads nowhere and is not followed.</summary>
    public static IReadOnlyList<PageLink> ReadLinks(ReadOnlySpan<byte> payload, int pageCount)
    {
        var reader = new WireReader(payload);
        var links = new PageLink[reader.Count(WireLimits.MaxLinksPerPage, 8, "link")];
        for (var i = 0; i < links.Length; i++)
        {
            var kind = (PageLinkKind)reader.Choice((int)PageLinkKind.Unsupported, "link kind");
            var origin = (PageLinkOrigin)reader.Choice((int)PageLinkOrigin.Text, "link origin");
            var rects = new RectD[reader.Count(WireLimits.MaxRectsPerLink, 32, "link area")];
            for (var k = 0; k < rects.Length; k++)
            {
                rects[k] = reader.Rect("link area");
            }

            var target = reader.Flag() ? reader.Text(WireLimits.MaxTargetLength, "link target") : null;
            var destination = ReadDestination(ref reader, pageCount, out var stated);
            if (rects.Length == 0 || (kind == PageLinkKind.Internal) != stated || (kind == PageLinkKind.Uri && target is null))
            {
                throw new WireFormatException("incomplete link");
            }

            links[i] = stated && destination is null
                ? new PageLink(PageLinkKind.Unsupported, rects, "GoTo", null, origin)
                : new PageLink(kind, rects, target, destination, origin);
        }

        reader.End();
        return links;
    }

    public static void WriteJump(WireWriter writer, LinkJump? jump)
    {
        writer.Flag(jump is not null);
        if (jump is { } j)
        {
            writer.OptionalCoordinate(j.Left).OptionalCoordinate(j.Top);
        }
    }

    /// <summary>The position on the page the app asked about, within that page.</summary>
    public static LinkJump? ReadJump(ReadOnlySpan<byte> payload, int pageIndex, SizeD pageSize)
    {
        var reader = new WireReader(payload);
        LinkJump? jump = null;
        if (reader.Flag())
        {
            var (left, top) = (reader.OptionalCoordinate("jump"), reader.OptionalCoordinate("jump"));
            if (left is < 0 || left > pageSize.Width || top is < 0 || top > pageSize.Height)
            {
                throw new WireFormatException("jump outside the page");
            }

            jump = new LinkJump(pageIndex, left, top);
        }

        reader.End();
        return jump;
    }

    public static void WriteOutline(WireWriter writer, DocumentOutline outline)
    {
        writer.Flag(outline.Truncated);
        WriteEntries(writer, outline.Roots);
    }

    /// <summary>
    /// The outline with the limits of <see cref="OutlineBuilder"/>, applied again: levels, entries, title length. A target outside the
    /// document stays without a target, as in a damaged file.
    /// </summary>
    public static DocumentOutline ReadOutline(ReadOnlySpan<byte> payload, int sourceId, int pageCount)
    {
        var reader = new WireReader(payload);
        var truncated = reader.Flag();
        var total = 0;
        var roots = ReadEntries(ref reader, 0, pageCount, ref total);
        reader.End();
        return new DocumentOutline(sourceId, roots, total, truncated);
    }

    private static void WriteEntries(WireWriter writer, IReadOnlyList<OutlineEntry> entries)
    {
        writer.Number(entries.Count);
        foreach (var entry in entries)
        {
            writer.Text(entry.Title);
            WriteDestination(writer, entry.Destination);
            WriteEntries(writer, entry.Children);
        }
    }

    private static List<OutlineEntry> ReadEntries(ref WireReader reader, int level, int pageCount, ref int total)
    {
        var count = reader.Count(OutlineBuilder.MaxEntries - total, 9, "outline entry");
        if (count > 0 && level >= OutlineBuilder.MaxDepth)
        {
            throw new WireFormatException("outline too deep");
        }

        total += count;
        var entries = new List<OutlineEntry>(count);
        for (var i = 0; i < count; i++)
        {
            var title = reader.Text(OutlineBuilder.MaxTitleLength, "outline title");
            var destination = ReadDestination(ref reader, pageCount, out _);
            entries.Add(new OutlineEntry(OutlineBuilder.CleanTitle(title), destination, level, ReadEntries(ref reader, level + 1, pageCount, ref total)));
        }

        return entries;
    }

    private static void WriteDestination(WireWriter writer, LinkDestination? destination)
    {
        writer.Flag(destination is not null);
        if (destination is { } d)
        {
            writer.Number(d.PageIndex).OptionalCoordinate(d.UserX).OptionalCoordinate(d.UserY);
        }
    }

    /// <summary>A target page of the document, or null: none stated, or a page the document does not have.</summary>
    private static LinkDestination? ReadDestination(ref WireReader reader, int pageCount, out bool stated)
    {
        stated = reader.Flag();
        if (!stated)
        {
            return null;
        }

        var page = reader.Number(0, int.MaxValue, "target page");
        var (x, y) = (reader.OptionalCoordinate("target"), reader.OptionalCoordinate("target"));
        return page < pageCount ? new LinkDestination(page, x, y) : null;
    }

    // ---------------------------------------------------------------- forms

    public static void WriteWidgets(WireWriter writer, IReadOnlyList<FormWidgetData> widgets) =>
        FormCodec.WriteWidgets(writer, widgets.Count <= WireLimits.MaxWidgetsPerPage ? widgets : widgets.Take(WireLimits.MaxWidgetsPerPage).ToList());

    /// <summary>The widgets of one page: all of them on this page.</summary>
    public static IReadOnlyList<FormWidgetData> ReadWidgets(ReadOnlySpan<byte> payload, int pageIndex)
    {
        var reader = new WireReader(payload);
        var widgets = FormCodec.ReadWidgets(ref reader, pageIndex + 1, WireLimits.MaxWidgetsPerPage);
        reader.End();
        return widgets.TrueForAll(w => w.PageIndex == pageIndex) ? widgets : throw new WireFormatException("widget on another page");
    }

    // ---------------------------------------------------------------- annotations

    private const byte KindHighlight = 1;
    private const byte KindInk = 2;
    private const byte KindTextBox = 3;
    private const byte KindForeignComment = 4;

    public static void WriteAnnotations(WireWriter writer, int pageIndex, IReadOnlyList<Annotation> annotations)
    {
        writer.Number(pageIndex).Number(annotations.Count);
        foreach (var annotation in annotations)
        {
            WriteAnnotation(writer, annotation);
        }
    }

    internal static void WriteAnnotation(WireWriter writer, Annotation annotation)
    {
        var color = annotation.Color;
        writer.Small(annotation switch
        {
            HighlightAnnotation => KindHighlight,
            InkAnnotation => KindInk,
            TextBoxAnnotation => KindTextBox,
            ForeignComment => KindForeignComment,
            _ => throw new InvalidOperationException("unknown annotation"),
        }).Small(color.R).Small(color.G).Small(color.B).Number(annotation.FileIndex).Flag(annotation.IsReadOnly);
        WriteComment(writer, annotation);
        switch (annotation)
        {
            case HighlightAnnotation h:
                WriteQuads(writer, h.Quads);
                break;
            case InkAnnotation ink:
                writer.Coordinate(Math.Max(0, ink.Width)).Coordinate(Math.Clamp(ink.Opacity, 0, 1)).Flag(ink.IsSmooth).Number(ink.Strokes.Count);
                foreach (var stroke in ink.Strokes)
                {
                    writer.Number(stroke.Count);
                    foreach (var point in stroke)
                    {
                        writer.Point(point);
                    }
                }

                break;
            case TextBoxAnnotation box:
                writer.Rect(box.Rect).Text(box.Text).Coordinate(box.FontSize).Small((byte)box.Font).Small((byte)box.Alignment).Number(box.Rotation)
                    .Text(box.Styles is null ? string.Empty : box.Content.SerializeRuns());
                break;
            case ForeignComment foreign:
                WriteQuads(writer.Flag(foreign.HasIcon), foreign.Quads);
                break;
        }
    }

    private static void WriteComment(WireWriter writer, Annotation annotation)
    {
        WriteComment(writer, annotation.CommentContent, annotation.Author, annotation.Modified);
        var (thread, status) = (annotation.Thread, annotation.Thread.Status);
        WriteByline(writer.Flag(status.IsResolved), status.Author, status.Modified).Number(thread.StatusEntries.Length);
        foreach (var entry in thread.StatusEntries)
        {
            writer.Number(entry);
        }

        writer.Number(thread.Replies.Length);
        var written = new Dictionary<long, int>();
        foreach (var reply in thread.Replies)
        {
            writer.Number(reply.InReplyTo is { } parent ? written.GetValueOrDefault(parent, -1) : -1);
            WriteReply(writer, reply);
            written[reply.Id] = written.Count;
        }
    }

    private static void WriteComment(WireWriter writer, CommentContent content, string author, DateTimeOffset? modified)
    {
        writer.Text(content.Text).Number(content.Runs.Count);
        foreach (var run in content.Runs)
        {
            writer.Number(run.Length).Small((byte)run.Style);
        }

        WriteByline(writer, author, modified);
    }

    private static WireWriter WriteByline(WireWriter writer, string author, DateTimeOffset? modified) =>
        writer.Text(CommentByline.NormalizeName(author)).LongNumber(modified?.UtcTicks ?? -1);

    internal static void WriteReply(WireWriter writer, CommentReply reply) =>
        WriteComment(writer.Number(reply.FileIndex).Flag(reply.IsReadOnly), reply.Content, reply.Author, reply.Modified);

    private static void WriteQuads(WireWriter writer, IReadOnlyList<Quad> quads)
    {
        writer.Number(quads.Count);
        foreach (var q in quads)
        {
            writer.Point(q.UpperLeft).Point(q.UpperRight).Point(q.LowerLeft).Point(q.LowerRight);
        }
    }

    /// <summary>
    /// Annotations taken over from a page of the document. Ids are the app's own. Text boxes and comments go through the same
    /// corrections as those read from a file (font size, character formats, control characters, length).
    /// </summary>
    public static (int PageIndex, List<Annotation> Annotations) ReadAnnotations(ReadOnlySpan<byte> payload, int pageCount)
    {
        var reader = new WireReader(payload);
        var page = reader.Number(0, pageCount - 1, "annotation page");
        var count = reader.Count(WireLimits.MaxAnnotationsPerPage, 54, "annotation");
        var result = new List<Annotation>(count);
        for (var i = 0; i < count; i++)
        {
            result.Add(ReadAnnotation(ref reader));
        }

        reader.End();
        return (page, result);
    }

    internal static Annotation ReadAnnotation(ref WireReader reader)
    {
        var kind = reader.Small();
        var color = new AnnotationColor(reader.Small(), reader.Small(), reader.Small());
        var index = reader.Number(-1, int.MaxValue, "file index");
        var isReadOnly = reader.Flag();
        var (comment, author, modified) = ReadComment(ref reader);
        var thread = ReadThread(ref reader);
        Annotation annotation = kind switch
        {
            KindHighlight => new HighlightAnnotation(AnnotationIds.Next(), color, ReadQuads(ref reader)),
            KindInk => ReadInk(ref reader, color),
            KindTextBox => ReadTextBox(ref reader, color),
            KindForeignComment => ReadForeignComment(ref reader, color),
            _ => throw new WireFormatException("unknown annotation"),
        };
        return annotation with { FileIndex = index, IsReadOnly = isReadOnly || annotation is ForeignComment, CommentContent = comment, Author = author, Modified = modified, Thread = annotation is TextBoxAnnotation ? CommentThread.Empty : thread };
    }

    private static (CommentContent Content, string Author, DateTimeOffset? Modified) ReadComment(ref WireReader reader)
    {
        var text = reader.Text(CommentText.MaxLength, "comment");
        var runs = new CommentRun[reader.Count(text.Length, 5, "comment format")];
        var covered = 0L;
        for (var i = 0; i < runs.Length; i++)
        {
            runs[i] = new CommentRun(reader.Number(1, text.Length, "comment format"), (CommentStyle)reader.Choice((int)CommentContent.AllStyles, "comment style"));
            covered += runs[i].Length;
        }

        if (runs.Length > 0 && covered != text.Length)
        {
            throw new WireFormatException("comment formats do not fit the text");
        }

        var (author, modified) = ReadByline(ref reader);
        return (CommentContent.Create(text, runs), author, modified);
    }

    private static (string Author, DateTimeOffset? Modified) ReadByline(ref WireReader reader)
    {
        var author = CommentByline.NormalizeName(reader.Text(CommentByline.MaxNameLength, "author"));
        var ticks = reader.LongNumber();
        return ticks < -1 || ticks > DateTime.MaxValue.Ticks
            ? throw new WireFormatException("invalid comment date")
            : (author, ticks < 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero));
    }

    /// <summary>An answer can only hang on one that stands before it, so there are no circles.</summary>
    private static CommentThread ReadThread(ref WireReader reader)
    {
        var isResolved = reader.Flag();
        var (author, modified) = ReadByline(ref reader);
        var entries = new int[reader.Count(WireLimits.MaxAnnotationsPerPage, 4, "status entry")];
        for (var i = 0; i < entries.Length; i++)
        {
            entries[i] = reader.Number(0, int.MaxValue, "status entry");
        }

        var replies = new CommentReply[reader.Count(WireLimits.MaxAnnotationsPerPage, 29, "answer")];
        for (var i = 0; i < replies.Length; i++)
        {
            var parent = reader.Number(-1, i - 1, "answered comment");
            replies[i] = ReadReply(ref reader) with { InReplyTo = parent < 0 ? null : replies[parent].Id };
        }

        return CommentThread.Create(replies, new CommentStatus(isResolved, author, modified), entries);
    }

    internal static CommentReply ReadReply(ref WireReader reader)
    {
        var index = reader.Number(-1, int.MaxValue, "file index");
        var isReadOnly = reader.Flag();
        var (content, author, modified) = ReadComment(ref reader);
        return new CommentReply(AnnotationIds.Next(), content, author, modified) { FileIndex = index, IsReadOnly = isReadOnly };
    }

    private static ForeignComment ReadForeignComment(ref WireReader reader, AnnotationColor color)
    {
        var hasIcon = reader.Flag();
        return new ForeignComment(AnnotationIds.Next(), color, ReadQuads(ref reader), hasIcon);
    }

    private static Quad[] ReadQuads(ref WireReader reader)
    {
        var quads = new Quad[reader.Count(WireLimits.MaxPointsPerAnnotation, 64, "quad")];
        for (var i = 0; i < quads.Length; i++)
        {
            quads[i] = new Quad(reader.Point("quad"), reader.Point("quad"), reader.Point("quad"), reader.Point("quad"));
        }

        return quads;
    }

    private static InkAnnotation ReadInk(ref WireReader reader, AnnotationColor color)
    {
        var width = reader.Coordinate("stroke width");
        var opacity = reader.Coordinate("opacity");
        var isSmooth = reader.Flag();
        if (width < 0 || opacity is < 0 or > 1)
        {
            throw new WireFormatException("invalid stroke");
        }

        var strokes = new IReadOnlyList<PointD>[reader.Count(WireLimits.MaxPointsPerAnnotation, 4, "stroke")];
        for (var i = 0; i < strokes.Length; i++)
        {
            var points = new PointD[reader.Count(WireLimits.MaxPointsPerAnnotation, 16, "point")];
            for (var k = 0; k < points.Length; k++)
            {
                points[k] = reader.Point("point");
            }

            strokes[i] = points;
        }

        return new InkAnnotation(AnnotationIds.Next(), color, width, strokes, opacity, isSmooth);
    }

    private static TextBoxAnnotation ReadTextBox(ref WireReader reader, AnnotationColor color)
    {
        var rect = reader.Rect("text box");
        var text = reader.Text(WireLimits.MaxTextLength, "text box");
        var size = reader.Coordinate("font size");
        var font = (TextBoxFont)reader.Choice((int)TextBoxFont.HelveticaBoldOblique, "font");
        var alignment = (TextBoxAlignment)reader.Choice(2, "alignment");
        var rotation = reader.Rotation();
        var runs = reader.Text(WireLimits.MaxTextLength, "character formats");
        if (rect.IsEmpty || StandardFontMetrics.Unsupported(text).Count > 0)
        {
            throw new WireFormatException("invalid text box");
        }

        var box = new TextBoxAnnotation(AnnotationIds.Next(), color, rect, text, TextBoxAnnotation.ClampFontSize(size), font, alignment, rotation);
        try
        {
            return runs.Length > 0 && StyledText.ParseRuns(text, runs, box.BaseStyle) is { } styled ? box.WithContent(styled) : box;
        }
        catch (OverflowException ex)
        {
            throw new WireFormatException("invalid character formats", ex); // lengths that add up beyond int
        }
    }
}
