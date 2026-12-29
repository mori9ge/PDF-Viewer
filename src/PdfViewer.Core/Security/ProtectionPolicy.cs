namespace PdfViewer.Core.Security;

/// <summary>A way the pages of a document reach the disk (decision 113).</summary>
public enum ProtectionOperation
{
    /// <summary>Ctrl+S into the document's own file (also "Speichern" when a tab or window closes).</summary>
    Save,

    /// <summary>"Speichern unter", "Passwortschutz entfernen", "Mit Passwort schützen".</summary>
    SaveAs,

    /// <summary>"Seiten extrahieren": selected pages into a new file.</summary>
    Extract,

    /// <summary>Pages dragged out of the sidebar (Explorer, another window): no question is possible during the gesture.</summary>
    Drag,

    /// <summary>Page text written as a file (character table, diagnosis): never encrypted.</summary>
    TextExport,

    /// <summary>"Als PDF/A speichern": PDF/A allows no encryption (decision 190).</summary>
    Archive,
}

/// <summary>What the user asks for: the file protected with a password, or without protection.</summary>
public enum OutputProtection
{
    Protected,
    Unprotected,
}

/// <summary>The answer of <see cref="ProtectionPolicy.Decide"/> (decision 113).</summary>
public enum ProtectionVerdict
{
    /// <summary>No source is protected: written without protection and without a question, as always.</summary>
    NotProtected,

    /// <summary>
    /// "Geschützt speichern" (the default for protected sources): encrypted with AES-256, with the password the document
    /// was opened with, or a new one if none is known (<see cref="ProtectionPolicy.NeedsNewPassword"/>).
    /// </summary>
    SaveProtected,

    /// <summary>
    /// "Nachfragen: ungeschützt" (owner rights only): written without protection after a clear warning that anyone can
    /// open the file.
    /// </summary>
    AskUnprotected,

    /// <summary>
    /// "Nachfragen: Rechte gehen verloren" (protected, without owner rights): encrypted, but the app's encryption grants
    /// every permission and has no separate owner password, so the restrictions of the original are lost.
    /// </summary>
    AskRightsLost,

    /// <summary>"Blockiert": never written like this (<see cref="ProtectionPolicy.BlockedReason"/> says why).</summary>
    Blocked,
}

/// <summary>The protection of one source document of a session.</summary>
/// <param name="IsMain">The source is the document's own file (the one opened, or the one last saved).</param>
/// <param name="IsEncrypted">The file is encrypted.</param>
/// <param name="HasOwnerRights">Opened with owner rights (see <c>PdfiumDocument.HasOwnerRights</c>).</param>
/// <param name="HasPassword">Opened with a non-empty password, which can protect the output again.</param>
public readonly record struct SourceProtection(bool IsMain, bool IsEncrypted, bool HasOwnerRights, bool HasPassword);

/// <summary>The protection of a document's output, combined from its sources by <see cref="Of"/>.</summary>
/// <param name="IsProtected">The output counts as protected.</param>
/// <param name="HasOwnerRights">Every protected source was opened with owner rights.</param>
/// <param name="PasswordKnown">The session knows a password to protect the output again (the main source's).</param>
public readonly record struct ProtectionState(bool IsProtected, bool HasOwnerRights, bool PasswordKnown)
{
    /// <summary>No protected source.</summary>
    public static ProtectionState None { get; } = new(false, true, false);

    /// <summary>
    /// The conservative rule for several sources (decision 113): the output is protected if the main source <b>or any</b>
    /// other source of the document is encrypted, whichever pages are written (pages of a protected source can be
    /// anywhere in the page list, and a source stays part of the document until it is saved). Owner rights only if every
    /// encrypted source was opened with them. The password is only known from an encrypted main source; protected
    /// output without it needs a new password.
    /// </summary>
    public static ProtectionState Of(IEnumerable<SourceProtection> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var isProtected = false;
        var ownerRights = true;
        var passwordKnown = false;
        foreach (var source in sources)
        {
            if (!source.IsEncrypted)
            {
                continue;
            }

            isProtected = true;
            ownerRights &= source.HasOwnerRights;
            passwordKnown |= source.IsMain && source.HasPassword;
        }

        return isProtected ? new ProtectionState(true, ownerRights, passwordKnown) : None;
    }

    /// <summary>After the owner password was checked (<c>VerifyOwnerPassword</c>): the same state with owner rights.</summary>
    public ProtectionState WithOwnerRights() => this with { HasOwnerRights = true };
}

/// <summary>
/// Decides how a document is written to disk when its sources are password protected (decision 113), without WPF or
/// PDFium: protected is the default, unprotected needs owner rights and a clear question, and an unprotected file of a
/// document opened without owner rights is never written. The app asks and writes; this only decides.
/// </summary>
public static class ProtectionPolicy
{
    /// <summary>What a save offers first: protected for protected sources, otherwise as before.</summary>
    public static OutputProtection DefaultOutput(ProtectionState state) =>
        state.IsProtected ? OutputProtection.Protected : OutputProtection.Unprotected;

    /// <summary>The output cannot be protected, whatever is asked for: always the question, and only with owner rights.</summary>
    public static bool IsNeverEncrypted(ProtectionOperation operation) => operation is ProtectionOperation.TextExport or ProtectionOperation.Archive;

    /// <summary>The verdict for <paramref name="requested"/> output of <paramref name="operation"/>.</summary>
    public static ProtectionVerdict Decide(ProtectionState state, ProtectionOperation operation, OutputProtection requested)
    {
        if (IsNeverEncrypted(operation))
        {
            requested = OutputProtection.Unprotected; // a text file has no encryption, a PDF/A must not have one
        }

        if (!state.IsProtected)
        {
            return requested == OutputProtection.Protected ? ProtectionVerdict.SaveProtected : ProtectionVerdict.NotProtected;
        }

        if (requested == OutputProtection.Protected)
        {
            if (operation == ProtectionOperation.Drag)
            {
                // No question and no password prompt in the middle of a drag: only what needs neither.
                return state.HasOwnerRights && state.PasswordKnown ? ProtectionVerdict.SaveProtected : ProtectionVerdict.Blocked;
            }

            return state.HasOwnerRights ? ProtectionVerdict.SaveProtected : ProtectionVerdict.AskRightsLost;
        }

        // Unprotected output of protected sources: never without owner rights, never without a question.
        return state.HasOwnerRights && operation != ProtectionOperation.Drag ? ProtectionVerdict.AskUnprotected : ProtectionVerdict.Blocked;
    }

    /// <summary>The verdict asks the user before anything is written.</summary>
    public static bool IsQuestion(ProtectionVerdict verdict) =>
        verdict is ProtectionVerdict.AskUnprotected or ProtectionVerdict.AskRightsLost;

    /// <summary>The output is encrypted.</summary>
    public static bool IsEncrypted(ProtectionVerdict verdict) =>
        verdict is ProtectionVerdict.SaveProtected or ProtectionVerdict.AskRightsLost;

    /// <summary>Encrypted output for which the session knows no password: the user sets a new one first.</summary>
    public static bool NeedsNewPassword(ProtectionState state, ProtectionVerdict verdict) =>
        IsEncrypted(verdict) && !state.PasswordKnown;

    /// <summary>
    /// The save dialog offers the choice "geschützt / ohne Passwortschutz" (default protected): always for "Speichern
    /// unter" and "Seiten extrahieren" of protected sources; for Ctrl+S only if the default needs a question or a new
    /// password (otherwise Ctrl+S simply saves protected). Never for a drag (no dialog during the gesture) or a text
    /// export (it asks with <see cref="ProtectionVerdict.AskUnprotected"/> itself).
    /// </summary>
    public static bool OffersChoice(ProtectionState state, ProtectionOperation operation)
    {
        if (!state.IsProtected)
        {
            return false;
        }

        return operation switch
        {
            ProtectionOperation.Save => Decide(state, operation, OutputProtection.Protected) != ProtectionVerdict.SaveProtected || !state.PasswordKnown,
            ProtectionOperation.SaveAs or ProtectionOperation.Extract => true,
            _ => false,
        };
    }

    /// <summary>
    /// A <see cref="ProtectionVerdict.Blocked"/> that the owner password lifts: unprotected output asked for without owner
    /// rights (not in a drag). The app then asks for the owner password, the same check as "Passwortschutz entfernen",
    /// and decides again with <see cref="ProtectionState.WithOwnerRights"/>.
    /// </summary>
    public static bool CanUnlockWithOwnerPassword(ProtectionState state, ProtectionOperation operation, OutputProtection requested) =>
        state.IsProtected && !state.HasOwnerRights && requested == OutputProtection.Unprotected
        && operation is not ProtectionOperation.Drag
        && Decide(state.WithOwnerRights(), operation, requested) == ProtectionVerdict.AskUnprotected;

    /// <summary>A German sentence for the user why <see cref="ProtectionVerdict.Blocked"/> came out (empty otherwise).</summary>
    public static string BlockedReason(ProtectionState state, ProtectionOperation operation, OutputProtection requested)
    {
        if (Decide(state, operation, requested) != ProtectionVerdict.Blocked)
        {
            return string.Empty;
        }

        if (operation == ProtectionOperation.Drag)
        {
            return !state.HasOwnerRights
                ? "Das Dokument wurde ohne Besitzer-Rechte geöffnet: Seiten lassen sich nicht herausziehen. Bitte „Seiten extrahieren“ verwenden."
                : requested == OutputProtection.Unprotected
                    ? "Seiten eines geschützten Dokuments werden beim Ziehen nur geschützt bereitgestellt."
                    : "Das Dokument ist geschützt, aber ohne Passwort geöffnet: Gezogene Seiten ließen sich nicht schützen. Bitte „Seiten extrahieren“ verwenden und dort ein Passwort festlegen.";
        }

        return operation == ProtectionOperation.TextExport
            ? "Das Dokument ist geschützt und wurde ohne Besitzer-Rechte geöffnet: Sein Text wird nicht ungeschützt gespeichert."
            : "Das Dokument wurde ohne Besitzer-Rechte geöffnet. Ohne Passwortschutz speichern geht nur mit dem Besitzer-Passwort.";
    }
}
