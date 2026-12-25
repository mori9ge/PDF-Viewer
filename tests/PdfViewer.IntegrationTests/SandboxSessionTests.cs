using System.IO;
using PdfViewer.App.Documents;
using PdfViewer.App.Tabs;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Limits;
using PdfViewer.Core.Links;
using PdfViewer.Core.Rendering;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// A document opened like the app opens it (its file is parsed in the PDF worker, decision 167) next to the same document read by
/// PDFium in this process: the same edits give the same pixels, texts and saved files.
/// </summary>
[Collection(SandboxTestGroup.Name)]
public sealed class SandboxSessionTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("PdfViewer-sandbox-session-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Write(string name, byte[] data)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, data);
        return path;
    }

    private static DocumentSession OpenInSandbox(string path, string? password = null)
    {
        var (session, error) = SessionFactory.Create(path, password, TestConsent.NoQuestions());
        Assert.Null(error);
        Assert.IsType<SandboxedDocument>(session!.FileDocument);
        return session;
    }

    private static DocumentSession OpenDirectly(string path, string? password = null)
    {
        var sources = new PdfiumSources();
        return new DocumentSession(sources, sources.Add(PdfiumDocument.Open(path, password), Path.GetFileName(path), path));
    }

    /// <summary>Every page as the view shows it and as the printer sees it.</summary>
    private static List<byte[]> Show(DocumentSession session)
    {
        var result = new List<byte[]>();
        foreach (var page in session.Model.Pages)
        {
            session.Sources.GetPageText(page, CancellationToken.None); // loads the page, as the view does: annotations are taken over
            var size = session.Sources.GetPageSize(page);
            var forms = new FormRenderState(page.SourceId, session.Model.FormValues, HighlightFields: true);
            using var tile = session.Sources.RenderTile(page, new RectD(0, 0, size.Width, size.Height), 400, (int)(400 * size.Height / size.Width), forms, CancellationToken.None);
            result.Add(SandboxedDocumentTests.Pixels(tile));
            using var preview = session.RenderPrintPreview(page, 300, (int)(300 * size.Height / size.Width), annotations: true, CancellationToken.None);
            result.Add(SandboxedDocumentTests.Pixels(preview));
        }

        return result;
    }

    private static void AssertSame(DocumentSession direct, DocumentSession sandboxed) => Assert.Equal(Show(direct), Show(sandboxed));

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Edited_form_values_undo_and_redo_look_the_same()
    {
        var path = Write("form.pdf", FormPdf.CreateForm());
        using var direct = OpenDirectly(path);
        using var sandboxed = OpenInSandbox(path);
        await Task.WhenAll(direct.WhenFormModelsLoadedAsync(), sandboxed.WhenFormModelsLoadedAsync());
        var original = Show(sandboxed);
        AssertSame(direct, sandboxed);

        var edits = new (string Name, FormValue Value)[]
        {
            ("name", FormValue.OfText("Größe & Übung")), ("agree", FormValue.OfChecked(0)), ("color", FormValue.OfChecked(1)), ("country", FormValue.OfText("Schweiz")),
            ("langs", FormValue.OfSelection(new[] { 0, 2 })), ("notes", FormValue.OfText("Zeile 1\nZeile 2")), ("name", FormValue.OfText("anders")),
        };
        foreach (var (name, value) in edits)
        {
            foreach (var session in new[] { direct, sandboxed })
            {
                Assert.True(session.Model.SetFormValue(session.SourceIds[0], name, value), name);
            }

            AssertSame(direct, sandboxed);
        }

        Assert.NotEqual(original, Show(sandboxed));
        for (var i = 0; i < edits.Length; i++)
        {
            Assert.True(direct.Model.Undo() && sandboxed.Model.Undo());
            AssertSame(direct, sandboxed);
        }

        Assert.True(sandboxed.Model.Redo() && direct.Model.Redo());
        AssertSame(direct, sandboxed);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Rotated_reordered_and_inserted_pages_look_the_same_and_save_the_same()
    {
        var path = Write("haupt.pdf", PdfiumSourcesTests.CreateTextPdf("Haupt", pages: 4));
        var other = Write("form.pdf", FormPdf.CreateTwoPages());
        var image = Write("bild.png", OversizedFiles.Png(40, 30));
        using var direct = OpenDirectly(path);
        using var sandboxed = OpenInSandbox(path);
        var native = PdfiumDocument.NativeDocumentCount;
        foreach (var session in new[] { direct, sandboxed })
        {
            var loaded = SourceLoader.Load(new[] { other, image }, _ => TestConsent.NoQuestions());
            Assert.Empty(loaded.Errors);
            Assert.IsType<SandboxedDocument>(loaded.Loaded[0].Document); // a file of the user
            Assert.IsType<PdfiumDocument>(loaded.Loaded[1].Document); // pixels of the app itself (listed exception)
            var pages = loaded.Loaded.SelectMany(l => session.Sources.PagesOf(session.Sources.Add(l.Document, l.Name, l.Path).Id)).ToList();
            session.Model.Insert(pages, 2);
            session.Model.Rotate(new[] { 0, 3 }, 90);
            session.Model.Move(new[] { 5 }, 0);
            await session.WhenFormModelsLoadedAsync();
        }

        Assert.Equal(native + 2, PdfiumDocument.NativeDocumentCount); // the two images
        AssertSame(direct, sandboxed);

        // Saving still writes in this process (part 2), but leaves nothing open there.
        var (a, b) = (Path.Combine(_folder, "a.pdf"), Path.Combine(_folder, "b.pdf"));
        await DocumentSaver.SaveAsync(sandboxed, b, false, null, CancellationToken.None);
        await DocumentSaver.SaveAsync(direct, a, false, null, CancellationToken.None);
        Assert.IsType<SandboxedDocument>(sandboxed.FileDocument);
        await WaitAsync(() => PdfiumDocument.NativeDocumentCount <= native - 1);
        AssertSame(direct, sandboxed);
        using var readA = PdfiumDocument.Open(a);
        using var readB = PdfiumDocument.Open(b);
        Assert.Equal(7, readB.PageCount);
        for (var i = 0; i < 7; i++)
        {
            Assert.Equal(readA.GetPageText(i, CancellationToken.None).Text, readB.GetPageText(i, CancellationToken.None).Text);
            SandboxedDocumentTests.AssertTile(readA, readB, i, 0, null);
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Annotations_of_the_file_are_taken_over_the_same_way()
    {
        // A file with a highlight, a stroke and a text box, written by this app.
        var plain = Write("text.pdf", PdfiumSourcesTests.CreateTextPdf("Notizen", pages: 2));
        var annotated = Path.Combine(_folder, "notizen.pdf");
        using (var session = OpenDirectly(plain))
        {
            var page = session.Model.Pages[1];
            session.Model.AddAnnotations(new (PageRef, Annotation)[]
            {
                (page, new HighlightAnnotation(AnnotationIds.Next(), AnnotationPalette.DefaultHighlight, new[] { Quad.FromRect(new RectD(60, 60, 200, 20)) })),
                (page, new InkAnnotation(AnnotationIds.Next(), AnnotationPalette.DefaultPen, 3, new IReadOnlyList<PointD>[] { new[] { new PointD(100, 200), new PointD(150, 260), new PointD(220, 210) } })),
                (page, new TextBoxAnnotation(AnnotationIds.Next(), new AnnotationColor(200, 0, 0), new RectD(100, 300, 180, 40), "Grüße", 14)),
            });
            await DocumentSaver.SaveAsync(session, annotated, false, null, CancellationToken.None);
        }

        using var direct = OpenDirectly(annotated);
        using var sandboxed = OpenInSandbox(annotated);
        var imported = new List<PageRef>();
        sandboxed.AnnotationsImported += p =>
        {
            lock (imported)
            {
                imported.Add(p);
            }
        };
        AssertSame(direct, sandboxed);
        Assert.Equal(sandboxed.Model.Pages[1], Assert.Single(imported));
        var (a, b) = (direct.Model.GetAnnotations(direct.Model.Pages[1]).Items, sandboxed.Model.GetAnnotations(sandboxed.Model.Pages[1]).Items);
        Assert.Equal(new[] { typeof(HighlightAnnotation), typeof(InkAnnotation), typeof(TextBoxAnnotation) }, b.Select(x => x.GetType()));
        Assert.Equal(((HighlightAnnotation)a[0]).Quads, ((HighlightAnnotation)b[0]).Quads);
        Assert.Equal(((InkAnnotation)a[1]).Strokes.Select(s => s.Count), ((InkAnnotation)b[1]).Strokes.Select(s => s.Count));
        Assert.Equal((TextBoxAnnotation)a[2] with { Id = 0 }, (TextBoxAnnotation)b[2] with { Id = 0 });
        Assert.Same(PageAnnotations.Empty, sandboxed.Model.GetManagedAnnotations(sandboxed.Model.Annotations, sandboxed.Model.Pages[0])); // loaded, but without any
    }

    [RequiresTheory(TestRequirement.Sandbox)]
    [InlineData(PasswordOpenTests.Method.Rc4Bits40)]
    [InlineData(PasswordOpenTests.Method.Rc4Bits128)]
    [InlineData(PasswordOpenTests.Method.Aes128)]
    [InlineData(PasswordOpenTests.Method.Aes256)]
    public void Protected_files_open_with_the_right_password_only(PasswordOpenTests.Method method)
    {
        var path = Write("geheim.pdf", PasswordOpenTests.Encrypt(PdfiumSourcesTests.CreateTextPdf("Geheim"), method, "nutzer", "besitzer"));
        Assert.Equal(PdfOpenError.PasswordRequired, SandboxedDocument.TryOpen(path).Error!.Error);
        Assert.Equal(PdfOpenError.WrongPassword, SandboxedDocument.TryOpen(path, "falsch").Error!.Error);

        using var direct = OpenDirectly(path, "nutzer");
        using var sandboxed = OpenInSandbox(path, "nutzer");
        AssertSame(direct, sandboxed);
        Assert.Equal(direct.Protection, sandboxed.Protection);
        Assert.Equal("nutzer", sandboxed.ProtectionPassword);
        Assert.False(sandboxed.FileDocument!.VerifyOwnerPassword("nutzer"));
        Assert.True(sandboxed.FileDocument.VerifyOwnerPassword("besitzer"));
        using var owner = OpenInSandbox(path, "besitzer");
        Assert.True(owner.FileDocument!.HasOwnerRights);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void Damaged_empty_and_missing_files_give_the_same_errors()
    {
        foreach (var path in new[] { Write("leer.pdf", Array.Empty<byte>()), Write("kaputt.pdf", "%PDF-1.7 kaputt"u8.ToArray()), Path.Combine(_folder, "fehlt.pdf") })
        {
            var (direct, sandboxed) = (PdfiumDocument.TryOpen(path).Error!, SandboxedDocument.TryOpen(path).Error!);
            Assert.Equal((direct.Error, direct.Message), (sandboxed.Error, sandboxed.Message));
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void Limits_ask_before_the_pages_are_read()
    {
        var path = Path.Combine(_folder, "viele.pdf");
        OversizedFiles.WritePdfWithPages(path, (int)ResourceLimits.AskPageCount + 1);
        var (questions, workers) = (new List<string>(), SandboxedDocument.WorkerCount);
        var refused = SandboxedDocument.TryOpen(path, null, TestConsent.Recording(questions, answer: false));
        Assert.Equal(PdfOpenError.Declined, refused.Error!.Error);
        Assert.Contains("100.001 Seiten", Assert.Single(questions), StringComparison.Ordinal);
        Assert.Equal(workers, SandboxedDocument.WorkerCount); // its worker is gone

        using var opened = SandboxedDocument.Open(path, null, TestConsent.Recording(questions, answer: true));
        Assert.Equal(ResourceLimits.AskPageCount + 1, opened.PageCount);

        var huge = Write("riesig.pdf", OversizedFiles.PdfWithPageSize(ResourceLimits.MaxPageSide * 2, 100));
        Assert.Equal(PdfOpenError.TooLarge, SandboxedDocument.TryOpen(huge, null, TestConsent.NoQuestions()).Error!.Error);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Reading_a_document_never_opens_it_in_this_process()
    {
        var path = Write("form.pdf", FormPdf.CreateForm());
        var native = PdfiumDocument.NativeDocumentCount;
        using var session = OpenInSandbox(path);
        await session.WhenFormModelsLoadedAsync();
        Show(session);
        await session.GetOutlineAsync();
        Assert.Equal(PageLinks.Empty.Count, (await session.Links.GetAsync(session.Model.Pages[0])).Count);
        session.StartIndexing();
        await session.Indexer.WhenCompleteAsync().WaitAsync(TimeSpan.FromSeconds(60));
        Assert.True(session.SearchIndex.Contains(session.Model.Pages[0]));
        Assert.Equal(native, PdfiumDocument.NativeDocumentCount);
    }

    private static async Task WaitAsync(Func<bool> done)
    {
        for (var i = 0; i < 400 && !done(); i++)
        {
            await Task.Delay(25);
        }

        Assert.True(done());
    }
}
