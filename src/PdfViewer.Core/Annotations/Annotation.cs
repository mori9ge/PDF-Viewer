using System.Globalization;

namespace PdfViewer.Core.Annotations;

/// <summary>An opaque RGB color (0..255 per channel).</summary>
public readonly record struct AnnotationColor(byte R, byte G, byte B)
{
    /// <summary>"#RRGGBB" (settings, diagnostics).</summary>
    public string ToHex() => string.Create(CultureInfo.InvariantCulture, $"#{R:X2}{G:X2}{B:X2}");

    /// <summary>Parses "#RRGGBB" or "RRGGBB"; returns <paramref name="fallback"/> for anything else.</summary>
    public static AnnotationColor ParseOrDefault(string? hex, AnnotationColor fallback)
    {
        var s = hex?.Trim().TrimStart('#');
        return s is { Length: 6 } && uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)
            ? new AnnotationColor((byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : fallback;
    }

    public override string ToString() => ToHex();
}

/// <summary>
/// A quadrilateral in page coordinates (points, origin top-left, Y down; see <see cref="Layout.PageTransform"/>), in the
/// order PDF viewers use for /QuadPoints: upper left, upper right, lower left, lower right of the text line.
/// Highlights created here are axis-parallel in page coordinates (one quad per line).
/// </summary>
public readonly record struct Quad(PointD UpperLeft, PointD UpperRight, PointD LowerLeft, PointD LowerRight)
{
    /// <summary>The quad of an axis-parallel rectangle (top edge = upper edge of the text line).</summary>
    public static Quad FromRect(RectD r) =>
        new(new PointD(r.Left, r.Top), new PointD(r.Right, r.Top), new PointD(r.Left, r.Bottom), new PointD(r.Right, r.Bottom));

    /// <summary>Axis-parallel bounds of the four points.</summary>
    public RectD Bounds => RectD.FromLtrb(
        Math.Min(Math.Min(UpperLeft.X, UpperRight.X), Math.Min(LowerLeft.X, LowerRight.X)),
        Math.Min(Math.Min(UpperLeft.Y, UpperRight.Y), Math.Min(LowerLeft.Y, LowerRight.Y)),
        Math.Max(Math.Max(UpperLeft.X, UpperRight.X), Math.Max(LowerLeft.X, LowerRight.X)),
        Math.Max(Math.Max(UpperLeft.Y, UpperRight.Y), Math.Max(LowerLeft.Y, LowerRight.Y)));
}

/// <summary>
/// An annotation of one source page. Coordinates are page coordinates (zoom independent, the user rotation not applied);
/// only <see cref="Layout.PageTransform"/> maps them to the view. Instances are immutable; changes create new ones.
/// </summary>
/// <param name="Id">Unique within the process (<see cref="AnnotationIds"/>).</param>
/// <param name="Color">Highlight: the multiply color; ink: the stroke color.</param>
public abstract record Annotation(long Id, AnnotationColor Color)
{
    /// <summary>
    /// The comment on this place (PDF /Contents, decision 181), normalized by <see cref="CommentText"/>; empty if there is none.
    /// A text box has none: its /Contents is the text it shows.
    /// </summary>
    public string Comment
    {
        get => CommentContent.Text;
        init => CommentContent = CommentContent.Plain(value);
    }

    /// <summary>The comment with its character formats (PDF /RC, decision 185).</summary>
    public CommentContent CommentContent { get; init; } = CommentContent.Empty;

    /// <summary>Who wrote the comment (PDF /T), empty if the file does not say.</summary>
    public string Author { get; init; } = string.Empty;

    /// <summary>When the comment was written or last changed (PDF /M), in UTC.</summary>
    public DateTimeOffset? Modified { get; init; }

    /// <summary>Answers and status of the comment (decision 187).</summary>
    public CommentThread Thread { get; init; } = CommentThread.Empty;

    /// <summary>There is a comment to show; also an answer without one.</summary>
    public bool HasComment => !string.IsNullOrWhiteSpace(Comment) || !Thread.Replies.IsEmpty;

    /// <summary>
    /// Where the annotation stands on the page of its file, not counting form fields and pop-up windows; -1: made in the viewer. Saving finds the
    /// original by it and changes only what the user has changed (<see cref="AnnotationEdit"/>, decision 183).
    /// </summary>
    public int FileIndex { get; init; } = -1;

    /// <summary>Shown but never changed: the file has locked it, or the viewer cannot write this kind.</summary>
    public bool IsReadOnly { get; init; }

    /// <summary>Bounds in page coordinates (ink: including half the stroke width).</summary>
    public abstract RectD Bounds { get; }

    /// <summary>True if <paramref name="point"/> (page coordinates) hits the annotation within <paramref name="tolerance"/> points.</summary>
    public abstract bool HitTest(PointD point, double tolerance);

    /// <summary>The same annotation with another color.</summary>
    public abstract Annotation WithColor(AnnotationColor color);

    /// <summary>Never the comment or text: what a user writes must not reach the log by accident.</summary>
    public sealed override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{GetType().Name} {Id}");
}

/// <summary>A text highlight (PDF /Subtype /Highlight): one quad per line, drawn in multiply mode.</summary>
public sealed record HighlightAnnotation(long Id, AnnotationColor Color, IReadOnlyList<Quad> Quads) : Annotation(Id, Color)
{
    private readonly RectD _bounds = Quads.Aggregate(RectD.Empty, (acc, q) => acc.Union(q.Bounds));

    public override RectD Bounds => _bounds;

    public override bool HitTest(PointD point, double tolerance) =>
        _bounds.Inflate(tolerance, tolerance).Contains(point) && Quads.Any(q => q.Bounds.Inflate(tolerance, tolerance).Contains(point));

    public override Annotation WithColor(AnnotationColor color) => this with { Color = color };
}

/// <summary>
/// A comment of another program on something the viewer does not manage: a sticky note, underlined text, a rectangle, a stamp
/// (decision 182). It stays on the page, where PDFium draws it; the viewer only shows its text. Always read-only.
/// </summary>
/// <param name="Quads">Where a click opens the comment: the marked lines, or the rectangle of the annotation.</param>
/// <param name="HasIcon">The annotation looks like a comment by itself (a sticky note), so it gets no second sign.</param>
public sealed record ForeignComment(long Id, AnnotationColor Color, IReadOnlyList<Quad> Quads, bool HasIcon) : Annotation(Id, Color)
{
    private readonly RectD _bounds = Quads.Aggregate(RectD.Empty, (acc, q) => acc.Union(q.Bounds));

    public override RectD Bounds => _bounds;

    public override bool HitTest(PointD point, double tolerance) =>
        _bounds.Inflate(tolerance, tolerance).Contains(point) && Quads.Any(q => q.Bounds.Inflate(tolerance, tolerance).Contains(point));

    /// <summary>Its color belongs to the file.</summary>
    public override Annotation WithColor(AnnotationColor color) => this;
}

/// <summary>Freehand drawing (PDF /Subtype /Ink): strokes of points, width in points, optional opacity.</summary>
/// <param name="IsSmooth">
/// True for strokes drawn in the viewer: the points are control points of a smooth curve (drawn as quadratic Béziers,
/// written into the PDF as densely sampled curve). False for strokes read from a PDF: the points already are the
/// polyline to draw and are written back unchanged. Without this distinction every save would sample the samples
/// again and multiply the point count (a stroke saved five times had grown to 120,000 points).
/// </param>
public sealed record InkAnnotation(long Id, AnnotationColor Color, double Width, IReadOnlyList<IReadOnlyList<PointD>> Strokes, double Opacity = 1, bool IsSmooth = true) : Annotation(Id, Color)
{
    /// <summary>
    /// Computed once (strokes are immutable; never change <see cref="Strokes"/> or <see cref="Width"/> with a
    /// <c>with</c> expression, create a new annotation). Hit tests check it before measuring distances to segments.
    /// </summary>
    private readonly RectD _bounds = ComputeBounds(Strokes, Width);

    public override RectD Bounds => _bounds;

    /// <summary>Hit if the point lies within half the stroke width plus <paramref name="tolerance"/> of a stroke.</summary>
    public override bool HitTest(PointD point, double tolerance)
    {
        if (!_bounds.Inflate(tolerance, tolerance).Contains(point))
        {
            return false;
        }

        var reach = (Width / 2) + tolerance;
        return Strokes.Any(s => InkGeometry.DistanceToPolyline(point, s) <= reach);
    }

    private static RectD ComputeBounds(IReadOnlyList<IReadOnlyList<PointD>> strokes, double width)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var stroke in strokes)
        {
            foreach (var p in stroke)
            {
                minX = Math.Min(minX, p.X);
                minY = Math.Min(minY, p.Y);
                maxX = Math.Max(maxX, p.X);
                maxY = Math.Max(maxY, p.Y);
            }
        }

        return minX > maxX ? RectD.Empty : RectD.FromLtrb(minX, minY, maxX, maxY).Inflate(width / 2, width / 2);
    }

    public override Annotation WithColor(AnnotationColor color) => this with { Color = color };
}

/// <summary>Process-wide unique annotation ids (also for annotations read from PDF files).</summary>
public static class AnnotationIds
{
    private static long _next;

    public static long Next() => Interlocked.Increment(ref _next);
}

/// <summary>Colors offered in the UI (constants, one place to change them).</summary>
public static class AnnotationPalette
{
    /// <summary>Highlighter colors: light tones, multiplied onto the page (black text stays black).</summary>
    public static readonly IReadOnlyList<(string Name, AnnotationColor Color)> Highlight = new[]
    {
        ("Gelb", new AnnotationColor(0xFF, 0xF0, 0x66)),
        ("Grün", new AnnotationColor(0xA6, 0xF2, 0x9A)),
        ("Blau", new AnnotationColor(0x9F, 0xD4, 0xFF)),
        ("Rosa", new AnnotationColor(0xFF, 0xA6, 0xD2)),
        ("Orange", new AnnotationColor(0xFF, 0xC2, 0x66)),
        ("Lila", new AnnotationColor(0xD4, 0xB3, 0xFF)),
    };

    /// <summary>Pen colors: black and eight colors.</summary>
    public static readonly IReadOnlyList<(string Name, AnnotationColor Color)> Pen = new[]
    {
        ("Schwarz", new AnnotationColor(0x00, 0x00, 0x00)),
        ("Rot", new AnnotationColor(0xE5, 0x39, 0x35)),
        ("Orange", new AnnotationColor(0xFB, 0x8C, 0x00)),
        ("Gelb", new AnnotationColor(0xFD, 0xD8, 0x35)),
        ("Grün", new AnnotationColor(0x43, 0xA0, 0x47)),
        ("Türkis", new AnnotationColor(0x00, 0xAC, 0xC1)),
        ("Blau", new AnnotationColor(0x1E, 0x88, 0xE5)),
        ("Lila", new AnnotationColor(0x8E, 0x24, 0xAA)),
        ("Rosa", new AnnotationColor(0xD8, 0x1B, 0x60)),
    };

    /// <summary>Preset stroke widths in points; the slider covers <see cref="MinPenWidth"/>..<see cref="MaxPenWidth"/>.</summary>
    public static readonly IReadOnlyList<double> PenWidths = new[] { 1.0, 2.0, 4.0, 8.0 };

    public const double MinPenWidth = 0.5;
    public const double MaxPenWidth = 20;
    public const double DefaultPenWidth = 2;

    public static AnnotationColor DefaultHighlight => Highlight[0].Color;

    public static AnnotationColor DefaultPen => Pen[0].Color;

    public static double ClampPenWidth(double width) => double.IsFinite(width) ? Math.Clamp(width, MinPenWidth, MaxPenWidth) : DefaultPenWidth;

    public static double ClampOpacity(double opacity) => double.IsFinite(opacity) ? Math.Clamp(opacity, 0.1, 1) : 1;
}
