using PdfViewer.Core.Security;

namespace PdfViewer.App.Documents;

/// <summary>
/// How one save, extract or drag export is written (decision 114): without encryption, or with AES-256 and a password.
/// Made only from a <see cref="ProtectionVerdict"/> of <see cref="ProtectionPolicy"/>, so a writer cannot drop the
/// protection of a document without a decision. The password stays in memory for the one write; <see cref="ToString"/>
/// never shows it.
/// </summary>
internal sealed class OutputSecurity
{
    private OutputSecurity(ProtectionVerdict verdict, string? password)
    {
        Verdict = verdict;
        Password = password;
    }

    /// <summary>Unprotected sources: written as always.</summary>
    public static OutputSecurity NotProtected { get; } = new(ProtectionVerdict.NotProtected, null);

    public ProtectionVerdict Verdict { get; }

    /// <summary>Encrypt with this password; null = no encryption.</summary>
    internal string? Password { get; }

    public bool IsEncrypted => Password is not null;

    /// <summary>
    /// The way of writing for <paramref name="verdict"/>: encrypted verdicts need a password, the others none;
    /// <see cref="ProtectionVerdict.Blocked"/> is never written.
    /// </summary>
    /// <exception cref="InvalidOperationException">The verdict and the password do not fit.</exception>
    public static OutputSecurity For(ProtectionVerdict verdict, string? password = null)
    {
        if (verdict == ProtectionVerdict.Blocked)
        {
            throw new InvalidOperationException("Diese Ausgabe ist nicht erlaubt.");
        }

        if (ProtectionPolicy.IsEncrypted(verdict) != !string.IsNullOrEmpty(password))
        {
            throw new InvalidOperationException(ProtectionPolicy.IsEncrypted(verdict) ? "Für die geschützte Ausgabe fehlt ein Passwort." : "Eine ungeschützte Ausgabe hat kein Passwort.");
        }

        return verdict == ProtectionVerdict.NotProtected ? NotProtected : new OutputSecurity(verdict, password);
    }

    /// <summary>
    /// Refuses to write a protected document without a decision (<see cref="NotProtected"/> for protected sources):
    /// the last check in every writer, after the questions.
    /// </summary>
    public void EnsureFits(ProtectionState state)
    {
        if (state.IsProtected && Verdict == ProtectionVerdict.NotProtected)
        {
            throw new InvalidOperationException("Das Dokument ist passwortgeschützt; ohne Entscheidung wird es nicht ungeschützt gespeichert.");
        }
    }

    public override string ToString() => IsEncrypted ? $"{Verdict}, AES-256" : $"{Verdict}, unencrypted";
}
