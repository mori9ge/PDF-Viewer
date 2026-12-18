using PdfViewer.App.Documents;
using PdfViewer.Core.Security;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decision 131 with real PDFium: no password is cut silently when protecting; opening tries the forms of the password
/// the specification and other programs use (PDFium neither prepares nor cuts, decision 129), so files protected with
/// long or unnormalized passwords open with the password as typed.
/// </summary>
public class PasswordLengthTests
{
    private static int PageCount(byte[] pdf)
    {
        using var document = PdfiumDocument.Open(pdf);
        return document.PageCount;
    }

    private static bool Opens(byte[] file, string password)
    {
        var result = PdfiumDocument.TryOpen(file, password);
        result.Document?.Dispose();
        return result.Document is not null;
    }

    [Theory]
    [InlineData("u\u0308berall")] // decomposed ü: encrypted as NFKC ü
    [InlineData("ge\u00ADheim")] // soft hyphen: mapped to nothing
    [InlineData("Fußball € \U0001F600")] // ß, €, emoji (4 bytes)
    public void Passwords_that_saslprep_changes_protect_and_open_as_typed(string password)
    {
        var original = LinkPdf.Create();

        // Before decision 131 the check in Protect gave PDFium the unprepared password and refused the file.
        var protectedFile = DocumentSaver.Protect(original, password, PageCount(original), CancellationToken.None);

        Assert.True(Opens(protectedFile, password));
        Assert.True(Opens(protectedFile, PasswordRules.Prepare(password)));
        Assert.False(Opens(protectedFile, password + "x"));
    }

    [Theory]
    [InlineData(127)]
    [InlineData(126)]
    public void Passwords_up_to_127_bytes_are_used_in_full(int length)
    {
        var original = LinkPdf.Create();
        var password = new string('x', length);

        var protectedFile = DocumentSaver.Protect(original, password, PageCount(original), CancellationToken.None);

        Assert.True(Opens(protectedFile, password));
        Assert.False(Opens(protectedFile, password[..^1])); // nothing cut: one character less is wrong
    }

    [Fact]
    public void Protecting_with_more_than_127_bytes_is_refused()
    {
        var original = LinkPdf.Create();
        var password = new string('ä', 64); // 64 characters, 128 bytes

        var refused = Assert.Throws<PasswordTooLongException>(() => DocumentSaver.Protect(original, password, PageCount(original), CancellationToken.None));

        Assert.Equal(128, refused.ByteCount);
        Assert.Contains("höchstens 127 Bytes", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_whose_password_was_cut_at_127_bytes_by_another_program_opens_with_the_whole_password()
    {
        // A writer following ISO 32000-2 cuts a 200-character password to 127 bytes; PDFium alone would not open it.
        var file = PasswordOpenTests.Encrypt(LinkPdf.Create(), PasswordOpenTests.Method.Aes256, new string('x', 127), new string('x', 127));

        Assert.True(Opens(file, new string('x', 200)));
        Assert.False(Opens(file, new string('x', 126)));
    }

    [Fact]
    public void A_file_an_earlier_version_protected_with_an_over_long_password_still_opens()
    {
        // Before decision 131, 64 umlauts (128 bytes) were cut at the character boundary: 63 umlauts, 126 bytes.
        var file = PasswordOpenTests.Encrypt(LinkPdf.Create(), PasswordOpenTests.Method.Aes256, new string('ä', 63), new string('ä', 63));

        Assert.True(Opens(file, new string('ä', 64)));
        Assert.True(Opens(file, new string('ä', 63)));
    }

    [Fact]
    public void An_over_long_open_password_is_not_used_to_protect_again()
    {
        var file = PasswordOpenTests.Encrypt(LinkPdf.Create(), PasswordOpenTests.Method.Aes256, new string('x', 127), new string('x', 127));

        using var opened = PdfiumDocument.Open(file, new string('x', 200));

        Assert.True(opened.IsEncrypted);
        Assert.True(opened.OpenPasswordTooLong);
        Assert.False(opened.HasOpenPassword); // saving protected asks for a new password instead of cutting this one
    }

    [Theory]
    [InlineData(PasswordOpenTests.Method.Rc4Bits40)]
    [InlineData(PasswordOpenTests.Method.Rc4Bits128)]
    [InlineData(PasswordOpenTests.Method.Aes128)]
    public void Older_revisions_still_open_with_latin1_passwords(PasswordOpenTests.Method method)
    {
        var file = PasswordOpenTests.Encrypt(LinkPdf.Create(), method, "Pässwört", "Pässwört");

        Assert.True(Opens(file, "Pässwört"));
        Assert.False(Opens(file, "Passwort"));
    }
}
