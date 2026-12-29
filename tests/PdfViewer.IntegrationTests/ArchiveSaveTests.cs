using System.IO;
using System.Text;
using PdfViewer.App.Documents;
using PdfViewer.App.Tabs;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Archive;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Links;
using PdfViewer.Core.Sandbox;
using PdfViewer.Core.Security;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// "Als PDF/A speichern" with real files and real workers (decisions 189–192): the file carries the mark, fonts and profile, nothing
/// forbidden, the same pages and text and the same look; the document stays as it was; whoever cancels or fails leaves nothing behind.
/// <c>samples/Verify-PdfA.ps1</c> lets veraPDF judge the same files.
/// </summary>
[Collection(SandboxTestGroup.Name)]
public sealed class ArchiveSaveTests : IDisposable
{
    /// <summary>Set by the script: the converted samples are written there and kept.</summary>
    private const string FolderVariable = "PDFVIEWER_PDFA_SAMPLES";

    private static readonly int[] First = { 0 };
    private readonly string _folder = Directory.CreateTempSubdirectory("PdfViewer-archive-").FullName;

    public void Dispose()
    {
        SandboxedAssembly.StartedForTests = null;
        Directory.Delete(_folder, recursive: true);
    }

    private string Target => Path.Combine(_folder, "ausgabe.pdf");

    private string Write(string name, byte[] data)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, data);
        return path;
    }

    private static async Task<DocumentSession> OpenAsync(string path, string? password = null)
    {
        var (session, error) = SessionFactory.Create(path, password, TestConsent.NoQuestions());
        Assert.Null(error);
        await session!.WhenFormModelsLoadedAsync();
        return session;
    }

    private static Task<ArchiveDraft> PrepareAsync(DocumentSession session, bool asPictures = false, OutputSecurity? security = null) =>
        ArchiveWriter.PrepareAsync(session, asPictures, security ?? OutputSecurity.NotProtected, null, CancellationToken.None);

    private static Task WriteAsync(ArchiveDraft draft, string target) => ArchiveWriter.WriteAsync(draft, target, null, CancellationToken.None);

    private static ArchiveIssue[] Issues(ArchiveDraft draft) => draft.Findings.Select(f => f.Issue).Order().ToArray();

    /// <summary>The mark, the profile and the fonts are there; encryption, scripts, fields and files are not.</summary>
    private static string AssertArchive(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Assert.Empty(ArchiveChecker.CheckFile(bytes, null, CancellationToken.None));
        var text = Encoding.Latin1.GetString(bytes);
        Assert.Contains("<pdfaid:part>2</pdfaid:part>", text, StringComparison.Ordinal);
        Assert.Contains("/GTS_PDFA1", text, StringComparison.Ordinal);
        Assert.Contains("/DestOutputProfile", text, StringComparison.Ordinal);
        foreach (var forbidden in new[] { "/Encrypt", "/JavaScript", "/JS", "/EmbeddedFile", "/AcroForm", "/Widget", "/Launch" })
        {
            Assert.DoesNotContain(forbidden, text, StringComparison.Ordinal);
        }

        return text;
    }

    private static string TextOf(PdfiumDocument document, int page) => string.Concat(document.GetPageText(page, CancellationToken.None).Text.Where(c => !char.IsWhiteSpace(c)));

    /// <summary>The same look: averages of small squares, because the edges of embedded letters are smoothed a little differently.</summary>
    private static void AssertSameLook(PdfiumDocument expected, PdfiumDocument actual, int page)
    {
        var size = expected.GetPageSize(page);
        Assert.Equal(size, actual.GetPageSize(page));
        var (width, height) = ((int)size.Width * 2 / 12 * 12, (int)size.Height * 2 / 12 * 12);
        byte[] Render(PdfiumDocument document)
        {
            var model = document.HasForm ? new FormRenderState(0, FormFieldValueStore.Empty, HighlightFields: false) : null;
            using var tile = document.RenderTile(page, 0, new RectD(0, 0, size.Width, size.Height), width, height, model, TileRenderMode.Display, CancellationToken.None);
            return SandboxedDocumentTests.Pixels(tile);
        }

        var (a, b) = (Render(expected), Render(actual));
        for (var y = 0; y < height; y += 12)
        {
            for (var x = 0; x < width; x += 12)
            {
                for (var c = 0; c < 3; c++)
                {
                    var difference = 0;
                    for (var i = 0; i < 144; i++)
                    {
                        var at = (4 * (((y + (i / 12)) * width) + x + (i % 12))) + c;
                        difference += a[at] - b[at];
                    }

                    Assert.True(Math.Abs(difference) / 144 <= 24, $"page {page + 1}, {x}/{y}: differs by {difference / 144}");
                }
            }
        }
    }

    // ---------------------------------------------------------------- the whole way

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task The_sample_with_everything_is_converted_with_unsaved_changes()
    {
        var path = Write("pdfa.pdf", File.ReadAllBytes(SampleScript.Get("pdfa.pdf")));
        var original = File.ReadAllBytes(path);
        using var session = await OpenAsync(path);
        using var saved = await OpenAsync(Write("gespeichert.pdf", original));
        foreach (var s in new[] { session, saved })
        {
            // A comment, a text box, a value and a turned page: nothing of it is in a file yet.
            var (first, second) = (s.Model.Pages[0], s.Model.Pages[1]);
            s.Sources.GetPageText(second, CancellationToken.None);
            s.Model.AddAnnotations(new (PageRef, Annotation)[]
            {
                (first, new HighlightAnnotation(AnnotationIds.Next(), AnnotationPalette.DefaultHighlight, new[] { Quad.FromRect(new RectD(72, 50, 200, 24)) }) { CommentContent = CommentContent.Plain("Kommentar äöü") }),
                (second, new TextBoxAnnotation(AnnotationIds.Next(), new AnnotationColor(0, 0, 0), new RectD(300, 400, 200, 40), "Textfeld mit € und ß", 12)),
            });
            s.Model.SetFormValue(second.SourceId, "name", FormValue.OfText("Neuer Wert"));
            s.Model.Rotate(First, 90);
        }

        var draft = await PrepareAsync(session);
        Assert.Equal(ArchiveVerdict.WithLosses, draft.Verdict);
        Assert.Equal(
            new[]
            {
                ArchiveIssue.FontsEmbedded, ArchiveIssue.CmykDefined, ArchiveIssue.AnnotationsPrinted, ArchiveIssue.AnnotationsWithoutLook, ArchiveIssue.PrintSettings, ArchiveIssue.Overprinting,
                ArchiveIssue.FormFields, ArchiveIssue.Attachments, ArchiveIssue.Scripts, ArchiveIssue.Actions,
            },
            Issues(draft));
        Assert.Equal("Helvetica, Symbol, Times-Italic", draft.Findings.Single(f => f.Issue == ArchiveIssue.FontsEmbedded).Detail);
        Assert.False(File.Exists(Target)); // nothing is written before the user has agreed
        await WriteAsync(draft, Target);

        var text = AssertArchive(Target);
        Assert.Contains("/FontFile2", text, StringComparison.Ordinal);
        Assert.Contains("/FontFile3", text, StringComparison.Ordinal);
        Assert.Contains("/DefaultCMYK", text, StringComparison.Ordinal);

        // The usual save with the same changes is what it has to look like.
        await DocumentSaver.SaveAsync(saved, saved.FilePath, flattenForms: false, null, CancellationToken.None);
        using (var expected = PdfiumDocument.Open(saved.FilePath))
        using (var actual = PdfiumDocument.Open(Target))
        {
            Assert.Equal(2, actual.PageCount);
            for (var i = 0; i < 2; i++)
            {
                AssertSameLook(expected, actual, i);
                Assert.Contains(TextOf(expected, i), TextOf(actual, i), StringComparison.Ordinal);
            }

            Assert.Contains("NeuerWert", TextOf(actual, 1), StringComparison.Ordinal); // the field is text of the page now
            Assert.False(actual.HasForm);
            Assert.Single(actual.ReadOutline(0, CancellationToken.None).Roots);
            Assert.Equal(new[] { PageLinkKind.Uri, PageLinkKind.Internal, PageLinkKind.Unsupported }, actual.GetPageLinks(1, CancellationToken.None).Select(l => l.Kind).Order());
            Assert.Equal("Kommentar äöü", Assert.Single(actual.GetImportedAnnotations(0).Items).Comment);
        }

        // The document is as before: file, unsaved changes and undo.
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.Equal((path, true, true), (session.FilePath, session.IsDirty, session.Model.CanUndo));
        Assert.Equal(3, Directory.GetFiles(_folder).Length); // no temporary file is left
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_font_nobody_has_leaves_only_pictures()
    {
        using var session = await OpenAsync(Write("gesperrt.pdf", File.ReadAllBytes(SampleScript.Get("pdfa-blocked.pdf"))));
        var draft = await PrepareAsync(session);
        Assert.Equal((ArchiveVerdict.OnlyAsPictures, 0), (draft.Verdict, draft.Data.Length));
        Assert.Equal(new ArchiveFinding(ArchiveIssue.FontNotEmbedded, 1, "Beispielschrift-Regular"), Assert.Single(draft.Findings));

        var pictures = await PrepareAsync(session, asPictures: true);
        Assert.Equal(ArchiveVerdict.Faithful, pictures.Verdict);
        await WriteAsync(pictures, Target);
        AssertArchive(Target);
        using var original = PdfiumDocument.Open(session.FilePath);
        using var actual = PdfiumDocument.Open(Target);
        AssertSameLook(original, actual, 0);
        Assert.Empty(TextOf(actual, 0));
    }

    /// <summary>Pages of a form, a picture and pages that are missing: what putting them together loses is named.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Pages_of_several_files_are_converted_and_the_user_is_told()
    {
        using var session = await OpenAsync(Write("links.pdf", LinkPdf.Create()));
        foreach (var file in new[] { Write("form.pdf", FormPdf.CreateForm()), Write("bild.png", OversizedFiles.Png(40, 30)) })
        {
            var document = Assert.Single(SourceLoader.Load(new[] { file }, _ => TestConsent.NoQuestions()).Loaded).Document;
            session.Model.Insert(session.Sources.PagesOf(session.Sources.Add(document, Path.GetFileName(file), file).Id), 1);
        }

        await session.WhenFormModelsLoadedAsync();
        var draft = await PrepareAsync(session);
        Assert.Contains(ArchiveIssue.Rearranged, Issues(draft));
        Assert.Contains(ArchiveIssue.FormFields, Issues(draft));
        await WriteAsync(draft, Target);
        AssertArchive(Target);
        using var actual = PdfiumDocument.Open(Target);
        Assert.Equal(session.PageCount, actual.PageCount);
    }

    // ---------------------------------------------------------------- protection

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_protected_document_is_written_unprotected_only_after_a_decision()
    {
        var path = Write("geheim.pdf", PasswordOpenTests.Encrypt(LinkPdf.Create(), PasswordOpenTests.Method.Aes256, "öffnen", "besitzer"));
        var original = File.ReadAllBytes(path);
        using var session = await OpenAsync(path, "besitzer");
        await Assert.ThrowsAsync<InvalidOperationException>(() => PrepareAsync(session));
        await Assert.ThrowsAsync<InvalidOperationException>(() => PrepareAsync(session, security: OutputSecurity.For(ProtectionVerdict.SaveProtected, "x")));

        var draft = await PrepareAsync(session, security: OutputSecurity.For(ProtectionPolicy.Decide(session.Protection, ProtectionOperation.Archive, OutputProtection.Unprotected)));
        await WriteAsync(draft, Target);
        AssertArchive(Target);
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.True(session.IsEncrypted);
    }

    // ---------------------------------------------------------------- nothing is left behind

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_file_that_fails_the_check_never_reaches_its_target()
    {
        var plain = PdfiumSourcesTests.CreateTextPdf("Kein PDF/A", pages: 2);
        var old = Write("ausgabe.pdf", new byte[] { 1, 2, 3 });
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => WriteAsync(new ArchiveDraft(plain, Array.Empty<ArchiveFinding>(), 2), old));
        Assert.Contains("erfüllt PDF/A-2b nicht", error.Message, StringComparison.Ordinal);
        Assert.Contains(ArchivePolicy.Describe(new ArchiveFinding(ArchiveIssue.Marking, 1)), error.Message, StringComparison.Ordinal);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(old));

        // Also with the wrong number of pages, and if it is no PDF at all.
        await Assert.ThrowsAsync<InvalidOperationException>(() => WriteAsync(new ArchiveDraft(plain, Array.Empty<ArchiveFinding>(), 3), Path.Combine(_folder, "neu.pdf")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => WriteAsync(new ArchiveDraft(new byte[100], Array.Empty<ArchiveFinding>(), 1), Path.Combine(_folder, "neu.pdf")));
        Assert.Equal(new[] { old }, Directory.GetFiles(_folder));
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Canceled_or_with_a_lost_worker_there_is_no_file()
    {
        using var session = await OpenAsync(Write("text.pdf", PdfiumSourcesTests.CreateTextPdf("Abbruch", pages: 3)));
        using var canceled = new CancellationTokenSource();
        SandboxedAssembly.StartedForTests = _ => canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ArchiveWriter.PrepareAsync(session, false, OutputSecurity.NotProtected, null, canceled.Token));

        SandboxedAssembly.StartedForTests = null;
        var draft = await PrepareAsync(session);
        using var later = new CancellationTokenSource();
        SandboxedAssembly.StartedForTests = _ => later.Cancel(); // while the finished file is being checked
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ArchiveWriter.WriteAsync(draft, Target, null, later.Token));

        SandboxedAssembly.StartedForTests = worker => worker.Process.Kill();
        await Assert.ThrowsAsync<WritingFailedException>(() => PrepareAsync(session));
        await Assert.ThrowsAsync<WritingFailedException>(() => WriteAsync(draft, Target)); // no check, no file
        Assert.Equal(new[] { session.FilePath }, Directory.GetFiles(_folder));
    }

    /// <summary>Damaged and malicious files end with a file that passes the check, or with none.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Hostile_files_end_with_a_valid_file_or_none()
    {
        foreach (var path in SampleScript.Hostile())
        {
            var (session, _) = SessionFactory.Create(path, null, TestConsent.Recording(new List<string>(), answer: true));
            if (session is null)
            {
                continue;
            }

            using (session)
            {
                await session.WhenFormModelsLoadedAsync();
                try
                {
                    var draft = await PrepareAsync(session);
                    if (draft.Verdict < ArchiveVerdict.OnlyAsPictures)
                    {
                        await WriteAsync(draft, Path.Combine(_folder, Path.GetFileName(path)));
                    }
                }
                catch (WritingFailedException)
                {
                    // the worker or PDFium gave up: nothing was written
                }
            }
        }

        Assert.All(Directory.GetFiles(_folder), f => AssertArchive(f));
    }

    // ---------------------------------------------------------------- for veraPDF

    /// <summary>
    /// The converted samples, each through both workers and the app's own check. With <c>PDFVIEWER_PDFA_SAMPLES</c> they are kept for
    /// <c>samples/Verify-PdfA.ps1</c>.
    /// </summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Samples_are_converted_and_pass_the_check()
    {
        var target = Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } folder ? folder : _folder;
        foreach (var (name, data, asPictures) in new (string, byte[], bool)[]
        {
            ("schriften-transparenz-anhang-formular.pdf", File.ReadAllBytes(SampleScript.Get("pdfa.pdf")), false),
            ("nur-bilder.pdf", File.ReadAllBytes(SampleScript.Get("pdfa-blocked.pdf")), true),
            ("kommentare.pdf", File.ReadAllBytes(SampleScript.Get(SampleScript.Comments)), false),
            ("anmeldeformular.pdf", File.ReadAllBytes(SampleScript.Get(SampleScript.RegistrationForm)), false),
            ("scan.pdf", File.ReadAllBytes(SampleScript.Get(SampleScript.WatermarkScan)), false),
            ("formular.pdf", FormPdf.CreateForm(), false),
            ("links.pdf", LinkPdf.Create(), false),
            ("inhalt.pdf", TocPdf.Create(), false),
            ("spalten.pdf", ColumnPdf.Create(), false),
        })
        {
            using var session = await OpenAsync(Write("quelle.pdf", data));
            var draft = await PrepareAsync(session, asPictures);
            Assert.True(draft.Verdict < ArchiveVerdict.OnlyAsPictures, $"{name}: {string.Join(", ", draft.Findings)}");
            await WriteAsync(draft, Path.Combine(target, name));
            AssertArchive(Path.Combine(target, name));
            using var original = PdfiumDocument.Open(session.FilePath);
            using var actual = PdfiumDocument.Open(Path.Combine(target, name));
            for (var i = 0; i < original.PageCount; i++)
            {
                AssertSameLook(original, actual, i);
                Assert.True(asPictures || TextOf(actual, i).Contains(TextOf(original, i), StringComparison.Ordinal), $"{name}, page {i + 1}: other text");
            }
        }
    }
}
