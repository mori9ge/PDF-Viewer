using System.IO;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// G5.3: forms through the complete save pass with real PDFium. Filled values (umlauts, ß, €, checkbox, radio, combo,
/// list) survive saving and reloading with a fresh document and have appearances; reordering, deleting and rotating
/// pages keep values and text boxes in place or flatten the form as decision 43 says; saving twice writes no
/// duplicates; XFA files and files without fields save without errors.
/// </summary>
public class FormSaveTests
{
    private const int FpdfAnnotFreeText = 3;
    private const int FpdfAnnotWidget = 20;

    private sealed class Doc : IDisposable
    {
        public Doc(byte[] pdf, params byte[][] more)
        {
            Sources = new PdfiumSources();
            var main = Sources.Add(PdfiumDocument.Open(pdf), "form.pdf", null);
            Model = new PageListModel { AnnotationSource = Sources };
            Model.Reset(Sources.PagesOf(main.Id));
            SourceId = main.Id;
            Models[main.Id] = main.Document.ReadFormModel(main.Id, CancellationToken.None);
            foreach (var extra in more)
            {
                var s = Sources.Add(PdfiumDocument.Open(extra), "extra.pdf", null);
                Models[s.Id] = s.Document.ReadFormModel(s.Id, CancellationToken.None);
                Extra.Add(s.Id);
            }
        }

        public PdfiumSources Sources { get; }

        public PageListModel Model { get; }

        public int SourceId { get; }

        public List<int> Extra { get; } = new();

        public Dictionary<int, FormModel> Models { get; } = new();

        public FormModel Form => Models[SourceId];

        public void Set(string name, FormValue value) => Assert.True(Model.SetFormValue(SourceId, name, value));

        public (byte[] Bytes, FormSavePlan Plan) Save(bool flatten = false)
        {
            var store = Model.Annotations;
            var options = new AssembleOptions(p => Model.GetManagedAnnotations(store, p), Model.FormValues, id => Models.GetValueOrDefault(id), flatten);
            using var ms = new MemoryStream();
            var plan = new PdfiumAssembler(Sources).Assemble(Model.Pages, options, ms, null, CancellationToken.None);
            return (ms.ToArray(), plan);
        }

        public void Dispose() => Sources.Dispose();
    }

    private static void FillAll(Doc doc)
    {
        doc.Set("name", FormValue.OfText("Grüße ß € Müller"));
        doc.Set("notes", FormValue.OfText("Erste Zeile\nZweite Zeile äöü"));
        doc.Set("zip", FormValue.OfText("12345"));
        doc.Set("agree", FormValue.OfChecked(0));
        doc.Set("color", FormValue.OfChecked(2));
        doc.Set("country", FormValue.OfText("Österreich"));
        doc.Set("city", FormValue.OfText("Köln"));
        doc.Set("langs", FormValue.OfSelection(new[] { 0, 2 }));
        doc.Set("rotated", FormValue.OfText("Gedreht ß"));
    }

    private static FormModel Reload(byte[] bytes, out PdfiumDocument document)
    {
        document = PdfiumDocument.Open(bytes);
        return document.ReadFormModel(1, CancellationToken.None);
    }

    private static int DarkIn(PdfiumDocument doc, int page, RectD rect)
    {
        var size = doc.GetPageSize(page);
        using var buffer = doc.RenderTile(page, 0, new RectD(0, 0, size.Width, size.Height), (int)size.Width, (int)size.Height, new FormRenderState(1, FormFieldValueStore.Empty, false), CancellationToken.None);
        var inner = rect.Inflate(-2, -2);
        return FormDisplayTests.Dark(buffer, (x, y) => inner.Contains(new PointD(x + 0.5, y + 0.5)));
    }

    private static int Widgets(PdfiumDocument doc, int page) => doc.InspectFileAnnotations(page).Count(a => a.Subtype == FpdfAnnotWidget);

    /// <summary>G5.3 (1): fill, save, reload with a fresh PDFium document: values, states and visible appearances.</summary>
    [Fact]
    public void Filled_form_stays_fillable_with_values_and_appearances()
    {
        byte[] bytes;
        RectD nameRect;
        using (var doc = new Doc(FormPdf.CreateForm()))
        {
            FillAll(doc);
            nameRect = doc.Form.Find("name")!.Widgets[0].Rect;
            var (saved, plan) = doc.Save();
            Assert.Equal(FormSaveMode.Preserve, plan.Mode);
            bytes = saved;
        }

        var model = Reload(bytes, out var reloaded);
        using (reloaded)
        {
            Assert.Equal(FormKind.AcroForm, model.Kind);
            Assert.Equal(15, model.Fields.Count);
            Assert.Equal("Grüße ß € Müller", model.Find("name")!.FileValue.Text);
            Assert.Equal("Erste Zeile\rZweite Zeile äöü".Replace("\r", "\n", StringComparison.Ordinal), model.Find("notes")!.FileValue.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'));
            Assert.Equal("12345", model.Find("zip")!.FileValue.Text);
            Assert.Equal(0, model.Find("agree")!.FileValue.CheckedControl);
            Assert.Equal(2, model.Find("color")!.FileValue.CheckedControl);
            Assert.Equal(-1, model.Find("size")!.FileValue.CheckedControl);
            Assert.Equal("Österreich", model.Find("country")!.FileValue.Text);
            Assert.Equal("Köln", model.Find("city")!.FileValue.Text);
            Assert.Equal(new[] { 0, 2 }, model.Find("langs")!.FileValue.Selected);
            Assert.Equal("Gedreht ß", model.Find("rotated")!.FileValue.Text);
            Assert.Equal("fest", model.Find("fixed")!.FileValue.Text);

            // The appearance is in the file: the field shows dark text pixels.
            Assert.True(DarkIn(reloaded, 0, nameRect) > 40);
        }

        // Without the form environment (a viewer that only draws appearances) the value is visible as well.
        using var plain = PdfiumDocument.Open(bytes);
        Assert.Contains(plain.InspectFileAnnotations(0), a => a.Subtype == FpdfAnnotWidget && a.Appearance.Contains("Tj", StringComparison.Ordinal));
    }

    /// <summary>G5.3 (3): reorder, delete a page with fields, rotate: the form is flattened (documented rule), values and the text box stay in place.</summary>
    [Fact]
    public void Deleting_a_page_with_fields_flattens_and_keeps_everything_in_place()
    {
        using var doc = new Doc(FormPdf.CreateForm(), FormPdf.CreateWithoutFields());
        FillAll(doc);
        var nameRect = doc.Form.Find("name")!.Widgets[0].Rect;
        var box = new TextBoxAnnotation(AnnotationIds.Next(), new AnnotationColor(0xE5, 0x39, 0x35), new RectD(300, 500, 200, 40), "Notiz ä", 18);
        doc.Model.AddAnnotations(new[] { (doc.Model[0], (Annotation)box) });
        doc.Model.Insert(new[] { new PageRef(doc.Extra[0], 0) }, 0); // [extra, form p1, form p2]
        Assert.True(doc.Model.Delete(new[] { 2 }));                   // the rotated page with a field goes
        Assert.True(doc.Model.Move(new[] { 1 }, 0));                   // [form p1, extra]
        Assert.True(doc.Model.Rotate(new[] { 1 }, 90));                // the inserted page turns

        var (bytes, plan) = doc.Save();
        Assert.Equal(FormSaveMode.Flatten, plan.Mode);
        Assert.True(plan.IsAutomatic);

        using var saved = PdfiumDocument.Open(bytes);
        Assert.Equal(2, saved.PageCount);
        Assert.Equal(FormKind.None, saved.FormKind);
        Assert.Equal(0, Widgets(saved, 0));
        Assert.Equal(90, saved.GetPageRotation(1));
        Assert.Single(saved.InspectFileAnnotations(0), a => a.Subtype == FpdfAnnotFreeText);

        // Burned in: the value is page content now (dark pixels, also as extractable form XObject text).
        Assert.True(DarkIn(saved, 0, nameRect) > 40);
        var read = Assert.Single(saved.GetImportedAnnotations(0).Items.OfType<TextBoxAnnotation>());
        Assert.Equal(box.Rect.X, read.Rect.X, 1);
        Assert.Equal(box.Rect.Y, read.Rect.Y, 1);
        Assert.Equal("Notiz ä", read.Text);
    }

    /// <summary>G5.3 (3): reorder with another document, rotate a form page: the form stays fillable and values stay with their fields.</summary>
    [Fact]
    public void Reordering_and_rotating_keep_the_form_fillable()
    {
        using var doc = new Doc(FormPdf.CreateTwoPages(), FormPdf.CreateWithoutFields());
        doc.Set("p1a", FormValue.OfText("eins"));
        doc.Set("p2b", FormValue.OfText("vier €"));
        doc.Model.Insert(new[] { new PageRef(doc.Extra[0], 0) }, 1); // [p1, extra, p2]
        Assert.True(doc.Model.Move(new[] { 2 }, 0));                   // [p2, p1, extra]
        Assert.True(doc.Model.Rotate(new[] { 0 }, 90));
        var box = new TextBoxAnnotation(AnnotationIds.Next(), new AnnotationColor(0, 0, 0), new RectD(100, 600, 150, 40), "Auf Seite 2", 12, Rotation: 270);
        doc.Model.AddAnnotations(new[] { (doc.Model[0], (Annotation)box) });

        var (bytes, plan) = doc.Save();
        Assert.Equal(FormSaveMode.Preserve, plan.Mode);
        var model = Reload(bytes, out var saved);
        using (saved)
        {
            Assert.Equal(3, saved.PageCount);
            Assert.Equal(90, saved.GetPageRotation(0));
            Assert.Equal(FormKind.AcroForm, model.Kind);
            Assert.Equal("eins", model.Find("p1a")!.FileValue.Text);
            Assert.Equal("vier €", model.Find("p2b")!.FileValue.Text);
            Assert.Equal(0, model.Find("p2b")!.Widgets[0].PageIndex); // page 2 of the form is first now
            Assert.Equal(1, model.Find("p1a")!.Widgets[0].PageIndex);
            Assert.Equal(0, Widgets(saved, 2));
            var read = Assert.Single(saved.GetImportedAnnotations(0).Items.OfType<TextBoxAnnotation>());
            Assert.Equal("Auf Seite 2", read.Text);
            Assert.Equal(0, read.Rotation); // drawn upright on the rotated page: upright in its new page coordinates
        }
    }

    /// <summary>G5.3 (4): saving twice (and the saved file as the new source) writes no duplicate fields, widgets or annotations.</summary>
    [Fact]
    public void Saving_twice_writes_no_duplicates()
    {
        byte[] bytes;
        using (var doc = new Doc(FormPdf.CreateForm()))
        {
            FillAll(doc);
            doc.Model.AddAnnotations(new[] { (doc.Model[0], (Annotation)new TextBoxAnnotation(AnnotationIds.Next(), default, new RectD(300, 600, 150, 30), "Box", 12)) });
            bytes = doc.Save().Bytes;
        }

        for (var round = 0; round < 2; round++)
        {
            using var doc = new Doc(bytes);
            doc.Set("code", FormValue.OfText(round == 0 ? "AB" : "ABCD"));
            var (next, plan) = doc.Save();
            Assert.Equal(FormSaveMode.Preserve, plan.Mode);
            bytes = next;
        }

        var model = Reload(bytes, out var final);
        using (final)
        {
            Assert.Equal(15, model.Fields.Count);
            using var original = PdfiumDocument.Open(FormPdf.CreateForm());
            Assert.Equal(original.ReadFormModel(1, CancellationToken.None).Fields.Sum(f => f.Widgets.Count), model.Fields.Sum(f => f.Widgets.Count));
            Assert.Equal("ABCD", model.Find("code")!.FileValue.Text);
            Assert.Equal("Grüße ß € Müller", model.Find("name")!.FileValue.Text);
            // Reading the fields loaded the page, so the text box was taken over: one box, nothing left in the file copy.
            Assert.Single(final.GetImportedAnnotations(0).Items.OfType<TextBoxAnnotation>());
            Assert.DoesNotContain(final.InspectFileAnnotations(0), a => a.Subtype == FpdfAnnotFreeText);
        }
    }

    /// <summary>The setting flattens the whole form even when it could stay fillable.</summary>
    [Fact]
    public void Flatten_setting_burns_in_the_values()
    {
        using var doc = new Doc(FormPdf.CreateForm());
        doc.Set("name", FormValue.OfText("Eingebrannt"));
        var rect = doc.Form.Find("name")!.Widgets[0].Rect;
        var (bytes, plan) = doc.Save(flatten: true);
        Assert.Equal(FormSaveMode.Flatten, plan.Mode);
        Assert.False(plan.IsAutomatic);
        using var saved = PdfiumDocument.Open(bytes);
        Assert.Equal(FormKind.None, saved.FormKind);
        Assert.Equal(0, Widgets(saved, 0) + Widgets(saved, 1));
        Assert.True(DarkIn(saved, 0, rect) > 40);
        var text = saved.GetPageText(0, CancellationToken.None).Text;
        Assert.Contains("Formular", text, StringComparison.Ordinal); // the page text is still text
    }

    /// <summary>G5.3 (5): an XFA form and a file without fields save without errors.</summary>
    [Fact]
    public void Xfa_and_files_without_fields_save()
    {
        using (var xfa = new Doc(FormPdf.CreateXfa()))
        {
            Assert.False(xfa.Form.IsEditable);
            var (bytes, _) = xfa.Save();
            using var saved = PdfiumDocument.Open(bytes);
            Assert.Equal(1, saved.PageCount);
        }

        using var plain = new Doc(FormPdf.CreateWithoutFields());
        var (plainBytes, plainPlan) = plain.Save(flatten: true);
        Assert.Equal(FormSaveMode.None, plainPlan.Mode);
        using var reopened = PdfiumDocument.Open(plainBytes);
        Assert.Equal(FormKind.None, reopened.FormKind);
    }
}
