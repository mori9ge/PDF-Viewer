using System.IO;
using PdfViewer.App.Documents;
using PdfViewer.Core.Archive;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// "Als PDF/A speichern" in the real window (decisions 190–192) with <c>pdfa.pdf</c> and <c>pdfa-blocked.pdf</c>: canceling the question
/// writes nothing, agreeing writes a file that passes the check, and the open document keeps its file and its unsaved changes; pictures only
/// after consent; protected documents ask first. The dialogs are replaced by recorded answers and photographed on their own.
/// </summary>
internal sealed partial class UiTest
{
    private async Task ArchiveScenarioAsync()
    {
        var problems = new List<string>();
        void Check(string what, bool ok)
        {
            Log($"archive {what}: {ok}");
            if (!ok)
            {
                problems.Add(what);
            }
        }

        var samples = Path.GetDirectoryName(_firstPdf!)!;
        var folder = Path.Combine(_outDir, "archive");
        if (Directory.Exists(folder))
        {
            foreach (var old in Directory.GetFiles(folder))
            {
                File.Delete(old);
            }
        }

        Directory.CreateDirectory(folder);
        var source = Path.Combine(folder, "quelle.pdf");
        File.Copy(Path.Combine(samples, "pdfa.pdf"), source);
        var original = File.ReadAllBytes(source);
        var target = Path.Combine(folder, "quelle_PDF-A.pdf");
        static bool IsArchive(string path) => ArchiveChecker.CheckFile(File.ReadAllBytes(path), null, CancellationToken.None).Count == 0;

        var (askArchive, confirm, warn, askPassword) = (_window.AskArchive, _window.Confirm, _window.ShowWarning, _window.AskPassword);
        var prompts = new List<ArchivePrompt>();
        var warnings = new List<string>();
        var agree = false;
        _window.AskArchive = p =>
        {
            prompts.Add(p);
            return agree;
        };
        _window.ShowWarning = (_, text) => warnings.Add(text);
        try
        {
            await _window.OpenFileForTestAsync(source);
            Session.Model.Rotate(FirstPage, 90);

            // Canceled: no file, the document as before.
            Check("canceled", !await _window.SaveAsArchiveAsync(target) && !File.Exists(target) && prompts.Count == 1);
            Check("question names losses", prompts[0].Verdict == ArchiveVerdict.WithLosses && prompts[0].Findings.Any(f => f.Issue == ArchiveIssue.Attachments) && prompts[0].Findings.Any(f => f.Issue == ArchiveIssue.FormFields));
            Check("canceled status", _window.StatusForTest.Contains("abgebrochen", StringComparison.Ordinal));

            // The open document itself is refused as the target.
            agree = true;
            Check("own file refused", !await _window.SaveAsArchiveAsync(source) && warnings.Count == 1);

            // Agreed: a checked file, and the document keeps its file and its changes.
            Check("saved", await _window.SaveAsArchiveAsync(target) && IsArchive(target));
            Log($"archive status: \"{_window.StatusForTest}\"");
            Check("document unchanged", Session.IsDirty && Session.FilePath == source && !Session.IsSaving && original.AsSpan().SequenceEqual(File.ReadAllBytes(source)));
            Check("undo still there", Session.Model.CanUndo);

            // Only pictures: nothing without consent.
            var blocked = Path.Combine(folder, "gesperrt.pdf");
            File.Copy(Path.Combine(samples, "pdfa-blocked.pdf"), blocked);
            var pictures = Path.Combine(folder, "gesperrt_PDF-A.pdf");
            await _window.OpenFileForTestAsync(blocked);
            prompts.Clear();
            agree = false;
            Check("pictures refused", !await _window.SaveAsArchiveAsync(pictures) && !File.Exists(pictures) && prompts.Single().Verdict == ArchiveVerdict.OnlyAsPictures);
            agree = true;
            Check("pictures saved", await _window.SaveAsArchiveAsync(pictures) && IsArchive(pictures) && _window.StatusForTest.Contains("als Bilder", StringComparison.Ordinal));

            // Protected: the loss of the protection is asked about before anything else.
            var secret = Path.Combine(folder, "geheim.pdf");
            var open = Path.Combine(folder, "geheim_PDF-A.pdf");
            File.WriteAllBytes(secret, DocumentSaver.Protect(PlainCopy(source, out _), TestPassword, CancellationToken.None));
            _window.AskPassword = _ => TestPassword;
            await _window.OpenFileForTestAsync(secret);
            var questions = new List<string>();
            var answer = false;
            _window.Confirm = (_, text) =>
            {
                questions.Add(text);
                return answer;
            };
            prompts.Clear();
            Check("protected canceled", !await _window.SaveAsArchiveAsync(open) && !File.Exists(open) && prompts.Count == 0 && questions.Single().Contains("erlaubt keinen Passwortschutz", StringComparison.Ordinal));
            answer = true;
            Check("protected saved", await _window.SaveAsArchiveAsync(open) && IsArchive(open) && IsEncrypted(secret, TestPassword) == true);
            Check("nothing left behind", !Directory.EnumerateFiles(folder).Any(f => f.Contains(".~pdfviewer-", StringComparison.Ordinal)));

            Check("enter agrees to losses", new ArchiveDialog(LossesForScreenshot).DefaultButtonForTest.Contains("peichern", StringComparison.Ordinal));
            Check("enter never makes pictures", new ArchiveDialog(BlockedForScreenshot).DefaultButtonForTest == "Abbrechen");
            await CaptureDialogAsync(new ArchiveDialog(LossesForScreenshot), folder, "1-verluste");
            await CaptureDialogAsync(new ArchiveDialog(BlockedForScreenshot), folder, "2-nur-bilder");
        }
        finally
        {
            (_window.AskArchive, _window.Confirm, _window.ShowWarning, _window.AskPassword) = (askArchive, confirm, warn, askPassword);
        }

        Log(problems.Count == 0 ? "archive checks: ok" : "archive checks: FAILED " + string.Join("; ", problems));
    }

    private static ArchivePrompt LossesForScreenshot { get; } = new("bericht.pdf", new[]
    {
        new ArchiveFinding(ArchiveIssue.FontsEmbedded, 1, "Arial"),
        new ArchiveFinding(ArchiveIssue.AnnotationsPrinted, 2),
        new ArchiveFinding(ArchiveIssue.FormFields, 12),
        new ArchiveFinding(ArchiveIssue.Attachments, 1),
        new ArchiveFinding(ArchiveIssue.Scripts, 1),
    });

    private static ArchivePrompt BlockedForScreenshot { get; } = new("plakat.pdf", new[]
    {
        new ArchiveFinding(ArchiveIssue.Attachments, 1),
        new ArchiveFinding(ArchiveIssue.FontNotEmbedded, 2, "Beispielschrift-Bold, Beispielschrift-Regular"),
    });
}
