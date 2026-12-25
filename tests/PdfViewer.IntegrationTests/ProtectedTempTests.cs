using System.IO;
using PdfViewer.App.Documents;
using PdfViewer.App.Printing;
using PdfViewer.App.Viewing;
using PdfViewer.Core.IO;
using PdfViewer.Core.Printing;
using PdfViewer.Core.Security;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decision 115: for protected sources nothing readable lands in the app's temp folder. Drag exports are encrypted with
/// the open password and deleted after the drag or when the document closes; printing writes no file at all
/// (decision 175). The protected test files are made here (never checked in).
/// </summary>
public sealed class ProtectedTempTests : IDisposable
{
    private const string User = "öffnen123";
    private const string Owner = "besitzer!";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "PdfViewerProtectedTemp-" + Guid.NewGuid().ToString("N"));
    private static readonly PrinterCapabilities Caps = new("Test", true, Array.Empty<PrinterPaper>(), null, false, true, true, 99, true, true);
    private readonly AppTempFolder _temp;
    private readonly string _path;

    public ProtectedTempTests()
    {
        Directory.CreateDirectory(_folder);
        _temp = new AppTempFolder(Path.Combine(_folder, "Work"));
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
    public void A_drag_export_of_a_protected_document_is_encrypted_with_the_open_password()
    {
        using var session = Open(Owner);
        var state = session.Protection;
        Assert.Equal(new ProtectionState(true, true, true), state);
        var verdict = ProtectionPolicy.Decide(state, ProtectionOperation.Drag, ProtectionPolicy.DefaultOutput(state));
        Assert.Equal(ProtectionVerdict.SaveProtected, verdict);

        var pages = new[] { session.Model.Pages[2], session.Model.Pages[0] };
        var path = DragExport.Create(session.Sources, pages, new[] { 2, 0 }, session.FilePath, _temp, options: session.ExportOptions(false), security: OutputSecurity.For(verdict, session.ProtectionPassword));

        Assert.Equal(PdfOpenError.PasswordRequired, PdfiumDocument.TryOpen(path).Error?.Error);
        using (var exported = PdfiumDocument.Open(path, Owner))
        {
            Assert.Equal(2, exported.PageCount);
        }

        Assert.Equal(0, ReadablePdfs());
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void Without_owner_rights_a_drag_export_is_blocked_and_never_written_plain()
    {
        using var session = Open(User);
        var state = session.Protection;
        Assert.Equal(new ProtectionState(true, false, true), state);
        Assert.Equal(ProtectionVerdict.Blocked, ProtectionPolicy.Decide(state, ProtectionOperation.Drag, OutputProtection.Protected));
        Assert.Throws<InvalidOperationException>(() => OutputSecurity.For(ProtectionVerdict.Blocked));

        // The last check: without a decision nothing is written, and nothing half-written stays in the temp folder.
        Assert.Throws<InvalidOperationException>(() => DragExport.Create(session.Sources, session.Model.Pages, new[] { 0, 1, 2 }, session.FilePath, _temp));
        Assert.Empty(Directory.Exists(_temp.Root) ? Directory.EnumerateFiles(_temp.Root, "*", SearchOption.AllDirectories) : Array.Empty<string>());
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Drag_exports_go_after_the_drag_and_when_the_document_closes()
    {
        var grace = DragExportCleanup.Grace;
        DragExportCleanup.Grace = TimeSpan.FromMilliseconds(50);
        try
        {
            var session = Open(Owner);
            var security = OutputSecurity.For(ProtectionVerdict.SaveProtected, session.ProtectionPassword);
            string Export() => DragExport.Create(session.Sources, new[] { session.Model.Pages[0] }, new[] { 0 }, session.FilePath, _temp, security: security);

            // Nobody took the file: deleted right away.
            var canceled = Export();
            DragExportCleanup.Register(session.Token, canceled);
            DragExportCleanup.DragEnded(session.Token, canceled, dropped: false);
            Assert.False(Directory.Exists(Path.GetDirectoryName(canceled)));

            // Dropped: deleted after the grace period for the drop target's copy.
            var dropped = Export();
            DragExportCleanup.Register(session.Token, dropped);
            DragExportCleanup.DragEnded(session.Token, dropped, dropped: true);
            Assert.True(File.Exists(dropped));
            for (var i = 0; i < 100 && DragExportCleanup.PendingFor(session.Token).Count > 0; i++) // empty only after the folder is gone
            {
                await Task.Delay(50);
            }

            Assert.False(Directory.Exists(Path.GetDirectoryName(dropped)));

            // Still registered when the document closes: deleted then.
            var open = Export();
            DragExportCleanup.Register(session.Token, open);
            Assert.Single(DragExportCleanup.PendingFor(session.Token));
            session.Dispose();
            Assert.False(Directory.Exists(Path.GetDirectoryName(open)));
            Assert.Empty(DragExportCleanup.PendingFor(session.Token));
        }
        finally
        {
            DragExportCleanup.Grace = grace;
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void Printing_a_protected_document_writes_no_file()
    {
        using var session = Open(User); // printing needs no owner rights: nothing leaves the processes
        var before = Files();
        using var job = PrintJob.Create(session, PrintJobTests.Settings(Caps, Path.Combine(_folder, "out.pdf")), Caps, 0, Array.Empty<int>());
        job.Assemble(null, CancellationToken.None);
        Assert.Equal(before, Files());

        string[] Files() => new[] { _folder, AppTempFolder.Default.Root }.Where(Directory.Exists).SelectMany(f => Directory.GetFiles(f, "*", SearchOption.AllDirectories)).Order(StringComparer.Ordinal).ToArray();
    }

    private DocumentSession Open(string password)
    {
        var (session, error) = App.Tabs.SessionFactory.Create(_path, password, TestConsent.NoQuestions());
        Assert.Null(error);
        return session!;
    }

    private int ReadablePdfs() => Directory.Exists(_temp.Root)
        ? Directory.EnumerateFiles(_temp.Root, "*.pdf", SearchOption.AllDirectories).Count(f => PdfiumDocument.TryOpen(f) is { Document: { } d } && Dispose(d))
        : 0;

    private static bool Dispose(PdfiumDocument document)
    {
        document.Dispose();
        return true;
    }
}
