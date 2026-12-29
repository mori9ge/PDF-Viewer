using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;

namespace PdfViewer.App.Viewing;

/// <summary>
/// WPF drawing of annotations that are not multiplied into tiles: ink strokes as vector geometry in page coordinates
/// (drawn with the page transform, so they are sharp at every zoom and rotation), the selection frame, and the cursors
/// of the drawing tools. Drawings are built once per <see cref="PageAnnotations"/> instance (immutable) and frozen.
/// </summary>
internal static class AnnotationVisuals
{
    private static readonly ConditionalWeakTable<PageAnnotations, Drawing> InkCache = new();

    public static Color ToColor(AnnotationColor c, byte alpha = 255) => Color.FromArgb(alpha, c.R, c.G, c.B);

    /// <summary>All ink of a page as one frozen drawing in page coordinates, or null if there is none.</summary>
    public static Drawing? GetInkDrawing(PageAnnotations annotations) =>
        annotations.Inks.Any() ? InkCache.GetValue(annotations, BuildInk) : null;

    private static Drawing BuildInk(PageAnnotations annotations)
    {
        var group = new DrawingGroup();
        foreach (var ink in annotations.Inks)
        {
            group.Children.Add(CreateInkDrawing(ink.Strokes, ink.Color, ink.Width, ink.Opacity, ink.IsSmooth));
        }

        group.Freeze();
        return group;
    }

    /// <summary>
    /// One ink annotation: round caps and joins; opacity applied to the whole stroke (overlapping segments of a marker
    /// stroke do not get darker).
    /// </summary>
    /// <param name="isSmooth">Control points of a curve (drawn in the viewer) or a polyline (read from a file).</param>
    public static Drawing CreateInkDrawing(IEnumerable<IReadOnlyList<PointD>> strokes, AnnotationColor color, double width, double opacity, bool isSmooth = true)
    {
        var pen = new Pen(new SolidColorBrush(ToColor(color)), width)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        pen.Freeze();
        var group = new DrawingGroup { Opacity = AnnotationPalette.ClampOpacity(opacity) };
        foreach (var stroke in strokes)
        {
            group.Children.Add(new GeometryDrawing(null, pen, CreateStrokeGeometry(stroke, isSmooth)));
        }

        group.Freeze();
        return group;
    }

    /// <summary>
    /// Smooth stroke geometry: quadratic Bézier segments from midpoint to midpoint with the recorded points as control
    /// points (the same curve <see cref="InkGeometry.SmoothSamples"/> writes into the PDF), so there are no corners.
    /// Strokes read from a file (<paramref name="isSmooth"/> false) are already that curve as a polyline.
    /// </summary>
    public static StreamGeometry CreateStrokeGeometry(IReadOnlyList<PointD> points, bool isSmooth = true)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            if (points.Count > 0)
            {
                ctx.BeginFigure(ToPoint(points[0]), false, false);
                if (points.Count == 1)
                {
                    ctx.LineTo(ToPoint(points[0]), true, true);
                }
                else if (points.Count == 2)
                {
                    ctx.LineTo(ToPoint(points[1]), true, true);
                }
                else if (!isSmooth)
                {
                    // A polyline read from a file: drawn exactly as other viewers draw it.
                    ctx.PolyLineTo(points.Skip(1).Select(ToPoint).ToList(), true, true);
                }
                else
                {
                    for (var i = 1; i < points.Count - 1; i++)
                    {
                        var end = i == points.Count - 2 ? points[^1] : InkGeometry.Mid(points[i], points[i + 1]);
                        ctx.QuadraticBezierTo(ToPoint(points[i]), ToPoint(end), true, true);
                    }
                }
            }
        }

        geometry.Freeze();
        return geometry;
    }

    public static Point ToPoint(PointD p) => new(p.X, p.Y);

    /// <summary>
    /// Sign of a commented place, <see cref="CommentGeometry.SignSize"/> wide and high: a speech bubble. It lies on the paper, so it
    /// looks the same in every theme.
    /// </summary>
    public static readonly Drawing CommentSign = CreateCommentSign(Theme.DesignTokens.CommentSign, resolved: false);

    /// <summary>The sign of a settled comment: gray with a check mark.</summary>
    public static readonly Drawing ResolvedCommentSign = CreateCommentSign(Theme.DesignTokens.ResolvedCommentSign, resolved: true);

    private static DrawingGroup CreateCommentSign(Color color, bool resolved)
    {
        var bubble = new CombinedGeometry(
            GeometryCombineMode.Union,
            new RectangleGeometry(new Rect(1, 1, 14, 10.5), 2.5, 2.5),
            new PathGeometry(new[] { new PathFigure(new Point(4, 10), new PathSegment[] { new LineSegment(new Point(4, 15), true), new LineSegment(new Point(9, 10), true) }, true) }));
        var line = Theme.DesignTokens.FrozenPen(Theme.DesignTokens.Paper, 1.2);
        var group = new DrawingGroup { Transform = new ScaleTransform(CommentGeometry.SignSize / 16, CommentGeometry.SignSize / 16) }; // drawn on 16 x 16
        group.Children.Add(new GeometryDrawing(Theme.DesignTokens.Frozen(color), Theme.DesignTokens.FrozenPen(Theme.DesignTokens.Paper, 1), bubble));
        if (resolved)
        {
            var check = new PathGeometry(new[] { new PathFigure(new Point(4.75, 6.25), new PathSegment[] { new LineSegment(new Point(7, 8.5), true), new LineSegment(new Point(11.25, 4), true) }, false) });
            group.Children.Add(new GeometryDrawing(null, Theme.DesignTokens.FrozenPen(Theme.DesignTokens.Paper, 1.5), check));
        }
        else
        {
            group.Children.Add(new GeometryDrawing(null, line, new LineGeometry(new Point(4, 4.75), new Point(12, 4.75))));
            group.Children.Add(new GeometryDrawing(null, line, new LineGeometry(new Point(4, 7.75), new Point(9.5, 7.75))));
        }

        group.Freeze();
        return group;
    }

    /// <summary>A mark that is not in the document yet: its color, half transparent (the text below stays readable).</summary>
    public static Brush PreviewBrush(AnnotationColor color) => Theme.DesignTokens.Frozen(ToColor(color, 0x80));

    private static readonly double[] SelectionDashes = { 4.0, 3.0 };

    /// <summary>Frame around the selected annotation (view coordinates).</summary>
    public static readonly Pen SelectionPen = CreateSelectionPen();

    private static Pen CreateSelectionPen()
    {
        var pen = new Pen(Theme.DesignTokens.EditChromeBrush, 1.5) { DashStyle = new DashStyle(SelectionDashes, 0) };
        pen.Freeze();
        return pen;
    }

    /// <summary>Eraser cursor, drawn at runtime (no icon package): a tilted eraser with the hot spot at its tip.</summary>
    public static Cursor EraserCursor => _eraserCursor ??= CreateCursor(DrawEraser, 32, 4, 27);

    private static Cursor? _eraserCursor;

    private static void DrawEraser(DrawingContext dc)
    {
        dc.PushTransform(new RotateTransform(-40, 16, 16));
        var outline = new Pen(Brushes.Black, 1.2);
        dc.DrawRoundedRectangle(Brushes.White, outline, new Rect(10, 6, 12, 14), 2, 2);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0xF0, 0x7A, 0xA0)), outline, new Rect(10, 20, 12, 8), 2, 2);
        dc.Pop();
    }

    /// <summary>
    /// Builds a cursor from a drawing: a .cur file with one PNG-compressed 32x32 image (supported since Windows Vista).
    /// </summary>
    private static Cursor CreateCursor(Action<DrawingContext> draw, int size, int hotX, int hotY)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            draw(dc);
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var png = new MemoryStream();
        encoder.Save(png);

        var cur = new MemoryStream();
        using (var w = new BinaryWriter(cur, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write((ushort)0); // reserved
            w.Write((ushort)2); // type: cursor
            w.Write((ushort)1); // one image
            w.Write((byte)size);
            w.Write((byte)size);
            w.Write((byte)0); // no palette
            w.Write((byte)0);
            w.Write((ushort)hotX);
            w.Write((ushort)hotY);
            w.Write((uint)png.Length);
            w.Write((uint)22); // offset of the image data
            w.Write(png.ToArray());
        }

        cur.Position = 0;
        return new Cursor(cur, scaleWithDpi: true);
    }
}
