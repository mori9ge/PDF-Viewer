using System.Globalization;
using System.IO;
using System.Text;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// G4/G5: text boxes saved as FreeText with a path appearance (visible without this viewer), read back editable, on
/// rotated pages, without duplicates on repeated saves; FreeText with rich text stays untouched.
/// </summary>
public class TextBoxSaveTests
{
    private const int FpdfAnnotFreeText = 3;
    private static readonly AnnotationColor Red = new(0xE5, 0x39, 0x35);

    private static byte[] CreatePdf(int ownRotation = 0)
    {
        using var builder = new PdfiumPdfBuilder();
        var page = builder.AddPage(595, 842);
        builder.AddText(page, "Seite mit Textfeld", 14, 50, 780);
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

    private static byte[] Save(PdfiumSources sources, PageListModel model)
    {
        var store = model.Annotations;
        using var ms = new MemoryStream();
        new PdfiumAssembler(sources).Assemble(model.Pages, p => model.GetManagedAnnotations(store, p), ms, null, CancellationToken.None);
        return ms.ToArray();
    }

    /// <summary>
    /// Clearly red pixels (BGRA) in a region of page 1 as plain PDFium renders the file, like another viewer would: no
    /// take-over of annotations (a <see cref="PdfiumDocument"/> draws text boxes itself and removes them from its copy).
    /// </summary>
    private static unsafe int RedPixels(byte[] pdf, RectD region)
    {
        lock (PdfiumLibrary.Sync)
        {
            PdfiumLibrary.EnsureInitialized();
            fixed (byte* data = pdf)
            {
                var doc = PDFiumCore.fpdfview.FPDF_LoadMemDocument64((IntPtr)data, (ulong)pdf.Length, null);
                var page = PDFiumCore.fpdfview.FPDF_LoadPage(doc, 0);
                try
                {
                    var w = (int)Math.Round(PDFiumCore.fpdfview.FPDF_GetPageWidthF(page) * 2);
                    var h = (int)Math.Round(PDFiumCore.fpdfview.FPDF_GetPageHeightF(page) * 2);
                    var pixels = new byte[w * h * 4];
                    fixed (byte* p = pixels)
                    {
                        var bitmap = PDFiumCore.fpdfview.FPDFBitmapCreateEx(w, h, 4, (IntPtr)p, w * 4);
                        PDFiumCore.fpdfview.FPDFBitmapFillRect(bitmap, 0, 0, w, h, 0xFFFFFFFF);
                        PDFiumCore.fpdfview.FPDF_RenderPageBitmap(bitmap, page, 0, 0, w, h, 0, 0x01);
                        PDFiumCore.fpdfview.FPDFBitmapDestroy(bitmap);
                    }

                    var count = 0;
                    for (var y = Math.Max(0, (int)(region.Top * 2)); y < Math.Min(h, (int)(region.Bottom * 2)); y++)
                    {
                        for (var x = Math.Max(0, (int)(region.Left * 2)); x < Math.Min(w, (int)(region.Right * 2)); x++)
                        {
                            var i = ((y * w) + x) * 4;
                            count += pixels[i + 2] > 150 && pixels[i + 1] < 120 && pixels[i] < 120 ? 1 : 0;
                        }
                    }

                    return count;
                }
                finally
                {
                    PDFiumCore.fpdfview.FPDF_ClosePage(page);
                    PDFiumCore.fpdfview.FPDF_CloseDocument(doc);
                }
            }
        }
    }

    [Fact]
    public void Text_box_is_saved_as_free_text_and_read_back()
    {
        var (sources, model) = Open(CreatePdf());
        using (sources)
        {
            var page = model[0];
            var box = new TextBoxAnnotation(AnnotationIds.Next(), Red, new RectD(80, 120, 260, 90), "Grüße aus Köln: 5 € für Maß und Straße – genügend Text für einen Umbruch", 18,
                TextBoxFont.HelveticaBold, TextBoxAlignment.Center);
            Assert.True(model.AddAnnotations(new[] { (page, (Annotation)box) }));
            Assert.True(box.Layout.Lines.Count >= 3);

            var saved = Save(sources, model);
            using var doc = PdfiumDocument.Open(saved);

            // In the file: one FreeText with an appearance stream of paths (no text operators, no fonts needed).
            var raw = doc.InspectFileAnnotations(0);
            var ft = Assert.Single(raw, a => a.Subtype == FpdfAnnotFreeText);
            Assert.Contains(" c ", ft.Appearance, StringComparison.Ordinal);
            Assert.DoesNotContain("Tj", ft.Appearance, StringComparison.Ordinal);
            Assert.Contains("re W n", ft.Appearance, StringComparison.Ordinal); // clipped to the box

            // Rendered by PDFium from the file alone: red text inside the box, nothing outside.
            Assert.True(RedPixels(saved, box.Rect) > 500, "red text in the box");
            Assert.Equal(0, RedPixels(saved, new RectD(80, 300, 260, 200)));

            // Read back: same text, size, color, style, alignment, position.
            var read = Assert.Single(doc.GetImportedAnnotations(0).Items.OfType<TextBoxAnnotation>());
            Assert.Equal(box.Text, read.Text);
            Assert.Equal(18, read.FontSize);
            Assert.Equal(Red, read.Color);
            Assert.Equal(TextBoxFont.HelveticaBold, read.Font);
            Assert.Equal(TextBoxAlignment.Center, read.Alignment);
            Assert.Equal(0, read.Rotation);
            Assert.Equal(box.Rect.X, read.Rect.X, 1);
            Assert.Equal(box.Rect.Y, read.Rect.Y, 1);
            Assert.Equal(box.Rect.Width, read.Rect.Width, 1);
            Assert.Equal(box.Rect.Height, read.Rect.Height, 1);

            // Taken over: removed from the in-memory page (not rendered twice).
            Assert.DoesNotContain(doc.InspectFileAnnotations(0), a => a.Subtype == FpdfAnnotFreeText);
        }
    }

    /// <summary>Passages with their own size, weight, slant and color: drawn from the file, written as /RC for Acrobat, read back unchanged.</summary>
    [Fact]
    public void Passage_formats_are_saved_and_read_back()
    {
        var (sources, model) = Open(CreatePdf());
        using (sources)
        {
            var normal = new TextStyle(12, TextBoxFont.Helvetica, new AnnotationColor(0, 0, 0));
            var content = StyledText.Plain("Normal fett und kursiv\nGroß in Rot", normal)
                .ApplyStyle(7, 11, s => s.With(bold: true))
                .ApplyStyle(16, 22, s => s.With(italic: true))
                .ApplyStyle(23, 34, s => s.With(fontSize: 20, color: Red));
            var box = new TextBoxAnnotation(AnnotationIds.Next(), normal.Color, new RectD(80, 120, 300, 90), string.Empty, 12).WithContent(content);
            Assert.True(model.AddAnnotations(new[] { (model[0], (Annotation)box) }));

            var saved = Save(sources, model);
            var raw = Encoding.Latin1.GetString(saved);
            Assert.Contains("font-weight:bold", raw, StringComparison.Ordinal); // /RC rich text for Acrobat
            Assert.Contains("font-style:italic", raw, StringComparison.Ordinal);
            Assert.True(RedPixels(saved, box.Rect) > 300, "the red passage is drawn from the file alone");

            using var doc = PdfiumDocument.Open(saved);
            var ap = Assert.Single(doc.InspectFileAnnotations(0), a => a.Subtype == FpdfAnnotFreeText).Appearance;
            Assert.Contains("0 0 0 rg", ap, StringComparison.Ordinal);
            Assert.Contains("0.898 0.224 0.208 rg", ap, StringComparison.Ordinal);

            var read = Assert.Single(doc.GetImportedAnnotations(0).Items.OfType<TextBoxAnnotation>());
            Assert.Equal(content, read.Content);
            Assert.Equal(TextBoxFont.HelveticaBold, read.Content.StyleAt(8).Font);
            Assert.Equal(20, read.Content.StyleAt(25).FontSize);
        }
    }

    [Theory]
    [InlineData(0, 90)]
    [InlineData(90, 0)]
    [InlineData(90, 270)]
    [InlineData(180, 90)]
    public void Rotated_text_boxes_keep_their_place_and_direction(int ownRotation, int userRotation)
    {
        var (sources, model) = Open(CreatePdf(ownRotation));
        using (sources)
        {
            // Drawn on the page as displayed with the user rotation: upright on screen.
            model.Rotate(new[] { 0 }, userRotation);
            var page = model[0];
            var size = sources.GetPageSize(AnnotationStore.Key(page));
            var rect = new RectD(size.Width * 0.2, size.Height * 0.2, Math.Min(150, size.Width * 0.5), Math.Min(150, size.Height * 0.5));
            var box = new TextBoxAnnotation(AnnotationIds.Next(), Red, rect, "Drehung ÄÖÜ", 16, Rotation: PageRef.NormalizeRotation(-userRotation));
            Assert.True(model.AddAnnotations(new[] { (page, (Annotation)box) }));

            var saved = Save(sources, model);
            using var doc = PdfiumDocument.Open(saved);
            var read = Assert.Single(doc.GetImportedAnnotations(0).Items.OfType<TextBoxAnnotation>());

            // The saved page has /Rotate = own + user rotation; its page coordinates are those of the display.
            var display = new Core.Layout.PageTransform(new RectD(0, 0, size.Width, size.Height), userRotation, 1, default);
            var expected = display.ToView(rect);
            Assert.Equal(expected.X, read.Rect.X, 1);
            Assert.Equal(expected.Y, read.Rect.Y, 1);
            Assert.Equal(expected.Width, read.Rect.Width, 1);
            Assert.Equal(expected.Height, read.Rect.Height, 1);
            Assert.Equal(0, read.Rotation); // upright as it was drawn
            Assert.Equal(box.Text, read.Text);
            Assert.True(RedPixels(saved, read.Rect) > 200);
        }
    }

    [Fact]
    public void Saving_again_writes_no_duplicates_and_keeps_text_boxes_editable()
    {
        var (sources, model) = Open(CreatePdf());
        using (sources)
        {
            var box = new TextBoxAnnotation(AnnotationIds.Next(), Red, new RectD(80, 120, 200, 60), "Einmal", 12);
            model.AddAnnotations(new[] { (model[0], (Annotation)box) });
            var bytes = Save(sources, model);
            for (var round = 0; round < 3; round++)
            {
                var (s2, m2) = Open(bytes);
                using (s2)
                {
                    var read = Assert.Single(s2.GetImported(m2[0]).Items.OfType<TextBoxAnnotation>());
                    Assert.Equal(round <= 1 ? "Einmal" : "Geändert", read.Text);
                    if (round == 1)
                    {
                        Assert.True(m2.ReplaceAnnotation(m2[0], read.WithText("Geändert"), "Text geändert"));
                    }

                    bytes = Save(s2, m2);
                }
            }

            using var final = PdfiumDocument.Open(bytes);
            Assert.Single(final.InspectFileAnnotations(0), a => a.Subtype == FpdfAnnotFreeText);
            Assert.Equal("Geändert", Assert.Single(final.GetImportedAnnotations(0).Items.OfType<TextBoxAnnotation>()).Text);
        }
    }

    /// <summary>FreeText with rich text (/RC) or unsupported characters is not taken over: it stays in the file unchanged.</summary>
    [Fact]
    public void Unsupported_free_text_is_kept_unchanged()
    {
        var pdf = RawFreeTextPdf();
        var (sources, model) = Open(pdf);
        using (sources)
        {
            var imported = sources.GetImported(model[0]);
            Assert.Empty(imported.Items.OfType<TextBoxAnnotation>());
            Assert.Equal(2, ((PdfiumDocument)sources.Get(model[0].SourceId).Document).InspectFileAnnotations(0).Count(a => a.Subtype == FpdfAnnotFreeText));

            // Editing the page (a text box of our own) keeps both foreign FreeTexts.
            model.AddAnnotations(new[] { (model[0], (Annotation)new TextBoxAnnotation(AnnotationIds.Next(), Red, new RectD(50, 400, 200, 40), "Eigenes", 12)) });
            using var saved = PdfiumDocument.Open(Save(sources, model));
            Assert.Equal(3, saved.InspectFileAnnotations(0).Count(a => a.Subtype == FpdfAnnotFreeText));
            Assert.Single(saved.GetImportedAnnotations(0).Items.OfType<TextBoxAnnotation>());
        }
    }

    /// <summary>A page with two FreeText annotations other viewers wrote: one with rich text, one with Cyrillic text.</summary>
    private static byte[] RawFreeTextPdf()
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Annots [4 0 R 5 0 R] >>",
            "<< /Type /Annot /Subtype /FreeText /Rect [50 700 300 740] /Contents (Rich) /DA (/Helv 12 Tf 0 g) /RC (<body><p>Rich</p></body>) >>",
            "<< /Type /Annot /Subtype /FreeText /Rect [50 600 300 640] /Contents <FEFF041F04400438> /DA (/Helv 12 Tf 0 g) >>",
        };
        var sb = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(sb.Length);
            sb.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = sb.Length;
        sb.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets)
        {
            sb.Append(o.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        }

        sb.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }
}
