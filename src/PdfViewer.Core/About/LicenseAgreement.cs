namespace PdfViewer.Core.About;

/// <summary>
/// The license terms every user agrees to before the first use (decision 156). Section 2.a(ii) of the Windows SDK license
/// requires distributors and external end users of Microsoft.Windows.SDK.NET.dll to "agree to terms that protect it at
/// least as much as this agreement"; a notice alone is no agreement, and neither Velopack's Setup.exe nor the portable
/// archive has a license page. So the program asks once per Windows user at its first start, in every way it reaches
/// the user (setup, portable archive, a copy from someone else), and again whenever <see cref="CurrentVersion"/> rises.
/// The terms take over the protections of the SDK license that concern the file (scope of license, distribution
/// restrictions, export, warranty and liability) and point to the full Microsoft text in the licenses folder.
/// </summary>
public static class LicenseAgreement
{
    /// <summary>
    /// Version of <see cref="Paragraphs"/>. Raise it with every change of the terms (also when a Windows SDK update
    /// brings other Microsoft terms): users who agreed to an older version are asked again at the next start.
    /// </summary>
    public const int CurrentVersion = 1;

    /// <summary>Window title and heading of the dialog.</summary>
    public const string Title = "Lizenzbedingungen";

    /// <summary>Text above the terms.</summary>
    public const string Introduction = "Bitte lesen Sie die Lizenzbedingungen. Um PDF-Viewer zu benutzen, müssen Sie ihnen zustimmen.";

    /// <summary>The check box the user ticks before "Zustimmen und starten" is enabled (an explicit act of consent).</summary>
    public const string ConsentLabel = "Ich habe die Lizenzbedingungen gelesen und stimme ihnen zu.";

    /// <summary>The button that records the consent and starts the program.</summary>
    public const string AcceptButton = "_Zustimmen und starten";

    /// <summary>The button (also Esc and the close button) that ends the program without consent.</summary>
    public const string DeclineButton = "_Ablehnen und beenden";

    /// <summary>The link that shows the full Microsoft license terms.</summary>
    public const string MicrosoftTermsLink = "Microsoft-Lizenzbedingungen des Windows SDK anzeigen";

    /// <summary>Path of the Microsoft terms below the licenses folder (one of <see cref="ThirdPartyLicenses.Files"/>).</summary>
    public const string MicrosoftTermsPath = "windows-sdk/sdk_license.rtf";

    /// <summary>The terms, paragraph by paragraph (version <see cref="CurrentVersion"/>).</summary>
    public static IReadOnlyList<string> Paragraphs { get; } = new[]
    {
        "1. PDF-Viewer",
        "PDF-Viewer steht unter der MIT-Lizenz (Datei LICENSE neben PdfViewer.exe). Die mitgelieferten Komponenten anderer Hersteller stehen unter ihren eigenen Lizenzen; deren Texte liegen im Ordner „licenses“ neben PdfViewer.exe und unter Menü → „Über PDF-Viewer“ → „Lizenzen von Drittanbietern“.",
        "2. Microsoft.Windows.SDK.NET.dll",
        "PDF-Viewer enthält für die Texterkennung die Datei Microsoft.Windows.SDK.NET.dll aus dem Windows SDK von Microsoft. Für diese Datei gilt nicht die MIT-Lizenz, sondern die folgenden Bedingungen. Sie gelten zusätzlich zu den Microsoft-Lizenzbedingungen des Windows SDK (Ordner „licenses/windows-sdk“). Rechte, die Ihnen das anwendbare Recht zwingend gewährt, bleiben unberührt.",
        "a) Die Datei wird lizenziert, nicht verkauft. Sie dürfen sie nur als Teil von PDF-Viewer und nur unter Microsoft Windows benutzen. Microsoft behält alle Rechte, die hier nicht ausdrücklich eingeräumt werden.",
        "b) Sie dürfen die Datei nicht verändern, technische Beschränkungen in ihr nicht umgehen und sie nicht zurückentwickeln, dekompilieren oder disassemblieren, außer soweit das anwendbare Recht dies trotz dieser Einschränkung ausdrücklich erlaubt.",
        "c) Sie dürfen Urheberrechts-, Marken- und Patenthinweise in der Datei nicht entfernen oder ändern.",
        "d) Sie dürfen die Datei nicht einzeln veröffentlichen, damit andere sie kopieren, nicht vermieten, verleasen oder verleihen und nicht für kommerzielle Software-Hosting-Dienste verwenden.",
        "e) Weitergeben dürfen Sie die Datei nur unverändert als Teil von PDF-Viewer und nur zusammen mit diesen Bedingungen. Wer PDF-Viewer von Ihnen erhält, muss diesen Bedingungen ebenfalls zustimmen.",
        "f) Sie halten alle für die Datei geltenden Export- und Ausfuhrbestimmungen ein (www.microsoft.com/exporting).",
        "g) Die Datei wird „wie besehen“ bereitgestellt. Weder Microsoft noch der Herausgeber von PDF-Viewer übernimmt eine Gewährleistung oder leistet Support für sie; eine Haftung besteht nur, soweit das anwendbare Recht sie zwingend vorsieht.",
        "3. Zustimmung",
        "Mit „Zustimmen und starten“ bestätigen Sie, dass Sie diese Bedingungen gelesen haben und ihnen zustimmen. Ohne Zustimmung wird PDF-Viewer beendet; Sie können es dann deinstallieren bzw. den Programmordner löschen.",
    };

    /// <summary>The terms as one text (paragraphs separated by empty lines).</summary>
    public static string Text => string.Join(Environment.NewLine + Environment.NewLine, Paragraphs);

    /// <summary>Whether the version the user agreed to (0: never) covers the current terms.</summary>
    public static bool IsAccepted(int acceptedVersion) => acceptedVersion >= CurrentVersion;
}
