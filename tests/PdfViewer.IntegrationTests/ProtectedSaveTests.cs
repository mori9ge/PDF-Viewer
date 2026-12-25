using System.IO;
using PdfViewer.App.Documents;
using PdfViewer.App.Viewing;
using PdfViewer.Core.IO;
using PdfViewer.Core.Security;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decisions 113/114 with real files: a document opened with the owner or the user password is saved and extracted
/// protected (with the open password), stays protected after reopening, and is never written unprotected without a
/// decision; canceling or a refused write leaves file, page list, dirty flag and undo history unchanged. The protected
/// test files are made here (never checked in).
/// </summary>
public sealed class ProtectedSaveTests : IDisposable
{
    private const string User = "öffnen123";
    private const string Owner = "besitzer!";
    private static readonly int[] FirstPage = { 0 };
    private static readonly int[] LastPage = { 2 };
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "PdfViewerProtectedSave-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;

    public ProtectedSaveTests()
    {
        Directory.CreateDirectory(_folder);
        _path = Path.Combine(_folder, "geschuetzt.pdf");
        File.WriteAllBytes(_path, PasswordOpenTests.Encrypt(LinkPdf.Create(), PasswordOpenTests.Method.Aes256, User, Owner));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Saved_with_owner_rights_the_file_stays_protected_with_the_open_password()
    {
        using var session = Open(Owner);
        await session.WhenFormModelsLoadedAsync();
        Assert.Equal(new ProtectionState(true, true, true), session.Protection);
        Assert.Equal(ProtectionVerdict.SaveProtected, ProtectionPolicy.Decide(session.Protection, ProtectionOperation.Save, OutputProtection.Protected));
        Assert.False(ProtectionPolicy.OffersChoice(session.Protection, ProtectionOperation.Save)); // Ctrl+S needs no question

        // Rotated, moved and deleted pages: the snapshot of the page list is what is saved.
        session.Model.Rotate(FirstPage, 90);
        session.Model.Move(LastPage, 0);
        session.Model.Delete(new[] { 1 });
        var expectedTexts = TextsOf(session);

        await DocumentSaver.SaveAsync(session, session.FilePath, false, null, CancellationToken.None, OutputSecurity.For(ProtectionVerdict.SaveProtected, session.ProtectionPassword));

        Assert.Equal(PdfOpenError.PasswordRequired, PdfiumDocument.TryOpen(_path).Error?.Error);
        Assert.Equal(PdfOpenError.WrongPassword, PdfiumDocument.TryOpen(_path, User).Error?.Error); // one password now: the one used to open
        using (var reopened = PdfiumDocument.Open(_path, Owner))
        {
            Assert.True(reopened.IsEncrypted);
            Assert.Equal(2, reopened.PageCount);
            Assert.Equal(expectedTexts, Enumerable.Range(0, 2).Select(i => reopened.GetPageText(i, CancellationToken.None).Text).ToList());
        }

        // The session shows the saved file, still protected, so the next Ctrl+S protects again.
        Assert.False(session.Model.IsDirty);
        Assert.Equal(new ProtectionState(true, true, true), session.Protection);
        Assert.NotNull(session.ProtectionPassword);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Without_owner_rights_protected_saving_asks_and_then_keeps_the_open_password()
    {
        using var session = Open(User);
        await session.WhenFormModelsLoadedAsync();
        var state = session.Protection;
        Assert.Equal(new ProtectionState(true, false, true), state);
        Assert.Equal(ProtectionVerdict.AskRightsLost, ProtectionPolicy.Decide(state, ProtectionOperation.Save, OutputProtection.Protected));
        Assert.Equal(ProtectionVerdict.Blocked, ProtectionPolicy.Decide(state, ProtectionOperation.Save, OutputProtection.Unprotected));
        Assert.True(ProtectionPolicy.OffersChoice(state, ProtectionOperation.Save));

        var target = Path.Combine(_folder, "kopie.pdf");
        await DocumentSaver.SaveAsync(session, target, false, null, CancellationToken.None, OutputSecurity.For(ProtectionVerdict.AskRightsLost, session.ProtectionPassword));

        Assert.Equal(PdfOpenError.PasswordRequired, PdfiumDocument.TryOpen(target).Error?.Error);
        using var reopened = PdfiumDocument.Open(target, User);
        Assert.Equal(3, reopened.PageCount);
        Assert.True(reopened.HasOwnerRights); // the documented consequence: the own encryption grants every permission
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_protected_document_is_never_saved_unprotected_without_a_decision()
    {
        using var session = Open(User);
        await session.WhenFormModelsLoadedAsync();
        session.Model.Rotate(FirstPage, 90);
        var before = File.ReadAllBytes(_path);

        await Assert.ThrowsAsync<InvalidOperationException>(() => DocumentSaver.SaveAsync(session, _path, false, null, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => DocumentSaver.SaveAsync(session, _path, false, null, CancellationToken.None, OutputSecurity.NotProtected));

        Assert.Equal(before, File.ReadAllBytes(_path));
        Assert.True(session.Model.IsDirty);
        Assert.True(session.Model.CanUndo);
        Assert.Empty(Directory.EnumerateFiles(_folder, "*" + AtomicFileWriter.TempMarker + "*"));
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Unprotected_saving_needs_the_owner_decision_and_then_writes_a_plain_file()
    {
        using var session = Open(Owner);
        await session.WhenFormModelsLoadedAsync();
        Assert.Equal(ProtectionVerdict.AskUnprotected, ProtectionPolicy.Decide(session.Protection, ProtectionOperation.SaveAs, OutputProtection.Unprotected));
        var target = Path.Combine(_folder, "ohne.pdf");

        await DocumentSaver.SaveAsync(session, target, false, null, CancellationToken.None, OutputSecurity.For(ProtectionVerdict.AskUnprotected));

        using var plain = PdfiumDocument.Open(target);
        Assert.False(plain.IsEncrypted);
        Assert.Equal(ProtectionState.None, session.Protection); // the tab now shows the unprotected file
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Extracted_pages_are_protected_with_the_open_password()
    {
        using var session = Open(Owner);
        await session.WhenFormModelsLoadedAsync();
        int own;
        using (var file = PdfiumDocument.Open(session.FilePath, Owner))
        {
            own = file.GetPageRotation(2);
        }

        session.Model.Rotate(LastPage, 180);
        var pages = new[] { session.Model.Pages[2], session.Model.Pages[0] };
        var target = Path.Combine(_folder, "extrahiert.pdf");
        var security = OutputSecurity.For(ProtectionPolicy.Decide(session.Protection, ProtectionOperation.Extract, OutputProtection.Protected), session.ProtectionPassword);

        // The way ExtractToAsync writes: atomically, assembled and encrypted in memory.
        var assembler = new PdfiumAssembler(session.Sources);
        AtomicFileWriter.Write(target, (stream, ct) => DocumentSaver.Assemble(assembler, pages, session.ExportOptions(false), stream, security, null, ct));

        Assert.Equal(PdfOpenError.PasswordRequired, PdfiumDocument.TryOpen(target).Error?.Error);
        using var extracted = PdfiumDocument.Open(target, Owner);
        Assert.Equal(2, extracted.PageCount);
        Assert.Equal((own + 180) % 360, extracted.GetPageRotation(0)); // own /Rotate plus the user rotation
        Assert.True(session.Model.IsDirty); // extracting changes nothing in the document
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task A_canceled_protected_save_leaves_the_file_and_no_temporary_file()
    {
        using var session = Open(Owner);
        await session.WhenFormModelsLoadedAsync();
        session.Model.Rotate(FirstPage, 90);
        var before = File.ReadAllBytes(_path);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DocumentSaver.SaveAsync(session, _path, false, null, canceled.Token, OutputSecurity.For(ProtectionVerdict.SaveProtected, session.ProtectionPassword)));

        Assert.Equal(before, File.ReadAllBytes(_path));
        Assert.True(session.Model.IsDirty);
        Assert.Empty(Directory.EnumerateFiles(_folder, "*" + AtomicFileWriter.TempMarker + "*"));
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Inserted_unprotected_pages_keep_the_document_protected()
    {
        using var session = Open(Owner);
        await session.WhenFormModelsLoadedAsync();
        var inserted = session.Sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "offen.pdf", Path.Combine(_folder, "offen.pdf"));
        session.Model.Insert(session.Sources.PagesOf(inserted.Id), 0);
        Assert.Equal(new ProtectionState(true, true, true), session.Protection);

        await DocumentSaver.SaveAsync(session, session.FilePath, false, null, CancellationToken.None, OutputSecurity.For(ProtectionVerdict.SaveProtected, session.ProtectionPassword));

        using var reopened = PdfiumDocument.Open(_path, Owner);
        Assert.Equal(6, reopened.PageCount);
        Assert.Equal(PdfOpenError.PasswordRequired, PdfiumDocument.TryOpen(_path).Error?.Error);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void Unprotected_documents_are_written_as_before()
    {
        var plainPath = Path.Combine(_folder, "offen.pdf");
        File.WriteAllBytes(plainPath, LinkPdf.Create());
        var (opened, error) = App.Tabs.SessionFactory.Create(plainPath, null, TestConsent.NoQuestions());
        Assert.Null(error);
        using var session = opened!;

        Assert.Equal(ProtectionState.None, session.Protection);
        Assert.Null(session.ProtectionPassword);
        foreach (var operation in Enum.GetValues<ProtectionOperation>())
        {
            Assert.Equal(ProtectionVerdict.NotProtected, ProtectionPolicy.Decide(session.Protection, operation, ProtectionPolicy.DefaultOutput(session.Protection)));
            Assert.False(ProtectionPolicy.OffersChoice(session.Protection, operation));
        }
    }

    [Fact]
    public void The_open_password_is_not_shown_by_the_output_security()
    {
        var security = OutputSecurity.For(ProtectionVerdict.SaveProtected, User);
        Assert.DoesNotContain(User, security.ToString(), StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => OutputSecurity.For(ProtectionVerdict.SaveProtected));
        Assert.Throws<InvalidOperationException>(() => OutputSecurity.For(ProtectionVerdict.AskUnprotected, User));
    }

    private DocumentSession Open(string password)
    {
        var (session, error) = App.Tabs.SessionFactory.Create(_path, password, TestConsent.NoQuestions());
        Assert.Null(error);
        return session!;
    }

    private static List<string> TextsOf(DocumentSession session)
    {
        var texts = new List<string>();
        foreach (var page in session.Model.Pages)
        {
            texts.Add(session.Sources.GetPageText(page with { Rotation = 0 }, CancellationToken.None).Text);
        }

        return texts;
    }
}
