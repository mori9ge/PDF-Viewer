using System.IO;
using System.Windows;
using System.Windows.Input;
using PdfViewer.App;
using PdfViewer.App.Documents;
using PdfViewer.App.Printing;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Sandbox;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Phase R5 (decisions 119, 120): a real main window (off-screen) opens a document from a folder with a telling name,
/// searches, turns on F4 (character table), opens a password-protected document as a second tab, switches tabs, and hits
/// two error paths with full paths (a damaged and a missing file). With the release policy the log then holds no search
/// term, no page text, no directory, neither name nor password of the protected document, and no information lines;
/// the warnings are there, reduced to file names. The same run with the debug policy shows that the scenario does log
/// search term, paths and the character table (so the release checks are not vacuous) and never the protected name or
/// the password. A second test fills the log beyond its limit through <see cref="AppLog"/>: it rotates.
/// </summary>
[Collection(AppLogTestGroup.Name)]
public sealed class LogPrivacyTests : IDisposable
{
    private const string Query = "Quartalsumsatz";
    private const string PageWord = "Bilanzentwurf";
    private const string Password = "Log-Passwort-9ä";
    private const string FolderMarker = "Vertraulicher Ordner";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"PdfViewer {FolderMarker} {Guid.NewGuid():N}");
    private readonly string _report;
    private readonly string _protected;
    private readonly string _broken;
    private readonly string _missing;

    public LogPrivacyTests()
    {
        Directory.CreateDirectory(_dir);
        _report = Path.Combine(_dir, "Bericht Q3.pdf");
        File.WriteAllBytes(_report, TestPdfWriter.SimpleDocument(
            $"BT /F1 14 Tf 72 720 Td ({Query} {PageWord}) Tj ET",
            "BT /F1 14 Tf 72 720 Td (Seite zwei) Tj ET"));
        _protected = Path.Combine(_dir, "Gehaltsliste 2026.pdf");
        File.WriteAllBytes(_protected, PasswordOpenTests.Encrypt(
            TestPdfWriter.SimpleDocument("BT /F1 14 Tf 72 720 Td (Gehalt) Tj ET"), PasswordOpenTests.Method.Aes256, Password, "Besitzer-Log-1"));
        _broken = Path.Combine(_dir, "Kaputte Datei.pdf");
        File.WriteAllText(_broken, "kein PDF");
        _missing = Path.Combine(_dir, "Fehlt.pdf");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
            // a scanner may hold a file for a moment; the folder is in %TEMP%
        }
    }

    [RequiresFact(TestRequirement.InteractiveDesktop, TestRequirement.Sandbox)]
    public void Release_log_after_open_search_F4_tabs_and_protected_document_has_no_contents()
    {
        var release = RunScenario(LogPolicy.Release);
        var debug = RunScenario(LogPolicy.Debug);

        // Debug: the scenario logs what release must leave out.
        Assert.Contains($"\"{Query}\"", debug, StringComparison.Ordinal);
        Assert.Contains(FolderMarker, debug, StringComparison.Ordinal);
        Assert.Contains("text debug page 1", debug, StringComparison.Ordinal);
        Assert.Contains("tabs: switched to", debug, StringComparison.Ordinal);
        Assert.Contains("protected document #", debug, StringComparison.Ordinal);

        // Release: warnings and errors only, cleaned.
        Assert.DoesNotContain(Query, release, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(PageWord, release, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(FolderMarker, release, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Path.GetTempPath(), release, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@":\", release, StringComparison.Ordinal);
        Assert.DoesNotContain("text debug", release, StringComparison.Ordinal);
        Assert.DoesNotContain(" INFO ", release, StringComparison.Ordinal);
        Assert.Contains("load Kaputte Datei.pdf failed", release, StringComparison.Ordinal);
        Assert.Contains("load Fehlt.pdf failed", release, StringComparison.Ordinal);

        // Both: the protected document only by its label, never the password.
        foreach (var log in new[] { release, debug })
        {
            Assert.DoesNotContain("Gehaltsliste", log, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Password, log, StringComparison.Ordinal);
            Assert.DoesNotContain("Besitzer-Log-1", log, StringComparison.Ordinal);
        }
    }

    /// <summary>A protected document is printed, once completely and once with a worker that is stopped: the log says that and nothing about the document.</summary>
    [RequiresTheory(TestRequirement.PdfPrinter, TestRequirement.Sandbox)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Printing_leaves_no_name_path_password_or_text_in_the_log(bool debug)
    {
        using var capture = new LogCapture(debug ? LogPolicy.Debug : LogPolicy.Release);
        var caps = PrintJobTests.PdfPrinterCapabilities()!;
        using var session = App.Tabs.SessionFactory.Create(_protected, Password, TestConsent.NoQuestions()).Session!;
        foreach (var fails in new[] { false, true })
        {
            SandboxedPrint.ForgeForTests = frame => fails && frame.Kind == WorkerMessage.Output ? frame with { Payload = new byte[8] } : frame;
            try
            {
                using var job = PrintJob.Create(session, PrintJobTests.Settings(caps, Path.Combine(_dir, "Ausdruck.pdf")), caps, 0, Array.Empty<int>());
                job.Assemble(null, CancellationToken.None);
                var error = await Record.ExceptionAsync(() => PrintJobRunner.RunAsync(job, null, CancellationToken.None));
                Assert.Equal(fails, error is PrintingFailedException);
                if (error is not null)
                {
                    AppLog.Error("print failed", error); // as the window does
                }
            }
            finally
            {
                SandboxedPrint.ForgeForTests = null;
            }
        }

        var log = capture.Text();
        Assert.Contains("print: aborted after 0 of 1 sides: PrintingFailedException", log, StringComparison.Ordinal);
        Assert.Contains("sandbox: worker lost", log, StringComparison.Ordinal);
        foreach (var secret in new[] { "Gehalt", Password, "Besitzer-Log-1", "Ausdruck.pdf", Path.GetFileName(_dir) })
        {
            Assert.DoesNotContain(secret, log, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Log_rotates_within_the_limit()
    {
        var options = new LogFileOptions { MaxFileBytes = 8 * 1024, MaxEntryChars = 512 };
        using var capture = new LogCapture(LogPolicy.Release, options);
        for (var i = 0; i < 3000; i++)
        {
            AppLog.Warning(LogCategory.Document, $@"load C:\Users\Jemand\Ordner {i}\Datei {i}.pdf failed");
        }

        var text = capture.Text();

        var files = Directory.GetFiles(capture.Folder);
        Assert.Equal(3, files.Length);
        Assert.All(files, f => Assert.True(new FileInfo(f).Length <= options.MaxFileBytes, $"{Path.GetFileName(f)}: {new FileInfo(f).Length} bytes"));
        Assert.True(capture.File.Rotations > 0);
        Assert.Contains("load Datei 2999.pdf failed", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Jemand", text, StringComparison.Ordinal);
    }

    /// <summary>The scenario in a real window with the log of <paramref name="policy"/>; returns the log text.</summary>
    private string RunScenario(LogPolicy policy)
    {
        using var capture = new LogCapture(policy);
        WpfHost.Run(async () =>
        {
            var window = new MainWindow
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -20000,
                Top = 0,
                Width = 1000,
                Height = 800,
                ShowActivated = false,
                PersistSettings = false,
            };
            window.AskPassword = _ => Password;
            window.Show();
            try
            {
                await window.OpenFileForTestAsync(_report);
                var session = window.Canvas.Session!;
                await session.Text.GetAsync(0);
                await WpfHost.RenderAsync();

                await window.SearchForTestAsync(Query);
                window.CloseSearchForTest();

                window.Canvas.ShowTextDebug = true; // F4: the character table of the current page
                await WpfHost.RenderAsync();
                window.Canvas.ShowTextDebug = false;

                await window.OpenFilesHereAsync(new[] { _protected });
                await WpfHost.RenderAsync();
                window.HandleTabShortcut(Key.Tab, ModifierKeys.Control);
                await WpfHost.RenderAsync();
                window.HandleTabShortcut(Key.Tab, ModifierKeys.Control);
                await WpfHost.RenderAsync();

                SourceLoader.Load(new[] { _broken, _missing }, _ => TestConsent.NoQuestions()); // error paths with full paths (insert pages)
                await Task.Delay(200);
            }
            finally
            {
                window.DiscardAllTabsForTest();
                window.Close();
            }

            return 0;
        });

        return capture.Text();
    }
}
