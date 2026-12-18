using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Layout;

namespace PdfViewer.App.Printing;

/// <summary>
/// The print preview of one page (decision 53), built from the live pipeline: the page bitmap comes from the same
/// render path as tiles and thumbnails (<see cref="DocumentSession.RenderPrintPreview"/>: PDFium, form values,
/// multiplied highlights, but as the printer sees it), ink and text boxes are drawn on top as the same vector drawings
/// the views use (<see cref="AnnotationVisuals"/>, <see cref="TextBoxVisuals"/>). The real print renders the temporary
/// print PDF instead; an integration test compares both pixel by pixel.
/// </summary>
internal static class PrintPreviewRenderer
{
    /// <summary>Worker thread: the page bitmap (frozen) at the given pixel size.</summary>
    /// <param name="page">The page with the rotation it gets on the sheet (user rotation plus any content rotation).</param>
    public static BitmapSource RenderBase(DocumentSession session, PageRef page, int pixelWidth, int pixelHeight, bool annotations, CancellationToken ct)
    {
        using var buffer = session.RenderPrintPreview(page, pixelWidth, pixelHeight, annotations, ct);
        ct.ThrowIfCancellationRequested();
        var bitmap = BitmapSource.Create(buffer.Width, buffer.Height, 96, 96, PixelFormats.Bgr32, null, buffer.Pixels, buffer.Stride);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>
    /// Draws a page into <paramref name="target"/> (the page as displayed after <paramref name="page"/>'s rotation):
    /// the bitmap (if any) and, with <paramref name="annotations"/>, its ink and text boxes as vectors through the
    /// page transform, clipped to the page.
    /// </summary>
    /// <param name="unrotatedSize">Page size in points at rotation 0 (page coordinates).</param>
    public static void DrawPage(DrawingContext dc, BitmapSource? bitmap, PageAnnotations? annotations, PageRef page, SizeD unrotatedSize, Rect target)
    {
        if (bitmap is not null)
        {
            dc.DrawImage(bitmap, target);
        }

        if (annotations is null || annotations.Count == 0)
        {
            return;
        }

        var ink = AnnotationVisuals.GetInkDrawing(annotations);
        var boxes = TextBoxVisuals.GetPageDrawing(annotations);
        if (ink is null && boxes is null)
        {
            return;
        }

        var transform = new PageTransform(new RectD(0, 0, unrotatedSize.Width, unrotatedSize.Height), page.Rotation, 1, new PointD(target.X, target.Y));
        var display = transform.DisplaySize;
        transform = transform with { Scale = display.Width > 0 ? target.Width / display.Width : 1 };
        var m = transform.ToViewMatrix();
        dc.PushClip(new RectangleGeometry(target));
        dc.PushTransform(new MatrixTransform(m.M11, m.M12, m.M21, m.M22, m.OffsetX, m.OffsetY));
        if (ink is not null)
        {
            dc.DrawDrawing(ink);
        }

        if (boxes is not null)
        {
            dc.DrawDrawing(boxes);
        }

        dc.Pop();
        dc.Pop();
    }

    /// <summary>
    /// Bitmap plus vector annotations into one BGRA image of the given size (thread with a dispatcher, STA): what the
    /// preview shows for this page, at print resolution. Used by the comparison with the print path.
    /// </summary>
    public static BitmapSource Compose(BitmapSource bitmap, PageAnnotations? annotations, PageRef page, SizeD unrotatedSize, int pixelWidth, int pixelHeight)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var target = new Rect(0, 0, pixelWidth, pixelHeight);
            dc.DrawRectangle(Brushes.White, null, target);
            DrawPage(dc, bitmap, annotations, page, unrotatedSize, target);
        }

        var result = new RenderTargetBitmap(pixelWidth, pixelHeight, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        result.Freeze();
        return result;
    }
}
