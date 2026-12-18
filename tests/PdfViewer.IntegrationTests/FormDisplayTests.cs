using System.IO;
using PdfViewer.Core;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Rendering;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// G2: form fields read with real PDFium (model, kinds, coordinates), drawn into tiles with FPDF_FFLDraw (also with
/// an offset), values applied for rendering and taken back like an undo, XFA and documents without fields.
/// </summary>
public class FormDisplayTests
{
    internal static string FindSample(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "samples", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(name);
    }

    internal static int Dark(PixelBuffer buffer, Func<int, int, bool>? where = null)
    {
        var count = 0;
        for (var y = 0; y < buffer.Height; y++)
        {
            for (var x = 0; x < buffer.Width; x++)
            {
                var i = (y * buffer.Stride) + (x * 4);
                if ((where is null || where(x, y)) && buffer.Pixels[i] < 128 && buffer.Pixels[i + 1] < 128 && buffer.Pixels[i + 2] < 128)
                {
                    count++;
                }
            }
        }

        return count;
    }

    [Fact]
    public void Reads_all_field_types_of_the_test_form()
    {
        using var doc = PdfiumDocument.Open(FormPdf.CreateForm());
        Assert.Equal(FormKind.AcroForm, doc.FormKind);
        Assert.True(doc.HasForm);
        var model = doc.ReadFormModel(7, CancellationToken.None);
        Assert.Same(model, doc.FormModel);
        Assert.Equal(7, model.SourceId);
        Assert.Equal(15, model.Fields.Count);

        Assert.True(model.Find("zip")!.IsComb);
        Assert.Equal(5, model.Find("zip")!.MaxLength);
        Assert.Equal(4, model.Find("code")!.MaxLength);
        Assert.True(model.Find("notes")!.IsMultiline);
        Assert.True(model.Find("secret")!.IsPassword);
        Assert.False(model.Find("fixed")!.IsEditable);
        Assert.Equal("fest", model.Find("fixed")!.FileValue.Text);
        Assert.Equal(FormFieldType.CheckBox, model.Find("agree")!.Type);
        Assert.Equal("Ja", model.Find("agree")!.Widgets.Single().ExportValue);

        var color = model.Find("color")!;
        Assert.Equal(FormFieldType.RadioButton, color.Type);
        Assert.True(color.IsNoToggleToOff);
        Assert.Equal(new[] { "rot", "gruen", "blau" }, color.Widgets.Select(w => w.ExportValue));
        Assert.Equal(new[] { 0, 1, 2 }, color.Widgets.Select(w => w.ControlIndex));
        Assert.False(model.Find("size")!.IsNoToggleToOff);

        var country = model.Find("country")!;
        Assert.Equal(new[] { "Deutschland", "Österreich", "Schweiz" }, country.Options);
        Assert.Equal("Deutschland", country.FileValue.Text);
        Assert.False(country.IsEditableCombo);
        Assert.True(model.Find("city")!.IsEditableCombo);
        Assert.True(model.Find("langs")!.IsMultiSelect);
        Assert.Equal("Französisch", model.Find("langs")!.Options[2]);
        Assert.Equal(FormFieldType.Signature, model.Find("signature")!.Type);
        Assert.Equal(FormFieldType.PushButton, model.Find("ok")!.Type);
        Assert.False(model.Find("ok")!.IsEditable);

        // Tab order on page 1 is the annotation order; page 2 holds only the rotated field.
        Assert.Equal("name", model.WidgetsOn(0)[0].Field.Name);
        Assert.Equal("notes", model.WidgetsOn(0)[1].Field.Name);
        Assert.Equal("rotated", model.WidgetsOn(1).Single().Field.Name);
    }

    [Fact]
    public void Widget_rectangles_are_page_coordinates_also_on_rotated_pages()
    {
        using var doc = PdfiumDocument.Open(FormPdf.CreateForm());
        var model = doc.ReadFormModel(1, CancellationToken.None);

        // Page 1: user space [160 760 420 780] on a 842 pt high page -> top-left origin.
        var name = model.Find("name")!.Widgets.Single().Rect;
        Assert.Equal(160, name.X, 1);
        Assert.Equal(842 - 780, name.Y, 1);
        Assert.Equal(260, name.Width, 1);
        Assert.Equal(20, name.Height, 1);

        // Page 2 has /Rotate 90: the field is tall in user space and wide in page coordinates.
        var rotated = model.Find("rotated")!.Widgets.Single().Rect;
        Assert.Equal(new SizeD(842, 595), doc.GetPageSize(1));
        Assert.Equal(300, rotated.Width, 1);
        Assert.Equal(30, rotated.Height, 1);
    }

    [Fact]
    public void Tiles_draw_the_widgets_like_a_whole_page()
    {
        using var doc = PdfiumDocument.Open(FormPdf.CreateForm());
        var model = doc.ReadFormModel(1, CancellationToken.None);
        var fixedRect = model.Find("fixed")!.Widgets.Single().Rect;

        // Whole page at 100 %: the read-only value "fest" appears in its field.
        using var page = doc.RenderTile(0, 0, new RectD(0, 0, 595, 842), 595, 842, CancellationToken.None);
        var inField = Dark(page, (x, y) => fixedRect.Contains(new PointD(x + 0.5, y + 0.5)));
        Assert.True(inField > 20, $"dark pixels in the field: {inField}");

        // A tile with an offset shows exactly the same pixels.
        var tileRect = new RectD(128, 256, 256, 128);
        using var tile = doc.RenderTile(0, 0, tileRect, 256, 128, CancellationToken.None);
        var differences = 0;
        for (var y = 0; y < 128; y++)
        {
            for (var x = 0; x < 256; x++)
            {
                var a = (y * tile.Stride) + (x * 4);
                var b = ((y + 256) * page.Stride) + ((x + 128) * 4);
                differences += Math.Abs(tile.Pixels[a] - page.Pixels[b]) > 40 ? 1 : 0;
            }
        }

        Assert.True(differences < 40, $"{differences} differing pixels");
    }

    [Fact]
    public void Applied_values_are_drawn_and_taken_back()
    {
        using var doc = PdfiumDocument.Open(FormPdf.CreateForm());
        var model = doc.ReadFormModel(1, CancellationToken.None);
        var rect = model.Find("name")!.Widgets.Single().Rect;
        int DarkInName(FormFieldValueStore store)
        {
            using var page = doc.RenderTile(0, 0, new RectD(0, 0, 595, 842), 595, 842, new FormRenderState(1, store, false), CancellationToken.None);
            return Dark(page, (x, y) => rect.Inflate(-2, -2).Contains(new PointD(x + 0.5, y + 0.5)));
        }

        var empty = DarkInName(FormFieldValueStore.Empty);
        var filled = FormFieldValueStore.Empty.Set(1, "name", FormValue.OfText("Grüße ß € Müller"));
        Assert.True(DarkInName(filled) > empty + 40);
        Assert.Equal(empty, DarkInName(FormFieldValueStore.Empty)); // undo: the old snapshot is applied again
    }

    [Fact]
    public void Field_highlight_is_drawn_on_request()
    {
        using var doc = PdfiumDocument.Open(FormPdf.CreateForm());
        var model = doc.ReadFormModel(1, CancellationToken.None);
        var rect = model.Find("notes")!.Widgets.Single().Rect.Inflate(-3, -3);
        int BluePixels(bool highlight)
        {
            using var page = doc.RenderTile(0, 0, new RectD(0, 0, 595, 842), 595, 842, new FormRenderState(1, FormFieldValueStore.Empty, highlight), CancellationToken.None);
            var count = 0;
            for (var y = (int)rect.Top; y < (int)rect.Bottom; y++)
            {
                for (var x = (int)rect.Left; x < (int)rect.Right; x++)
                {
                    var i = (y * page.Stride) + (x * 4);
                    count += page.Pixels[i] > page.Pixels[i + 2] + 8 ? 1 : 0; // BGRA: more blue than red
                }
            }

            return count;
        }

        Assert.Equal(0, BluePixels(false));
        Assert.True(BluePixels(true) > 1000);
    }

    /// <summary>samples/form.pdf (New-SamplePdfs.ps1, not checked in) has the same fields as <see cref="FormPdf"/>.</summary>
    [SampleFact("form.pdf")]
    public void Sample_script_form_matches_the_test_form()
    {
        using var sample = PdfiumDocument.Open(FindSample("form.pdf"));
        using var test = PdfiumDocument.Open(FormPdf.CreateForm());
        var a = sample.ReadFormModel(1, CancellationToken.None);
        var b = test.ReadFormModel(1, CancellationToken.None);
        Assert.Equal(b.Fields.Select(f => (f.Name, f.Type, f.Flags, f.Widgets.Count, string.Join("|", f.Options))),
                     a.Fields.Select(f => (f.Name, f.Type, f.Flags, f.Widgets.Count, string.Join("|", f.Options))));
    }

    [Fact]
    public void Registration_form_of_the_sample_script_is_read()
    {
        // Same field structure as the form of an office program this test used before (decision 126).
        using var doc = PdfiumDocument.Open(SampleScript.Get(SampleScript.RegistrationForm));
        var model = doc.ReadFormModel(1, CancellationToken.None);
        Assert.Equal(FormKind.AcroForm, model.Kind);
        Assert.Equal(16, model.Fields.Count);
        Assert.Equal(18, model.Fields.Sum(f => f.Widgets.Count));
        Assert.Equal(3, model.Find("Essen")!.Widgets.Count);
        Assert.Equal(new[] { "1", "2", "3", "4", "5" }, model.Find("Anzahl Personen")!.Options);
        Assert.Equal(FormFieldType.Signature, model.Find("Unterschrift")!.Type);
    }

    [Fact]
    public void Xfa_and_documents_without_fields_do_not_crash()
    {
        using (var xfa = PdfiumDocument.Open(FormPdf.CreateXfa()))
        {
            Assert.Equal(FormKind.XfaFull, xfa.FormKind);
            var model = xfa.ReadFormModel(1, CancellationToken.None);
            Assert.False(model.IsEditable);
            using var tile = xfa.RenderTile(0, 0, new RectD(0, 0, 595, 842), 300, 425, new FormRenderState(1, FormFieldValueStore.Empty.Set(1, "xfa", FormValue.OfText("x")), true), CancellationToken.None);
            Assert.Equal(300, tile.Width);
        }

        using var plain = PdfiumDocument.Open(FormPdf.CreateWithoutFields());
        Assert.Equal(FormKind.None, plain.FormKind);
        Assert.False(plain.HasForm);
        Assert.False(plain.ReadFormModel(1, CancellationToken.None).HasFields);
        using var page = plain.RenderTile(0, 0, new RectD(0, 0, 595, 842), 300, 425, null, CancellationToken.None);
        Assert.True(Dark(page) > 0);
    }
}
