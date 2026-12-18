using System.IO;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Annotations against real PDFium (E3, E6): highlights and ink are written as real PDF annotations with appearance
/// streams, read back into the store without duplicates (also after saving twice and on rotated pages), other annotation
/// types are kept, and the multiply rendering keeps black text black.
/// </summary>
public class AnnotationTests
{
    private const int FpdfAnnotText = 1;
    private const int FpdfAnnotHighlight = 9;
    private const int FpdfAnnotInk = 15;

    private static readonly AnnotationColor Yellow = AnnotationPalette.DefaultHighlight;
    private static readonly AnnotationColor Red = new(0xE5, 0x39, 0x35);

    private static byte[] CreatePdf(int ownRotation = 0, bool withNote = false)
    {
        using var builder = new PdfiumPdfBuilder();
        var page = builder.AddPage(595, 842);
        builder.AddText(page, "Ueberschrift zum Markieren", 24, 50, 760);
        for (var i = 0; i < 8; i++)
        {
            builder.AddText(page, $"Zeile {i + 1} mit schwarzem Text zum Markieren", 12, 50, 700 - (i * 18));
        }

        if (withNote)
        {
            builder.AddNoteAnnotation(page, 500, 780, "Kommentar bleibt erhalten");
        }

        builder.SetRotation(page, ownRotation);
        return builder.ToArray();
    }

    private static (PdfiumSources Sources, PageListModel Model) Open(byte[] pdf)
    {
        var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(pdf), "a.pdf", null);
        var model = new PageListModel { AnnotationSource = sources };
        model.Reset(sources.PagesOf(s.Id));
        return (sources, model);
    }

    private static HighlightAnnotation HighlightOf(PageText text, int line, AnnotationColor color) =>
        new(AnnotationIds.Next(), color, InkGeometry.MergeLines(new[] { text.Lines[line].Bounds }).Select(Quad.FromRect).ToList());

    private static InkAnnotation Ink(double width = 3) =>
        new(AnnotationIds.Next(), Red, width, new[] { (IReadOnlyList<PointD>)new[] { new PointD(100, 400), new PointD(150, 420), new PointD(200, 400), new PointD(260, 450) } });

    private static byte[] Save(PdfiumSources sources, PageListModel model)
    {
        var store = model.Annotations;
        using var ms = new MemoryStream();
        new PdfiumAssembler(sources).Assemble(model.Pages, p => model.GetManagedAnnotations(store, p), ms, null, CancellationToken.None);
        return ms.ToArray();
    }

    [Fact]
    public void Highlight_and_ink_are_saved_as_pdf_annotations_with_appearance_and_read_back()
    {
        var (sources, model) = Open(CreatePdf(withNote: true));
        using (sources)
        {
            var page = model[0];
            var text = sources.GetPageText(page, CancellationToken.None);
            var highlight = HighlightOf(text, 1, Yellow);
            var ink = Ink();
            Assert.True(model.AddAnnotations(new[] { (page, (Annotation)highlight), (page, (Annotation)ink) }));
            Assert.True(model.IsDirty);

            var saved = Save(sources, model);
            using var doc = PdfiumDocument.Open(saved);

            // In the file: the note, one highlight and one ink annotation, each with an appearance stream.
            var raw = doc.InspectFileAnnotations(0);
            Assert.Equal(1, raw.Count(a => a.Subtype == FpdfAnnotText));
            Assert.Equal(1, raw.Count(a => a.Subtype == FpdfAnnotHighlight));
            Assert.Equal(1, raw.Count(a => a.Subtype == FpdfAnnotInk));
            Assert.Contains("gs", raw.Single(a => a.Subtype == FpdfAnnotHighlight).Appearance, StringComparison.Ordinal); // ExtGState with Multiply
            Assert.False(string.IsNullOrWhiteSpace(raw.Single(a => a.Subtype == FpdfAnnotInk).Appearance));

            // Read back into the store: same colors and positions.
            var read = doc.GetImportedAnnotations(0);
            var h = Assert.Single(read.Highlights);
            Assert.Equal(Yellow, h.Color);
            AssertRect(highlight.Quads[0].Bounds, h.Quads[0].Bounds, 0.05);
            var i = Assert.Single(read.Inks);
            Assert.Equal(Red, i.Color);
            Assert.Equal(3, i.Width, 3);
            AssertRect(ink.Bounds, i.Bounds, 1.0);

            // Taken over: removed from the in-memory page (not rendered twice), the note stays.
            var remaining = doc.InspectFileAnnotations(0);
            Assert.Equal(new[] { FpdfAnnotText }, remaining.Select(a => a.Subtype));
        }
    }

    [Fact]
    public void Saving_again_writes_no_duplicates()
    {
        var (sources, model) = Open(CreatePdf());
        byte[] first;
        using (sources)
        {
            var text = sources.GetPageText(model[0], CancellationToken.None);
            model.AddAnnotations(new[] { (model[0], (Annotation)HighlightOf(text, 2, Yellow)), (model[0], (Annotation)Ink()) });
            first = Save(sources, model);
        }

        // Reopen and save without changes: once with the page loaded (taken over), once without.
        var (sources2, model2) = Open(first);
        using (sources2)
        {
            sources2.GetPageText(model2[0], CancellationToken.None); // loads the page: annotations taken over
            Assert.Equal(2, model2.GetAnnotations(model2[0]).Count);
            using var second = PdfiumDocument.Open(Save(sources2, model2));
            Assert.Equal(1, second.InspectFileAnnotations(0).Count(a => a.Subtype == FpdfAnnotHighlight));
            Assert.Equal(1, second.InspectFileAnnotations(0).Count(a => a.Subtype == FpdfAnnotInk));
        }

        var (sources3, model3) = Open(first);
        using (sources3)
        {
            Assert.Null(model3.GetManagedAnnotations(model3.Annotations, model3[0])); // page never loaded
            using var third = PdfiumDocument.Open(Save(sources3, model3));
            Assert.Equal(2, third.InspectFileAnnotations(0).Count(a => a.Subtype is FpdfAnnotHighlight or FpdfAnnotInk));
        }
    }

    [Fact]
    public void Saving_again_and_again_does_not_grow_strokes()
    {
        // Regression: every save sampled the already sampled curve again (x6 per save, 120,000 points after a few saves).
        var wave = Enumerable.Range(0, 60).Select(i => new PointD(60 + (i * 7), 400 + (40 * Math.Sin(i / 5.0)))).ToArray();
        var (sources, model) = Open(CreatePdf());
        byte[] file;
        using (sources)
        {
            model.AddAnnotations(new[] { (model[0], (Annotation)new InkAnnotation(AnnotationIds.Next(), Red, 2, new[] { (IReadOnlyList<PointD>)wave })) });
            file = Save(sources, model);
        }

        var counts = new List<int>();
        var appearances = new List<int>();
        for (var cycle = 0; cycle < 5; cycle++)
        {
            var (s, m) = Open(file);
            using (s)
            {
                var ink = Assert.Single(s.GetImported(m[0]).Inks); // takes the page over, so saving writes it again
                Assert.False(ink.IsSmooth);
                counts.Add(ink.Strokes.Sum(st => st.Count));
                file = Save(s, m);
            }

            using var doc = PdfiumDocument.Open(file);
            appearances.Add(doc.InspectFileAnnotations(0).Single(a => a.Subtype == FpdfAnnotInk).Appearance.Length);
        }

        Assert.True(counts.Max() - counts.Min() <= 2, $"point counts per save: {string.Join(", ", counts)}");
        Assert.True(appearances.Max() <= appearances.Min() * 1.05, $"appearance sizes per save: {string.Join(", ", appearances)}");
        Assert.True(counts[0] < 2000, $"points after the first save: {counts[0]}");
    }

    [Fact]
    public void Blown_up_strokes_of_a_file_are_reduced_without_visible_change()
    {
        // A file whose stroke has 120,000 points (as written by the earlier version): read with at most 4,000.
        var dense = Enumerable.Range(0, 120_000).Select(i => new PointD(60 + (i * 0.004), 400 + (40 * Math.Sin(i / 2000.0)))).ToArray();
        var (sources, model) = Open(CreatePdf());
        byte[] file;
        using (sources)
        {
            model.AddAnnotations(new[] { (model[0], (Annotation)new InkAnnotation(AnnotationIds.Next(), Red, 2, new[] { (IReadOnlyList<PointD>)dense }, IsSmooth: false)) });
            file = Save(sources, model);
        }

        using var doc = PdfiumDocument.Open(file);
        var read = Assert.Single(doc.GetImportedAnnotations(0).Inks).Strokes[0];
        Assert.True(read.Count <= InkGeometry.MaxImportedPoints, $"points: {read.Count}");
        foreach (var p in dense.Where((_, i) => i % 997 == 0))
        {
            Assert.True(InkGeometry.DistanceToPolyline(p, read) < 0.1, $"deviation at {p}");
        }
    }

    [Fact]
    public void Removing_and_undo_are_saved_correctly()
    {
        var (sources, model) = Open(CreatePdf());
        using (sources)
        {
            var text = sources.GetPageText(model[0], CancellationToken.None);
            var h = HighlightOf(text, 3, Yellow);
            model.AddAnnotations(new[] { (model[0], (Annotation)h) });
            model.SetAnnotationColor(model[0], h.Id, Red);
            model.RemoveAnnotation(model[0], h.Id);
            using (var none = PdfiumDocument.Open(Save(sources, model)))
            {
                Assert.DoesNotContain(none.InspectFileAnnotations(0), a => a.Subtype == FpdfAnnotHighlight);
            }

            model.Undo(); // back: red highlight
            using var back = PdfiumDocument.Open(Save(sources, model));
            Assert.Equal(Red, Assert.Single(back.GetImportedAnnotations(0).Highlights).Color);
        }
    }

    [Theory]
    [InlineData(0, 90)]
    [InlineData(90, 90)]
    [InlineData(270, 180)]
    public void Annotation_on_a_rotated_page_stays_on_the_same_text(int ownRotation, int userRotation)
    {
        var (sources, model) = Open(CreatePdf(ownRotation));
        using (sources)
        {
            var text = sources.GetPageText(model[0], CancellationToken.None);
            var line = text.Lines[4];
            var lineText = text.GetText(line.Start, line.End);
            model.AddAnnotations(new[] { (model[0], (Annotation)HighlightOf(text, 4, Yellow)) });
            model.Rotate(new[] { 0 }, userRotation);

            using var saved = PdfiumDocument.Open(Save(sources, model));
            Assert.Equal((ownRotation + userRotation) % 360, saved.GetPageRotation(0));

            // On the saved page (its own page coordinates) the highlight covers exactly that line.
            var savedText = saved.GetPageText(0, CancellationToken.None);
            var quad = Assert.Single(Assert.Single(saved.GetImportedAnnotations(0).Highlights).Quads);
            var covered = savedText.Lines.Single(l => l.Bounds.Inflate(0.5, 0.5).Contains(quad.Bounds.Center));
            Assert.Equal(lineText, savedText.GetText(covered.Start, covered.End));
            AssertRect(covered.Bounds, quad.Bounds, 0.6);
        }
    }

    [Fact]
    public void Multiplied_highlight_keeps_black_text_and_colors_only_the_background()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(CreatePdf()), "a.pdf", null);
        var page = new PageRef(s.Id, 0);
        var size = sources.GetPageSize(page);
        var text = sources.GetPageText(page, CancellationToken.None);
        var line = text.Lines[1].Bounds;
        var highlight = HighlightOf(text, 1, Yellow);

        // A tile at 200 % around the line: render twice, multiply the highlight into one of them.
        const double scale = 2;
        var source = new RectD(40, line.Top - 20, 400, line.Height + 40);
        var (w, h) = ((int)(source.Width * scale), (int)(source.Height * scale));
        using var plain = sources.RenderTile(page, source, w, h, CancellationToken.None);
        using var marked = sources.RenderTile(page, source, w, h, CancellationToken.None);
        var transform = HighlightCompositor.TileTransform(size, 0, source, scale);
        Assert.Equal(1, HighlightCompositor.Apply(marked, transform, new[] { highlight }));

        var inside = transform.ToView(line);
        int dark = 0, white = 0, outside = 0;
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var i = (y * plain.Stride) + (x * 4);
                var (b0, g0, r0) = (plain.Pixels[i], plain.Pixels[i + 1], plain.Pixels[i + 2]);
                var (b1, g1, r1) = (marked.Pixels[i], marked.Pixels[i + 1], marked.Pixels[i + 2]);
                var fully = x >= Math.Ceiling(inside.Left) && x + 1 <= Math.Floor(inside.Right) && y >= Math.Ceiling(inside.Top) && y + 1 <= Math.Floor(inside.Bottom);
                var touched = new RectD(x, y, 1, 1).IntersectsWith(inside);
                if (!touched)
                {
                    // Outside the highlight: unchanged.
                    Assert.Equal((b0, g0, r0), (b1, g1, r1));
                    outside++;
                }
                else if (fully && r0 < 40 && g0 < 40 && b0 < 40)
                {
                    // Black text pixel: stays (at most as dark as before, never lighter, small tolerance).
                    Assert.True(r1 <= r0 + 1 && g1 <= g0 + 1 && b1 <= b0 + 1, $"text pixel {x},{y} changed");
                    dark++;
                }
                else if (fully && r0 == 255 && g0 == 255 && b0 == 255)
                {
                    // White background: exactly the marker color (multiply with white).
                    Assert.Equal((Yellow.B, Yellow.G, Yellow.R), (b1, g1, r1));
                    white++;
                }
            }
        }

        Assert.True(dark > 50, $"text pixels checked: {dark}");
        Assert.True(white > 1000, $"background pixels checked: {white}");
        Assert.True(outside > 1000, $"outside pixels checked: {outside}");
    }

    [Fact]
    public void Existing_link_and_note_annotations_survive_page_import()
    {
        var (sources, model) = Open(CreatePdf(withNote: true));
        using (sources)
        {
            // Without any managed annotations (page never taken over) and with them.
            using var untouched = PdfiumDocument.Open(Save(sources, model));
            Assert.Equal(1, untouched.InspectFileAnnotations(0).Count(a => a.Subtype == FpdfAnnotText));

            model.AddAnnotations(new[] { (model[0], (Annotation)Ink()) });
            using var edited = PdfiumDocument.Open(Save(sources, model));
            Assert.Equal(1, edited.InspectFileAnnotations(0).Count(a => a.Subtype == FpdfAnnotText));
            Assert.Equal(1, edited.InspectFileAnnotations(0).Count(a => a.Subtype == FpdfAnnotInk));
        }
    }

    private static void AssertRect(RectD expected, RectD actual, double tolerance)
    {
        Assert.Equal(expected.Left, actual.Left, tolerance);
        Assert.Equal(expected.Top, actual.Top, tolerance);
        Assert.Equal(expected.Right, actual.Right, tolerance);
        Assert.Equal(expected.Bottom, actual.Bottom, tolerance);
    }
}
