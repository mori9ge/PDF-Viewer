namespace PdfViewer.IntegrationTests;

/// <summary>What a test needs from the machine beyond Windows itself (decision 138).</summary>
public enum TestRequirement
{
    /// <summary>The printer "Microsoft Print to PDF" with a working driver.</summary>
    PdfPrinter,

    /// <summary>A language of Windows OCR (<c>Windows.Media.Ocr</c>).</summary>
    OcrLanguage,

    /// <summary>Windows OCR that reads German: tests that compare recognized German text word by word (decision 141).</summary>
    GermanOcr,

    /// <summary>A session that can show windows (not a service without a visible window station).</summary>
    InteractiveDesktop,

    /// <summary>Git and a working copy (not an unpacked source archive).</summary>
    GitWorkingCopy,

    /// <summary>The right to create symbolic links (developer mode or elevated).</summary>
    SymbolicLinks,

    /// <summary>A writable registry of the current user (HKCU), for keys of the test only (decision 149).</summary>
    UserRegistry,

    /// <summary>PDF workers with all restrictions (app container, job object, own desktop; decision 166).</summary>
    Sandbox,
}

/// <summary>
/// Decides whether a test runs and, if not, why (decision 138): pure logic, the machine is asked by
/// <see cref="TestMachine"/>. A reason is the German text shown next to the skipped test; null means the test runs.
/// </summary>
internal static class TestRequirements
{
    /// <summary>Environment variable that GitHub sets to "true" on its runners.</summary>
    public const string GitHubVariable = "GITHUB_ACTIONS";

    /// <summary>Whether the value of <see cref="GitHubVariable"/> means a GitHub runner.</summary>
    public static bool IsGitHubRunner(string? value) => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>The reason to skip a test that needs <paramref name="requirement"/>, or null if it runs.</summary>
    public static string? SkipReason(TestRequirement requirement, bool available, bool onGitHubRunner) =>
        available ? null : WithPlace(Missing(requirement), onGitHubRunner);

    /// <summary>The first reason of several requirements; later ones are not asked once one is missing.</summary>
    public static string? SkipReason(IEnumerable<TestRequirement> requirements, Func<TestRequirement, bool> isAvailable, bool onGitHubRunner)
    {
        ArgumentNullException.ThrowIfNull(requirements);
        ArgumentNullException.ThrowIfNull(isAvailable);
        foreach (var requirement in requirements)
        {
            if (SkipReason(requirement, isAvailable(requirement), onGitHubRunner) is { } reason)
            {
                return reason;
            }
        }

        return null;
    }

    /// <summary>The reason to skip a test on a generated sample (<c>samples/New-SamplePdfs.ps1</c>) that is not there.</summary>
    public static string? SampleSkipReason(string name, bool exists, bool onGitHubRunner) =>
        exists ? null : WithPlace($"samples/{name} fehlt (erzeugen mit samples/New-SamplePdfs.ps1)", onGitHubRunner);

    /// <summary>
    /// The reason to skip a test that runs only on request: null if <paramref name="variable"/> has the
    /// <paramref name="expected"/> value (any value if that is null).
    /// </summary>
    public static string? OnRequestSkipReason(string variable, string? value, string purpose, string? expected = null)
    {
        var requested = expected is null ? !string.IsNullOrEmpty(value) : value == expected;
        return requested ? null : $"Nur auf Anforderung: {purpose} (Umgebungsvariable {variable}{(expected is null ? string.Empty : "=" + expected)})";
    }

    private static string Missing(TestRequirement requirement) => requirement switch
    {
        TestRequirement.PdfPrinter => "Der Drucker „Microsoft Print to PDF“ ist nicht eingerichtet",
        TestRequirement.OcrLanguage => "Keine OCR-Sprache von Windows installiert",
        TestRequirement.GermanOcr => "Die OCR von Windows liest nicht Deutsch (Sprachpaket Deutsch mit Texterkennung fehlt oder steht im Profil nicht vorn)",
        TestRequirement.InteractiveDesktop => "Keine interaktive Sitzung, Fenster lassen sich nicht anzeigen",
        TestRequirement.GitWorkingCopy => "Git fehlt oder der Ordner ist keine Arbeitskopie",
        TestRequirement.SymbolicLinks => "Kein Recht auf symbolische Links (Entwicklermodus oder erhöhte Rechte nötig)",
        TestRequirement.UserRegistry => "Die Registry des Benutzers (HKCU) ist nicht beschreibbar",
        TestRequirement.Sandbox => "Windows startet den abgeschotteten Leseprozess hier nicht (App-Container, Job Object, eigener Desktop)",
        _ => throw new ArgumentOutOfRangeException(nameof(requirement), requirement, null),
    };

    private static string WithPlace(string reason, bool onGitHubRunner) => onGitHubRunner ? reason + " (GitHub-Runner)" : reason;
}
