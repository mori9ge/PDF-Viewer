using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;

namespace PdfViewer.App.Viewing;

/// <summary>
/// WPF drawing of text boxes (decision 44): the glyph outlines of <see cref="TextBoxPaths"/> (the same paths the
/// appearance stream gets) filled as vector geometry in page coordinates, clipped to the box, drawn with the page
/// matrix like ink. Sharp at every zoom and rotation, never part of a tile. Drawings are built once per (immutable)
/// annotation and frozen.
/// </summary>
internal static class TextBoxVisuals
{
    private static readonly ConditionalWeakTable<TextBoxAnnotation, Drawing> BoxCache = new();
    private static readonly ConditionalWeakTable<PageAnnotations, Drawing> PageCache = new();
    private static int _loading;

    /// <summary>Raised on the UI thread once the glyph outlines are available (views redraw).</summary>
    public static event EventHandler? OutlinesLoaded;

    /// <summary>The outlines, or null while they are read in the background (started on first request).</summary>
    public static GlyphOutlineSet? Outlines
    {
        get
        {
            if (PdfiumGlyphOutlines.IsLoaded)
            {
                return PdfiumGlyphOutlines.Get();
            }

            EnsureLoading();
            return null;
        }
    }

    /// <summary>Reads the outlines in the background (app start; PDFium lock for a few milliseconds).</summary>
    public static void EnsureLoading()
    {
        if (PdfiumGlyphOutlines.IsLoaded || Interlocked.Exchange(ref _loading, 1) == 1)
        {
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;
        BackgroundTasks.Run(() =>
        {
            PdfiumGlyphOutlines.Get();
            dispatcher?.BeginInvoke(() => OutlinesLoaded?.Invoke(null, EventArgs.Empty));
        }, "read glyph outlines");
    }

    /// <summary>All text boxes of a page as one frozen drawing in page coordinates, or null if there is none (or the outlines are not read yet).</summary>
    public static Drawing? GetPageDrawing(PageAnnotations annotations)
    {
        if (!annotations.Items.Any(a => a is TextBoxAnnotation) || Outlines is null)
        {
            return null;
        }

        return PageCache.GetValue(annotations, BuildPage);
    }

    /// <summary>One text box (cached), or null while the outlines are read.</summary>
    public static Drawing? GetBoxDrawing(TextBoxAnnotation box) =>
        Outlines is null ? null : BoxCache.GetValue(box, Build);

    /// <summary>A box that is not stored (the one being edited or dragged): built without caching.</summary>
    public static Drawing? CreateDrawing(TextBoxAnnotation box) => Outlines is null ? null : Build(box);

    private static Drawing BuildPage(PageAnnotations annotations)
    {
        var group = new DrawingGroup();
        foreach (var box in annotations.Items.OfType<TextBoxAnnotation>())
        {
            group.Children.Add(BoxCache.GetValue(box, Build));
        }

        group.Freeze();
        return group;
    }

    private static Drawing Build(TextBoxAnnotation box)
    {
        var group = new DrawingGroup { ClipGeometry = new RectangleGeometry(new Rect(box.Rect.X, box.Rect.Y, box.Rect.Width, box.Rect.Height)) };
        foreach (var paths in TextBoxPaths.Build(box, Outlines!))
        {
            var geometry = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var ctx = geometry.Open())
            {
                var open = false;
                foreach (var cmd in paths.Commands)
                {
                    switch (cmd.Verb)
                    {
                        case PathVerb.MoveTo:
                            ctx.BeginFigure(P(cmd.P1), true, true);
                            open = true;
                            break;
                        case PathVerb.LineTo when open:
                            ctx.LineTo(P(cmd.P1), true, false);
                            break;
                        case PathVerb.CubicTo when open:
                            ctx.BezierTo(P(cmd.P1), P(cmd.P2), P(cmd.P3), true, false);
                            break;
                    }
                }
            }

            geometry.Freeze();
            var brush = new SolidColorBrush(AnnotationVisuals.ToColor(paths.Color));
            brush.Freeze();
            group.Children.Add(new GeometryDrawing(brush, null, geometry));
        }

        group.Freeze();
        return group;
    }

    private static Point P(PointD p) => new(p.X, p.Y);
}
