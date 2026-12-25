using System.IO;
using PdfViewer.App.Documents;
using PdfViewer.Core.Security;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// L4c: protecting with a password (AES-256, own implementation of ISO 32000-2 revision 6, decision 94). The file
/// written by PDFium is encrypted by <see cref="PdfEncryptor"/>; PDFium (an independent implementation) must refuse it
/// without the password, open it with the password and show the same content (pages, text, links).
/// </summary>
public class PasswordProtectTests
{
    public static TheoryData<string> Passwords => new() { "geheim", "Pässwört ß €", "a", new string('x', 127) };

    [Theory]
    [MemberData(nameof(Passwords))]
    public void A_protected_file_opens_only_with_its_password_and_keeps_its_content(string password)
    {
        var original = LinkPdf.Create();
        var protectedFile = Protect(original, password);

        var refused = Assert.Throws<PdfOpenException>(() => PdfiumDocument.Open(protectedFile));
        Assert.Equal(PdfOpenError.PasswordRequired, refused.Error);
        // Not password + "x": with 127 bytes that is cut back to the password when opening, as in every reader (decision 131).
        var wrong = Assert.Throws<PdfOpenException>(() => PdfiumDocument.Open(protectedFile, "!" + password));
        Assert.Equal(PdfOpenError.WrongPassword, wrong.Error);

        using var before = PdfiumDocument.Open(original);
        using var after = PdfiumDocument.Open(protectedFile, password);
        Assert.True(after.IsEncrypted);
        Assert.Equal(6, after.SecurityRevision);
        Assert.True(after.HasOwnerRights); // no permissions matrix: everything allowed
        AssertSameContent(before, after);
    }

    [Fact]
    public void Protecting_a_saved_form_file_keeps_pages_text_and_links()
    {
        var path = SampleScript.Get(SampleScript.RegistrationForm);
        using var sources = new PdfiumSources();
        var source = sources.Add(PdfiumDocument.Open(path), SampleScript.RegistrationForm, path);
        using var saved = new MemoryStream();
        new PdfiumAssembler(sources).Assemble(sources.PagesOf(source.Id), saved, null, CancellationToken.None);

        var protectedFile = Protect(saved.ToArray(), "Formular1");

        using var before = PdfiumDocument.Open(saved.ToArray());
        using var after = PdfiumDocument.Open(protectedFile, "Formular1");
        AssertSameContent(before, after);
        Assert.Equal(before.FormKind, after.FormKind);
    }

    [Fact]
    public void A_file_with_object_and_cross_reference_streams_can_be_protected()
    {
        // Decision 96: saving a whole document, PDFium writes a classic cross-reference table but copies the old /XRef
        // stream of the original as an ordinary object; the encryptor leaves it out instead of refusing the file.
        using var sources = new PdfiumSources();
        var source = sources.Add(PdfiumDocument.Open(ObjectStreamPdf.Create("Seite aus Objektstrom")), "objstm.pdf", null);
        using var saved = new MemoryStream();
        new PdfiumAssembler(sources).Assemble(sources.PagesOf(source.Id), saved, null, CancellationToken.None);
        Assert.Contains("/XRef", System.Text.Encoding.Latin1.GetString(saved.ToArray()), StringComparison.Ordinal);

        var protectedFile = DocumentSaver.Protect(saved.ToArray(), "Pässwört", 1, CancellationToken.None);

        Assert.DoesNotContain("/XRef", System.Text.Encoding.Latin1.GetString(protectedFile), StringComparison.Ordinal);
        Assert.Equal(PdfOpenError.PasswordRequired, PdfiumDocument.TryOpen(protectedFile).Error?.Error);
        using var before = PdfiumDocument.Open(saved.ToArray());
        using var after = PdfiumDocument.Open(protectedFile, "Pässwört");
        AssertSameContent(before, after);
        Assert.Contains("Objektstrom", after.GetPageText(0, CancellationToken.None).Text, StringComparison.Ordinal);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Protecting_an_opened_file_with_streams_saves_it_like_the_menu_does()
    {
        // The path of "Mit Passwort schützen …" in the app: session of the file on disk, DocumentSaver with a password.
        var folder = Path.Combine(Path.GetTempPath(), "PdfViewerProtect-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "objstm.pdf");
            File.WriteAllBytes(path, ObjectStreamPdf.Create("Seite aus Objektstrom"));
            var target = Path.Combine(folder, "objstm_geschützt.pdf");
            var (opened, error) = PdfViewer.App.Tabs.SessionFactory.Create(path, null, TestConsent.NoQuestions());
            Assert.Null(error);
            using var session = opened!;
            await session.WhenFormModelsLoadedAsync();

            await DocumentSaver.SaveAsync(session, target, flattenForms: false, null, CancellationToken.None, OutputSecurity.For(Core.Security.ProtectionVerdict.SaveProtected, "Pässwört"));

            Assert.Equal(PdfOpenError.PasswordRequired, PdfiumDocument.TryOpen(target).Error?.Error);
            using var after = PdfiumDocument.Open(target, "Pässwört");
            Assert.True(after.IsEncrypted);
            Assert.Contains("Objektstrom", after.GetPageText(0, CancellationToken.None).Text, StringComparison.Ordinal);
            Assert.Equal(target, session.FilePath);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void An_encrypted_or_incremental_file_is_refused_without_writing()
    {
        var once = Protect(LinkPdf.Create(), "a");
        using var target = new MemoryStream();

        Assert.Throws<PdfSyntaxException>(() => PdfEncryptor.Encrypt(once, target, Aes256Encryption.Create("b")));
        Assert.Throws<PdfSyntaxException>(() => PdfEncryptor.Encrypt("%PDF-1.7\nkein pdf"u8.ToArray(), target, Aes256Encryption.Create("b")));
    }

    internal static byte[] Protect(byte[] pdf, string password)
    {
        using var target = new MemoryStream();
        PdfEncryptor.Encrypt(pdf, target, Aes256Encryption.Create(password));
        return target.ToArray();
    }

    internal static void AssertSameContent(PdfiumDocument before, PdfiumDocument after)
    {
        Assert.Equal(before.PageCount, after.PageCount);
        for (var i = 0; i < before.PageCount; i++)
        {
            Assert.Equal(before.GetPageSize(i), after.GetPageSize(i));
            Assert.Equal(before.GetPageText(i, CancellationToken.None).Text, after.GetPageText(i, CancellationToken.None).Text);
            var linksBefore = before.GetPageLinks(i, CancellationToken.None).Select(l => (l.Kind, l.Target, l.Destination?.PageIndex)).ToList();
            var linksAfter = after.GetPageLinks(i, CancellationToken.None).Select(l => (l.Kind, l.Target, l.Destination?.PageIndex)).ToList();
            Assert.Equal(linksBefore, linksAfter);
        }
    }
}
