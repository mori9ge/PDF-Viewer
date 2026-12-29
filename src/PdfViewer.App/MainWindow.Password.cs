using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using PdfViewer.App.Documents;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Security;

namespace PdfViewer.App;

/// <summary>
/// Password protection (L4, decisions 93/94): the password prompt when opening (through <see cref="AskPassword"/>),
/// "Passwortschutz entfernen …" and "Mit Passwort schützen …" in the menu. Both save the current state of the document as
/// a new file by default (suggested names "…_ohne_Passwort.pdf" and "…_geschützt.pdf"); the original is replaced only
/// after an explicit confirmation, atomically (<see cref="Core.IO.AtomicFileWriter"/>), and stays unchanged on errors.
/// Afterwards the tab shows the saved file. Without owner rights (opened with an open password that differs from the
/// owner password) both ask for the owner password first. Passwords are used once and never logged or stored.
/// <para>
/// Protected output (decisions 113/114): every way that writes a document (Ctrl+S, Save As, extract, drag, character
/// table) asks <see cref="ResolveProtectionAsync"/>, which follows <see cref="ProtectionPolicy"/>: protected sources are
/// saved protected by default, with the password the document was opened with; unprotected only with owner rights
/// and a clear question. "Passwortschutz entfernen" and "Ohne Passwortschutz" in the save dialog check owner rights the
/// same way.
/// </para>
/// </summary>
public partial class MainWindow
{
    public static readonly RoutedUICommand RemoveProtectionCommand = new("Passwortschutz entfernen …", nameof(RemoveProtectionCommand), typeof(MainWindow));
    public static readonly RoutedUICommand ProtectCommand = new("Mit Passwort schützen …", nameof(ProtectCommand), typeof(MainWindow));

    /// <summary>Asks for a password (open or owner); null = canceled. The UI test replaces it with recorded answers.</summary>
    internal Func<PasswordRequest, string?> AskPassword { get; set; } = null!;

    /// <summary>Asks for a new password with confirmation; null = canceled. The UI test replaces it.</summary>
    internal Func<NewPasswordRequest, string?> AskNewPassword { get; set; } = null!;

    /// <summary>A yes/no question (title, text), default No. The UI test replaces it.</summary>
    internal Func<string, string, bool> Confirm { get; set; } = null!;

    /// <summary>Saving a protected document: protected (default) or without protection; null = canceled. The UI test replaces it.</summary>
    internal Func<ProtectionPrompt, OutputProtection?> AskProtection { get; set; } = null!;

    private void InitializePassword()
    {
        AskPassword = request => PasswordDialog.Ask(this, request);
        AskNewPassword = request => NewPasswordDialog.Ask(this, request);
        Confirm = (title, text) => ConfirmDialog.Ask(this, title, text); // M7: dialog layout of the app, default No as before
        AskProtection = prompt => ProtectionDialog.Ask(this, prompt);
        CommandBindings.Add(new CommandBinding(RemoveProtectionCommand, (_, _) => RemoveProtectionAsync().Forget("remove protection"), (_, e) => e.CanExecute = _session is { IsEncrypted: true } && !IsSaving));
        CommandBindings.Add(new CommandBinding(ProtectCommand, (_, _) => ProtectAsync().Forget("protect with password"), (_, e) => e.CanExecute = _session is not null && !IsSaving));
    }

    /// <summary>"Passwortschutz entfernen …": saves without encryption (new file by default). True if saved.</summary>
    internal async Task<bool> RemoveProtectionAsync(string? targetOverride = null)
    {
        if (_session is not { IsEncrypted: true } session)
        {
            return false;
        }

        // The menu entry is the decision; owner rights are checked exactly as for "Ohne Passwortschutz" when saving.
        if (await ResolveProtectionAsync(session, ProtectionOperation.SaveAs, requested: OutputProtection.Unprotected) is not { } security)
        {
            return false;
        }

        var target = targetOverride ?? AskTarget(session, "Passwortschutz entfernen – speichern unter", "_ohne_Passwort");
        if (target is null || !ConfirmOverwrite(session, target, "Die Datei ist danach nicht mehr passwortgeschützt."))
        {
            return false;
        }

        var saved = await SaveSessionAsync(session, saveAs: false, target, security);
        if (saved)
        {
            SetStatus($"Passwortschutz entfernt: {Path.GetFileName(target)}");
        }

        return saved;
    }

    /// <summary>"Mit Passwort schützen …": saves with AES-256 (new file by default). True if saved.</summary>
    internal async Task<bool> ProtectAsync(string? targetOverride = null)
    {
        if (_session is not { } session || (session.Protection.IsProtected && !await EnsureOwnerRightsAsync(session)))
        {
            return false;
        }

        var password = AskNewPassword(new NewPasswordRequest(Path.GetFileName(session.FilePath)));
        if (password is null)
        {
            return false;
        }

        var target = targetOverride ?? AskTarget(session, "Mit Passwort schützen – speichern unter", "_geschützt");
        if (target is null || !ConfirmOverwrite(session, target, "Die Datei ist danach mit dem neuen Passwort geschützt."))
        {
            return false;
        }

        var saved = await SaveSessionAsync(session, saveAs: false, target, OutputSecurity.For(ProtectionVerdict.SaveProtected, password));
        password = null; // used once
        if (saved)
        {
            SetStatus($"Mit Passwort geschützt (AES-256): {Path.GetFileName(target)}");
        }

        return saved;
    }

    /// <summary>
    /// How <paramref name="session"/> is written by <paramref name="operation"/> (decisions 113/114), or null if it is
    /// not written (canceled, or blocked with a message). Questions, in this order: the choice protected/unprotected
    /// where <see cref="ProtectionPolicy.OffersChoice"/> says so; the owner password if unprotected was chosen without
    /// owner rights (the same check as "Passwortschutz entfernen"); a yes/no question for a verdict that needs one and
    /// was not already answered in the choice; a new password if the session knows none. Nothing about the document
    /// changes here.
    /// </summary>
    /// <param name="target">The file to be written, if known (the choice says when the protected original is overwritten).</param>
    /// <param name="requested">The output the user already chose by the command itself ("Passwortschutz entfernen");
    /// null = the policy's default, possibly with the choice.</param>
    internal async Task<OutputSecurity?> ResolveProtectionAsync(DocumentSession session, ProtectionOperation operation, string? target = null, OutputProtection? requested = null)
    {
        var state = session.Protection;
        var name = Path.GetFileName(session.FilePath);
        var wanted = requested ?? (operation == ProtectionOperation.Archive ? OutputProtection.Unprotected : ProtectionPolicy.DefaultOutput(state));
        var answered = requested is not null; // the command or the choice below already carried the warning
        if (requested is null && ProtectionPolicy.OffersChoice(state, operation))
        {
            var overwrites = target is not null && SamePath(target, session.FilePath);
            if (AskProtection(new ProtectionPrompt(name, operation, state, overwrites)) is not { } choice)
            {
                SetStatus(CanceledText(operation));
                return null;
            }

            wanted = choice;
            answered = true;
        }

        var verdict = ProtectionPolicy.Decide(state, operation, wanted);
        if (verdict == ProtectionVerdict.Blocked && ProtectionPolicy.CanUnlockWithOwnerPassword(state, operation, wanted) && OwnerPasswordCanUnlock(session))
        {
            if (!await EnsureOwnerRightsAsync(session))
            {
                return null;
            }

            state = state.WithOwnerRights();
            verdict = ProtectionPolicy.Decide(state, operation, wanted);
        }

        switch (verdict)
        {
            case ProtectionVerdict.Blocked:
                SetStatus(CanceledText(operation));
                ShowWarning(BlockedTitle(operation), ProtectionPolicy.BlockedReason(state, operation, wanted));
                return null;
            case ProtectionVerdict.NotProtected:
                return OutputSecurity.NotProtected;
            case ProtectionVerdict.AskUnprotected when operation == ProtectionOperation.Archive:
                if (!Confirm("PDF/A ohne Passwortschutz", $"„{name}“ ist passwortgeschützt. PDF/A erlaubt keinen Passwortschutz: Die neue Datei kann jeder ohne Passwort öffnen und lesen. Das Original bleibt geschützt.\n\nOhne Passwortschutz als PDF/A speichern?"))
                {
                    SetStatus(CanceledText(operation));
                    return null;
                }

                break;
            case ProtectionVerdict.AskUnprotected when !answered:
                if (!Confirm("Ohne Passwortschutz speichern?", $"„{name}“ ist passwortgeschützt. {(operation == ProtectionOperation.TextExport ? "Der Text der Seite wird" : "Die Datei wird")} ohne Passwortschutz gespeichert: Jeder kann sie danach lesen.\n\nOhne Passwortschutz speichern?"))
                {
                    SetStatus(CanceledText(operation));
                    return null;
                }

                break;
            case ProtectionVerdict.AskRightsLost when !answered:
                if (!Confirm("Rechte gehen verloren", $"„{name}“ wurde ohne Besitzer-Rechte geöffnet. Gespeichert wird mit Passwortschutz, aber Einschränkungen der Originaldatei (z. B. Drucken, Kopieren, Ändern) gehen verloren.\n\nTrotzdem speichern?"))
                {
                    SetStatus(CanceledText(operation));
                    return null;
                }

                break;
        }

        if (!ProtectionPolicy.IsEncrypted(verdict))
        {
            return OutputSecurity.For(verdict);
        }

        var password = state.PasswordKnown
            ? session.ProtectionPassword
            : AskNewPassword(new NewPasswordRequest(name, (session.OpenPasswordTooLong
                ? $"Das Passwort, mit dem „{name}“ geöffnet wurde, ist länger als {PasswordRules.MaxBytes} Bytes und wird zum Schützen nicht verwendet (es würde gekürzt). "
                : string.Empty) + $"„{name}“ wird mit Passwortschutz gespeichert (AES-256). Bitte ein Passwort festlegen: Ohne das Passwort lässt sich die Datei nicht mehr öffnen, es kann nicht wiederhergestellt werden."));
        if (string.IsNullOrEmpty(password))
        {
            SetStatus(CanceledText(operation));
            return null;
        }

        return OutputSecurity.For(verdict, password);
    }

    /// <summary>
    /// Owner rights can be proven with one password only for the document's own file: if another (inserted) encrypted
    /// source lacks them, the block stays (decision 113).
    /// </summary>
    private static bool OwnerPasswordCanUnlock(DocumentSession session) =>
        session.Sources.All.All(s => !s.Document.IsEncrypted || s.Document.HasOwnerRights || s.Document == session.FileDocument);

    private static string CanceledText(ProtectionOperation operation) => operation switch
    {
        ProtectionOperation.Extract => "Extrahieren abgebrochen",
        ProtectionOperation.TextExport => "Abgebrochen",
        ProtectionOperation.Archive => ArchiveCanceled,
        _ => "Speichern abgebrochen – die Datei ist unverändert",
    };

    private static string BlockedTitle(ProtectionOperation operation) => operation switch
    {
        ProtectionOperation.Extract => "Seiten extrahieren",
        ProtectionOperation.TextExport => "Zeichentabelle exportieren",
        ProtectionOperation.Archive => ArchiveTitle,
        _ => "Speichern",
    };

    /// <summary>
    /// Owner rights for removing or changing the protection: given when the document was opened with them, else the owner
    /// password is asked for (again after a wrong one) and checked on a second PDFium document in the background.
    /// </summary>
    private async Task<bool> EnsureOwnerRightsAsync(DocumentSession session)
    {
        if (session.FileDocument is not { } document || document.HasOwnerRights)
        {
            return true;
        }

        var retry = false;
        while (true)
        {
            var password = AskPassword(new PasswordRequest(Path.GetFileName(session.FilePath), PasswordPrompt.Owner, retry));
            if (password is null)
            {
                SetStatus("Abgebrochen");
                return false;
            }

            var ok = await Task.Run(() => document.VerifyOwnerPassword(password));
            password = null;
            if (ok)
            {
                return true;
            }

            retry = true;
        }
    }

    /// <summary>"Speichern unter" with a suggested name next to the file; null = canceled.</summary>
    private string? AskTarget(DocumentSession session, string title, string suffix)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = "PDF-Dokumente (*.pdf)|*.pdf",
            FileName = SuggestedName(session.FilePath, suffix),
            InitialDirectory = Path.GetDirectoryName(session.FilePath),
            AddExtension = true,
            DefaultExt = ".pdf",
            OverwritePrompt = true,
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    /// <summary>"bericht.pdf" + "_ohne_Passwort" = "bericht_ohne_Passwort.pdf".</summary>
    internal static string SuggestedName(string filePath, string suffix) =>
        Path.GetFileNameWithoutExtension(filePath) + suffix + ".pdf";

    /// <summary>Writing over the document's own file needs an explicit yes; any other target needs none.</summary>
    private bool ConfirmOverwrite(DocumentSession session, string target, string consequence) =>
        !SamePath(target, session.FilePath)
        || Confirm("Original überschreiben?", $"„{Path.GetFileName(target)}“ ist die geöffnete Originaldatei.\n\n{consequence}\n\nOriginal überschreiben?");

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
}
