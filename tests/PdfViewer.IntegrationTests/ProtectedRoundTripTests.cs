using System.IO;
using PdfViewer.App.Documents;
using PdfViewer.Core.Security;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decisions 131–134: the whole way of the app with real PDFium: protect a document with a password (the key buffers are
/// overwritten after the encryption), save, open it again with the password, and save it protected again with the
/// password it was opened with.
/// </summary>
public sealed class ProtectedRoundTripTests : IDisposable
{
    private const string Password = "Abcdefghij0123456789"; // 20 characters, as in the manual checklist
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "PdfViewerRoundTrip-" + Guid.NewGuid().ToString("N"));

    public ProtectedRoundTripTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // a scanner may hold a file for a moment; the folder is in %TEMP%
        }
    }

    private static string FirstLine(string path, string? password)
    {
        using var document = PdfiumDocument.Open(path, password);
        return document.GetPageText(0, CancellationToken.None).Text;
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Protect_save_and_open_again_with_the_password()
    {
        var plain = Path.Combine(_folder, "bericht.pdf");
        File.WriteAllBytes(plain, PdfiumSourcesTests.CreateTextPdf("Rundweg", pages: 3));
        var protectedPath = Path.Combine(_folder, "bericht_geschützt.pdf");

        var (opened, error) = PdfViewer.App.Tabs.SessionFactory.Create(plain, null, TestConsent.NoQuestions());
        Assert.Null(error);
        using (var session = opened!)
        {
            await session.WhenFormModelsLoadedAsync();
            await DocumentSaver.SaveAsync(session, protectedPath, flattenForms: false, null, CancellationToken.None, OutputSecurity.For(ProtectionVerdict.SaveProtected, Password));
        }

        Assert.Equal(PdfOpenError.PasswordRequired, PdfiumDocument.TryOpen(protectedPath).Error?.Error);
        Assert.Equal(PdfOpenError.WrongPassword, PdfiumDocument.TryOpen(protectedPath, Password[..^1]).Error?.Error);

        // Open again like the app (password prompt answered), then Ctrl+S: protected with the password it was opened with.
        var (reopened, reopenError) = PdfViewer.App.Tabs.SessionFactory.Create(protectedPath, Password, TestConsent.NoQuestions());
        Assert.Null(reopenError);
        var savedAgain = Path.Combine(_folder, "bericht_erneut.pdf");
        using (var session = reopened!)
        {
            Assert.True(session.IsEncrypted);
            Assert.Equal(Password, session.ProtectionPassword);
            Assert.Equal(3, session.Model.Pages.Count);
            await session.WhenFormModelsLoadedAsync();
            await DocumentSaver.SaveAsync(session, savedAgain, flattenForms: false, null, CancellationToken.None, OutputSecurity.For(ProtectionVerdict.SaveProtected, session.ProtectionPassword));
        }

        foreach (var path in new[] { protectedPath, savedAgain })
        {
            using var document = PdfiumDocument.Open(path, Password);
            Assert.Equal(6, document.SecurityRevision);
            Assert.Equal(3, document.PageCount);
        }

        Assert.Equal(FirstLine(plain, null), FirstLine(protectedPath, Password));
        Assert.Equal(FirstLine(plain, null), FirstLine(savedAgain, Password));
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void A_session_opened_with_an_over_long_password_does_not_reuse_it()
    {
        var path = Path.Combine(_folder, "lang.pdf");
        File.WriteAllBytes(path, PasswordOpenTests.Encrypt(LinkPdf.Create(), PasswordOpenTests.Method.Aes256, new string('x', 127), new string('x', 127)));

        var (opened, error) = PdfViewer.App.Tabs.SessionFactory.Create(path, new string('x', 200), TestConsent.NoQuestions());
        Assert.Null(error);
        using var session = opened!;

        Assert.True(session.IsEncrypted);
        Assert.True(session.OpenPasswordTooLong);
        Assert.Null(session.ProtectionPassword);
        Assert.False(session.Protection.PasswordKnown); // saving protected asks for a new password
    }
}
