using System.IO;
using System.Security.Cryptography;
using System.Windows;
using PdfViewer.App.Documents;
using PdfViewer.Core.Security;
using PdfViewer.Pdfium;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// L4: password protected PDFs in the real window. The protected test files are made here from <c>links.pdf</c> with the
/// app's own AES-256 code (nothing binary in the repository). The modal dialogs are replaced by recorded answers
/// (<see cref="MainWindow.AskPassword"/>, <see cref="MainWindow.AskNewPassword"/>, <see cref="MainWindow.Confirm"/>); the
/// password dialog itself is shown once without being modal for a screenshot. Passwords never reach the report.
/// <para>
/// Phase Q (decisions 112–116): the choice protected/unprotected (<see cref="MainWindow.AskProtection"/>, recorded);
/// Ctrl+S, Save As, extracting and dragging out keep the protection; the Ctrl+S bypass without owner rights is closed
/// and leaves file, dirty flag and undo history alone; no readable PDF stays in the temp folder; the save dialog has
/// the protected choice selected and focused (screenshot <c>Q-protection-dialog</c>).
/// </para>
/// </summary>
internal sealed partial class UiTest
{
    private const string TestPassword = "Geheim-42ä";
    private const string TestOwner = "Besitzer-7";

    private async Task PasswordScenarioAsync()
    {
        var folder = Path.Combine(_outDir, "password");
        Directory.CreateDirectory(folder);
        var source = Path.Combine(Path.GetDirectoryName(_firstPdf!)!, "links.pdf");
        if (!File.Exists(source))
        {
            source = _firstPdf!;
        }

        var plain = PlainCopy(source, out var pageCount);
        var protectedPath = Path.Combine(folder, "geschuetzt.pdf");
        File.WriteAllBytes(protectedPath, DocumentSaver.Protect(plain, TestPassword, pageCount, CancellationToken.None));
        var ownerPath = Path.Combine(folder, "besitzer.pdf");
        using (var target = new MemoryStream())
        {
            PdfEncryptor.Encrypt(plain, target, Aes256Encryption.Create(TestPassword, TestOwner, -44, RandomNumberGenerator.GetBytes));
            File.WriteAllBytes(ownerPath, target.ToArray());
        }

        // Untouched copies for the manual checklist (README "Passwortschutz"); the scenario changes the others.
        File.Copy(protectedPath, Path.Combine(folder, "manuell-geschuetzt.pdf"), overwrite: true);
        File.Copy(ownerPath, Path.Combine(folder, "manuell-besitzer.pdf"), overwrite: true);

        var (askPassword, askNew, confirm, askProtection) = (_window.AskPassword, _window.AskNewPassword, _window.Confirm, _window.AskProtection);
        var requests = new List<PasswordRequest>();
        var answers = new Queue<string?>();
        var confirmations = new List<string>();
        var confirmAnswer = false;
        var choices = new List<ProtectionPrompt>();
        OutputProtection? choiceAnswer = OutputProtection.Protected;
        _window.AskProtection = p =>
        {
            choices.Add(p);
            return choiceAnswer;
        };
        _window.AskPassword = r =>
        {
            requests.Add(r);
            return answers.Count > 0 ? answers.Dequeue() : null;
        };
        _window.Confirm = (title, _) =>
        {
            confirmations.Add(title);
            return confirmAnswer;
        };
        try
        {
            // The dialog itself: masked, "anzeigen", OK only with input, message after a wrong password.
            ShowPasswordDialogForScreenshot();

            // Wrong password, then the right one: two prompts (the second says "falsch"), then the page is shown.
            answers.Enqueue("falsch-1");
            answers.Enqueue(TestPassword);
            await _window.OpenFileForTestAsync(protectedPath);
            await WaitIdleAsync();
            Log($"password open: prompts {requests.Count} ({string.Join(", ", requests.Select(r => $"{r.Kind}{(r.Retry ? " after wrong password" : string.Empty)}"))}), tab open {Canvas.Session is not null}, pages {Canvas.PageCount}, encrypted {Canvas.Session?.IsEncrypted}, tiles {Canvas.Session?.Tiles.Count}");
            Capture("L4-password-opened");

            // Cancel: nothing opens, no error, no half-loaded tab.
            requests.Clear();
            _window.LastOpenError = null;
            await _window.OpenFileForTestAsync(protectedPath);
            await RenderFrameAsync();
            Log($"password cancel: prompts {requests.Count}, tab open {Canvas.Session is not null}, error \"{_window.LastOpenError}\", status \"{_window.StatusForTest}\"");

            // A damaged file is no password problem.
            requests.Clear();
            var broken = Path.Combine(Path.GetDirectoryName(_firstPdf!)!, "broken.pdf");
            if (File.Exists(broken))
            {
                await _window.OpenFileForTestAsync(broken);
                Log($"password broken.pdf: prompts {requests.Count}, error \"{_window.LastOpenError}\"");
            }

            // Ctrl+S on a protected document (opened with owner rights) saves it protected again, without a question,
            // with the password it was opened with (decision 114).
            answers.Enqueue(TestPassword);
            await _window.OpenFileForTestAsync(protectedPath);
            await WaitIdleAsync();
            var before = File.ReadAllBytes(protectedPath);
            Session.Model.Rotate(FirstPage, 90); // a change, so the save is a real one
            var savedProtected = await _window.SaveAsync(saveAs: false);
            Log($"password Ctrl+S: questions {confirmations.Count + choices.Count}, saved {savedProtected}, file changed {!before.AsSpan().SequenceEqual(File.ReadAllBytes(protectedPath))}, opens without password {OpensWithout(protectedPath)}, encrypted with password {IsEncrypted(protectedPath, TestPassword)}, dirty {Session.Model.IsDirty}, status \"{_window.StatusForTest}\"");

            // "Speichern unter": the choice is offered, protected is the default; cancel writes nothing.
            var saveAsTarget = Path.Combine(folder, "speichern-unter.pdf");
            choiceAnswer = null;
            var canceledSaveAs = await _window.SaveAsync(saveAs: false, saveAsTarget.Replace("speichern-unter", "abgebrochen", StringComparison.Ordinal));
            choiceAnswer = OutputProtection.Protected;
            var savedAs = await _window.SaveAsync(saveAs: true, saveAsTarget);
            Log($"password save as: canceled {!canceledSaveAs} (file {File.Exists(Path.Combine(folder, "abgebrochen.pdf"))}), choices {string.Join(", ", choices.Select(c => $"{c.Operation} owner {c.State.HasOwnerRights} password {c.State.PasswordKnown}"))}, saved {savedAs}, opens without password {OpensWithout(saveAsTarget)}, encrypted with password {IsEncrypted(saveAsTarget, TestPassword)}");
            choices.Clear();

            // "Seiten extrahieren" and dragging out: protected with the document's password; the temp folder holds no
            // readable PDF, and the drag file goes when the drag ends (decision 115).
            choiceAnswer = OutputProtection.Protected;
            var extractTarget = Path.Combine(folder, "extrahiert.pdf");
            var extracted = await _window.ExtractPagesToAsync(Session, FirstPage, extractTarget);
            Log($"password extract: choices {choices.Count}, saved {extracted}, opens without password {OpensWithout(extractTarget)}, pages {PageCountOf(extractTarget, TestPassword)}");
            choices.Clear();
            var dragAllowed = _window.CanExportDraggedPages();
            var dragFile = _window.CreateDragExportFile(FirstPage, new[] { Session.Model.Pages[0] });
            Log($"password drag: allowed {dragAllowed}, file {dragFile is not null}, opens without password {(dragFile is null ? "-" : OpensWithout(dragFile).ToString())}, with password {(dragFile is null ? "-" : IsEncrypted(dragFile, TestPassword)?.ToString())}, readable PDFs in temp {ReadablePdfsInTemp()}");
            Documents.DragExportCleanup.DragEnded(Session.Token, dragFile, dropped: false);
            Log($"password drag ended: file still there {dragFile is not null && File.Exists(dragFile)}, pending {Documents.DragExportCleanup.PendingFor(Session.Token).Count}");

            // Remove the protection into a new file: opens without a password, the original stays protected.
            var unprotected = Path.Combine(folder, MainWindow.SuggestedName(protectedPath, "_ohne_Passwort"));
            var removed = await _window.RemoveProtectionAsync(unprotected);
            Log($"password remove: saved {removed} as \"{Path.GetFileName(unprotected)}\", new file encrypted {IsEncrypted(unprotected, null)}, original still encrypted {IsEncrypted(protectedPath, TestPassword)}, tab encrypted {Canvas.Session?.IsEncrypted}");

            // Protect with a new password into a new file.
            _window.AskNewPassword = _ => "Neu-99!";
            var protectedAgain = Path.Combine(folder, MainWindow.SuggestedName(unprotected, "_geschützt"));
            var protectedOk = await _window.ProtectAsync(protectedAgain);
            Log($"password protect: saved {protectedOk} as \"{Path.GetFileName(protectedAgain)}\", opens without password {OpensWithout(protectedAgain)}, with password {IsEncrypted(protectedAgain, "Neu-99!")}, pages {PageCountOf(protectedAgain, "Neu-99!")} of {pageCount}, tab encrypted {Canvas.Session?.IsEncrypted}");

            // Overwriting the original needs a yes: "Nein" writes nothing.
            confirmations.Clear();
            var overwrite = await _window.RemoveProtectionAsync(protectedAgain);
            Log($"password overwrite original: questions {confirmations.Count}, saved {overwrite}, still encrypted {IsEncrypted(protectedAgain, "Neu-99!")}");

            // Owner password different from the open password: asked for before removing (again after a wrong one).
            requests.Clear();
            answers.Enqueue(TestPassword);
            await _window.OpenFileForTestAsync(ownerPath);
            await WaitIdleAsync();
            answers.Enqueue("falsch-2");
            answers.Enqueue(TestOwner);
            var ownerTarget = Path.Combine(folder, MainWindow.SuggestedName(ownerPath, "_ohne_Passwort"));
            var ownerRemoved = await _window.RemoveProtectionAsync(ownerTarget);
            Log($"password owner: prompts {string.Join(", ", requests.Select(r => $"{r.Kind}{(r.Retry ? " (retry)" : string.Empty)}"))}, removed {ownerRemoved}, new file encrypted {IsEncrypted(ownerTarget, null)}");

            // The bypass of decision 112 is closed: opened with the open password of a file with a different owner
            // password, Ctrl+S and "Ohne Passwortschutz" asks for the owner password like "Passwortschutz entfernen";
            // canceling it writes nothing and leaves page list, dirty flag and undo history alone.
            var ownerCopy = Path.Combine(folder, "besitzer-kopie.pdf");
            File.Copy(ownerPath, ownerCopy, overwrite: true);
            answers.Enqueue(TestPassword);
            await _window.OpenFileForTestAsync(ownerCopy);
            await WaitIdleAsync();
            Session.Model.Rotate(FirstPage, 90);
            var ownerBefore = File.ReadAllBytes(ownerCopy);
            var (undoBefore, dirtyBefore) = (Session.Model.CanUndo, Session.Model.IsDirty);
            requests.Clear();
            choices.Clear();
            choiceAnswer = OutputProtection.Unprotected;
            var bypass = await _window.SaveAsync(saveAs: false);
            Log($"password bypass: choices {choices.Count} (owner rights {choices.LastOrDefault()?.State.HasOwnerRights}), owner prompts {requests.Count(r => r.Kind == PasswordPrompt.Owner)}, saved {bypass}, file unchanged {ownerBefore.AsSpan().SequenceEqual(File.ReadAllBytes(ownerCopy))}, dirty {Session.Model.IsDirty == dirtyBefore}, undo {Session.Model.CanUndo == undoBefore}");

            // Without owner rights a drag offers no file; extracting unprotected is refused with a message.
            var ownerDrag = _window.CanExportDraggedPages();
            Log($"password drag without owner rights: allowed {ownerDrag}, status \"{_window.StatusForTest}\"");

            // Protected without owner rights: the choice carries the warning, then protected with the open password.
            choices.Clear();
            choiceAnswer = OutputProtection.Protected;
            var rightsLost = await _window.SaveAsync(saveAs: false);
            Log($"password rights lost: choices {choices.Count}, saved {rightsLost}, opens without password {OpensWithout(ownerCopy)}, with open password {IsEncrypted(ownerCopy, TestPassword)}, owner rights now {Session.FileDocument?.HasOwnerRights}");

            ShowProtectionDialogForScreenshot();
            Log($"password temp: readable PDFs {ReadablePdfsInTemp()}");

            var report = _report.ToString();
            Log($"password in report: {(report.Contains(TestPassword, StringComparison.Ordinal) || report.Contains(TestOwner, StringComparison.Ordinal) || report.Contains("Neu-99!", StringComparison.Ordinal) ? "FOUND" : "none")}");
        }
        finally
        {
            (_window.AskPassword, _window.AskNewPassword, _window.Confirm, _window.AskProtection) = (askPassword, askNew, confirm, askProtection);
        }
    }

    private void ShowPasswordDialogForScreenshot()
    {
        var dialog = new PasswordDialog(new PasswordRequest("geschuetzt.pdf", PasswordPrompt.Open, Retry: true))
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = 0,
            ShowActivated = false,
        };
        dialog.Show();
        var empty = dialog.StateForTest;
        dialog.TypeForTest("abc", show: false);
        var masked = dialog.StateForTest;
        dialog.UpdateLayout();
        CaptureElement(dialog.Content as FrameworkElement, "L4-password-dialog");
        dialog.TypeForTest("abc", show: true);
        var shown = dialog.StateForTest;
        var shortHint = dialog.HintForTest;

        // Decision 131: a password over 127 bytes (64 umlauts) is not refused when opening, but a note says it is cut.
        dialog.TypeForTest(new string('ä', 64), show: false);
        var longState = dialog.StateForTest;
        var longHint = dialog.HintForTest;
        dialog.UpdateLayout();
        CaptureElement(dialog.Content as FrameworkElement, "T2-password-long-hint");
        dialog.Close();
        Log($"password dialog: OK enabled empty {empty.OkEnabled}, after typing {masked.OkEnabled}, masked {masked.Masked}, shown masked {shown.Masked} length {shown.Length}");
        Log($"password dialog 128 bytes: OK enabled {longState.OkEnabled}, hint for short none {shortHint.Length == 0}, hint {(longHint.Contains("128 Bytes", StringComparison.Ordinal) && longHint.Contains("127", StringComparison.Ordinal) ? "names length and limit" : "MISSING")}");

        var setter = new NewPasswordDialog("geschuetzt.pdf")
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = 0,
            ShowActivated = false,
        };
        setter.Show();
        var tooLong = setter.TypeForTest(new string('ä', 64), new string('ä', 64));
        setter.UpdateLayout();
        CaptureElement(setter.Content as FrameworkElement, "T2-new-password-too-long");
        var fits = setter.TypeForTest(new string('ä', 63), new string('ä', 63));

        // Decision 135: "Passwort anzeigen" keeps both rows and their input; hidden again, both are masked.
        setter.TypeForTest("geheim-1", "geheim-1");
        setter.ShowPasswordForTest(true);
        setter.UpdateLayout();
        var readable = setter.StateForTest("geheim-1", "geheim-1");
        CaptureElement(setter.Content as FrameworkElement, "L4-new-password-shown");
        setter.ShowPasswordForTest(false);
        setter.UpdateLayout();
        var maskedAgain = setter.StateForTest("geheim-1", "geheim-1");
        CaptureElement(setter.Content as FrameworkElement, "L4-new-password-masked-again");
        setter.Close();
        Log($"new password shown and hidden: shown {readable}, hidden {maskedAgain} " +
            $"-> {(readable is (false, true, true, true) && maskedAgain is (true, false, true, true) ? "ok" : "FAILED")}");
        Log($"new password 128 bytes: OK enabled {tooLong.OkEnabled}, message {(tooLong.Message.Contains("höchstens 127 Bytes", StringComparison.Ordinal) ? "names the limit" : "MISSING")}; 126 bytes: OK enabled {fits.OkEnabled}");
    }

    /// <summary>
    /// The save dialog of a protected document without owner rights (both notes visible), shown activated outside the
    /// screen: the protected choice is selected and has the keyboard focus, so Enter saves protected (decision 114).
    /// </summary>
    private void ShowProtectionDialogForScreenshot()
    {
        var dialog = new ProtectionDialog(new ProtectionPrompt("besitzer.pdf", ProtectionOperation.Save, new ProtectionState(true, false, true), OverwritesOriginal: true))
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = 0,
        };
        dialog.Show();
        dialog.Activate();
        dialog.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Input);
        var state = dialog.StateForTest;
        CaptureElement(dialog.Content as FrameworkElement, "Q-protection-dialog");
        dialog.Close();
        Log($"protection dialog: protected selected {state.ProtectedSelected}, focused {state.ProtectedFocused}");
    }

    /// <summary>PDFs below the app's temp folder that open without a password (decision 115: none for protected sources).</summary>
    private static int ReadablePdfsInTemp()
    {
        var root = Core.IO.AppTempFolder.Default.Root;
        if (!Directory.Exists(root))
        {
            return 0;
        }

        return Directory.EnumerateFiles(root, "*.pdf", SearchOption.AllDirectories).Count(OpensWithout);
    }

    /// <summary>The file as PDFium writes it (no encryption, classic cross-reference table).</summary>
    private static byte[] PlainCopy(string path, out int pageCount)
    {
        using var sources = new PdfiumSources();
        var source = sources.Add(PdfiumDocument.Open(path), Path.GetFileName(path), path);
        using var stream = new MemoryStream();
        var pages = sources.PagesOf(source.Id);
        new PdfiumAssembler(sources).Assemble(pages, stream, null, CancellationToken.None);
        pageCount = pages.Count;
        return stream.ToArray();
    }

    private static bool? IsEncrypted(string path, string? password)
    {
        try
        {
            using var document = PdfiumDocument.Open(path, password);
            return document.IsEncrypted;
        }
        catch (PdfOpenException)
        {
            return null;
        }
    }

    private static bool OpensWithout(string path) => IsEncrypted(path, null) is not null;

    private static int PageCountOf(string path, string password)
    {
        using var document = PdfiumDocument.Open(path, password);
        return document.PageCount;
    }
}
