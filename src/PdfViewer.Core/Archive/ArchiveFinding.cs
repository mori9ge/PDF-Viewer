namespace PdfViewer.Core.Archive;

/// <summary>What the conversion to PDF/A does to a document, or why it cannot be done. The numbers are part of the worker protocol.</summary>
public enum ArchiveIssue : byte
{
    // Converted: looks and works as before.
    FontsEmbedded = 0,
    FontsRepaired = 1,
    CmykDefined = 2,

    // Changed: still there, but not quite as before.
    AnnotationsPrinted = 10,
    AnnotationsWithoutLook = 11,
    HiddenAnnotations = 12,
    LayersNotAutomatic = 13,
    PrintSettings = 14,
    Overprinting = 15,
    BlendingInRgb = 16,
    ColorProfileReplaced = 17,
    PictureSmoothing = 18,

    // Removed.
    FormFields = 30,
    Signatures = 31,
    Attachments = 32,
    Scripts = 33,
    Actions = 34,
    Multimedia = 35,
    ExtraMetadata = 36,
    AlternatePictures = 37,

    /// <summary>The document consists of pages of several files, or not of all pages (known to the app, not to the worker).</summary>
    Rearranged = 38,

    // Blocked: no faithful conversion.
    FontNotEmbedded = 50,
    FontDamaged = 51,
    GlyphsMissing = 52,
    FontWidths = 53,
    FontEntries = 54,
    FontNotCheckable = 55,
    XfaForm = 56,
    ContentDamaged = 57,
    ContentLimits = 58,
    ColorSpace = 59,
    SpotColors = 60,
    Jpeg2000 = 61,
    Picture = 62,
    PageSize = 63,
    Structure = 64,
    Transparency = 65,
    TooLarge = 66,

    // Only the check of a finished file finds these: the conversion always takes care of them.
    Marking = 80,
    OutputProfile = 81,
    AnnotationRules = 82,
    ForbiddenContent = 83,
    FileFormat = 84,
}

/// <summary>What an <see cref="ArchiveIssue"/> means for the user.</summary>
public enum ArchiveEffect
{
    Converted,
    Changed,
    Removed,
    Blocked,
}

/// <param name="Count">How many of them there are (at least 1).</param>
/// <param name="Detail">Names of fonts, separated by commas; else empty.</param>
public sealed record ArchiveFinding(ArchiveIssue Issue, int Count, string Detail = "");

/// <summary>What can become of a document.</summary>
public enum ArchiveVerdict
{
    /// <summary>Nothing is lost or changed: written without a question.</summary>
    Faithful,

    /// <summary>The user has to agree with what is changed or removed.</summary>
    WithLosses,

    /// <summary>Only as pictures of the pages, and only if the user wants that.</summary>
    OnlyAsPictures,

    /// <summary>Not at all: pictures would not show the document either.</summary>
    Impossible,
}

/// <summary>
/// Decides what a conversion to PDF/A means for the user (decision 191) and says it in words. The conversion reports what it did
/// (<see cref="ArchiveFinding"/>); nothing is judged anywhere else.
/// </summary>
public static class ArchivePolicy
{
    /// <summary>Longest text of names in a finding.</summary>
    public const int MaxDetail = 200;

    public static ArchiveEffect EffectOf(ArchiveIssue issue) => issue switch
    {
        <= ArchiveIssue.CmykDefined => ArchiveEffect.Converted,
        <= ArchiveIssue.PictureSmoothing => ArchiveEffect.Changed,
        <= ArchiveIssue.Rearranged => ArchiveEffect.Removed,
        _ => ArchiveEffect.Blocked,
    };

    public static ArchiveVerdict Decide(IReadOnlyList<ArchiveFinding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);
        var worst = findings.Count == 0 ? ArchiveEffect.Converted : findings.Max(f => EffectOf(f.Issue));
        if (findings.Any(f => f.Issue is ArchiveIssue.XfaForm or ArchiveIssue.TooLarge))
        {
            return ArchiveVerdict.Impossible;
        }

        return worst switch
        {
            ArchiveEffect.Converted => ArchiveVerdict.Faithful,
            ArchiveEffect.Blocked => ArchiveVerdict.OnlyAsPictures,
            _ => ArchiveVerdict.WithLosses,
        };
    }

    /// <summary>The findings with this effect in the order they are shown.</summary>
    public static IEnumerable<ArchiveFinding> Of(IReadOnlyList<ArchiveFinding> findings, ArchiveEffect effect) =>
        findings.Where(f => EffectOf(f.Issue) == effect).OrderBy(f => f.Issue);

    /// <summary>One sentence for the user.</summary>
    public static string Describe(ArchiveFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        var n = finding.Count;
        var fonts = finding.Detail.Length == 0 ? "eine Schrift" : (finding.Detail.Contains(',', StringComparison.Ordinal) ? "die Schriften " : "die Schrift ") + finding.Detail;
        var subject = char.ToUpperInvariant(fonts[0]) + fonts[1..];
        var several = finding.Detail.Contains(',', StringComparison.Ordinal);
        return finding.Issue switch
        {
            ArchiveIssue.FontsEmbedded => $"{subject} {(several ? "werden" : "wird")} eingebettet.",
            ArchiveIssue.FontsRepaired => $"Angaben zu {(finding.Detail.Length == 0 ? "einer Schrift" : (several ? "den Schriften " : "der Schrift ") + finding.Detail)} werden berichtigt.",
            ArchiveIssue.CmykDefined => "CMYK-Farben bekommen ein Farbprofil, das der Anzeige in diesem Programm entspricht.",
            ArchiveIssue.AnnotationsPrinted => n == 1 ? "Eine Anmerkung, die bisher nur auf dem Bildschirm stand, wird künftig mitgedruckt." : $"{n} Anmerkungen, die bisher nur auf dem Bildschirm standen, werden künftig mitgedruckt.",
            ArchiveIssue.AnnotationsWithoutLook => n == 1 ? "Eine Anmerkung hat in der Datei kein Aussehen (z. B. Linie oder Stempel). Ihr Text bleibt, zu sehen ist sie nicht." : $"{n} Anmerkungen haben in der Datei kein Aussehen (z. B. Linien oder Stempel). Ihr Text bleibt, zu sehen sind sie nicht.",
            ArchiveIssue.HiddenAnnotations => n == 1 ? "Eine ausgeblendete Anmerkung lässt sich nicht mehr einblenden." : $"{n} ausgeblendete Anmerkungen lassen sich nicht mehr einblenden.",
            ArchiveIssue.LayersNotAutomatic => "Ebenen schalten sich beim Drucken oder Zoomen nicht mehr von selbst um.",
            ArchiveIssue.PrintSettings => "Einstellungen für Druckmaschinen (Raster, Druckkennlinien) werden entfernt.",
            ArchiveIssue.Overprinting => "Überdruckende CMYK-Farben werden im Druck vereinfacht.",
            ArchiveIssue.BlendingInRgb => "Durchscheinende Bereiche werden in RGB statt in CMYK gemischt, wie in der Anzeige dieses Programms.",
            ArchiveIssue.ColorProfileReplaced => n == 1 ? "Ein beschädigtes Farbprofil wird durch die Standardfarben ersetzt." : $"{n} beschädigte Farbprofile werden durch die Standardfarben ersetzt.",
            ArchiveIssue.PictureSmoothing => n == 1 ? "Ein Bild wird beim Vergrößern nicht mehr geglättet." : $"{n} Bilder werden beim Vergrößern nicht mehr geglättet.",
            ArchiveIssue.FormFields => n == 1 ? "Ein Formularfeld wird zu festem Inhalt und lässt sich nicht mehr ausfüllen." : $"{n} Formularfelder werden zu festem Inhalt und lassen sich nicht mehr ausfüllen.",
            ArchiveIssue.Signatures => n == 1 ? "Eine digitale Signatur geht verloren; zu sehen bleibt nur ihr Bild." : $"{n} digitale Signaturen gehen verloren; zu sehen bleiben nur ihre Bilder.",
            ArchiveIssue.Attachments => n == 1 ? "Eine angehängte Datei wird entfernt." : $"{n} angehängte Dateien werden entfernt.",
            ArchiveIssue.Scripts => "JavaScript wird entfernt.",
            ArchiveIssue.Actions => "Nicht erlaubte Aktionen (z. B. Programme starten, Ebenen umschalten) werden entfernt.",
            ArchiveIssue.Multimedia => n == 1 ? "Ein Video-, Ton- oder 3D-Inhalt wird entfernt." : $"{n} Video-, Ton- oder 3D-Inhalte werden entfernt.",
            ArchiveIssue.ExtraMetadata => "Zusätzliche Metadaten werden entfernt. Titel, Verfasser, Thema, Stichwörter und Daten bleiben.",
            ArchiveIssue.AlternatePictures => "Alternative Fassungen von Bildern werden entfernt.",
            ArchiveIssue.Rearranged => "Das Dokument ist aus einzelnen Seiten zusammengestellt. Lesezeichen, Anhänge und Dokumentangaben der ursprünglichen Dateien sind nicht oder nur teilweise enthalten.",
            ArchiveIssue.FontNotEmbedded => $"{subject} {(several ? "sind" : "ist")} nicht eingebettet, und auf diesem Rechner {(several ? "gibt es keine passenden" : "gibt es keine passende")}.",
            ArchiveIssue.FontDamaged => $"{subject} {(several ? "sind" : "ist")} in der Datei beschädigt.",
            ArchiveIssue.GlyphsMissing => $"Der eingebetteten Schrift fehlen Zeichen, die im Dokument vorkommen{Names(finding)}.",
            ArchiveIssue.FontWidths => $"Die Zeichenbreiten in Dokument und Schrift widersprechen sich{Names(finding)}.",
            ArchiveIssue.FontEntries => $"Die Angaben zur Schrift sind unvollständig oder widersprüchlich{Names(finding)}.",
            ArchiveIssue.FontNotCheckable => $"Ob die Schrift vollständig eingebettet ist, kann das Programm nicht prüfen{Names(finding)}.",
            ArchiveIssue.XfaForm => "Das Dokument ist ein dynamisches XFA-Formular; seine Seiten entstehen erst in anderen Programmen.",
            ArchiveIssue.ContentDamaged => "Der Inhalt mindestens einer Seite ist fehlerhaft.",
            ArchiveIssue.ContentLimits => "Der Inhalt überschreitet Grenzen, die PDF/A festlegt.",
            ArchiveIssue.ColorSpace => "Ein Farbraum ist ungültig oder in PDF/A nicht erlaubt.",
            ArchiveIssue.SpotColors => "Dieselbe Sonderfarbe ist im Dokument unterschiedlich festgelegt.",
            ArchiveIssue.Jpeg2000 => "Ein JPEG-2000-Bild nutzt eine Form, die PDF/A nicht erlaubt.",
            ArchiveIssue.Picture => "Ein Bild nutzt eine Form, die PDF/A nicht erlaubt.",
            ArchiveIssue.PageSize => "Mindestens eine Seite ist kleiner als 1 mm oder größer als 5 m.",
            ArchiveIssue.Structure => "Der Aufbau der Datei ist beschädigt oder verweist auf Daten außerhalb.",
            ArchiveIssue.Transparency => "Eine Mischart für durchscheinende Bereiche ist unbekannt.",
            ArchiveIssue.TooLarge => "Das Dokument ist für die Umwandlung zu groß.",
            ArchiveIssue.Marking => "Die Kennzeichnung als PDF/A fehlt oder ist falsch.",
            ArchiveIssue.OutputProfile => "Das Farbprofil für die Ausgabe fehlt oder ist ungültig.",
            ArchiveIssue.AnnotationRules => "Eine Anmerkung hat unerlaubte Eigenschaften.",
            ArchiveIssue.ForbiddenContent => "Die Datei enthält noch Inhalte, die PDF/A verbietet.",
            _ => "Der Aufbau der geschriebenen Datei ist fehlerhaft.",
        };
    }

    private static string Names(ArchiveFinding finding) => finding.Detail.Length == 0 ? string.Empty : $" ({finding.Detail})";
}

/// <summary>Collects findings; the same issue is counted, its names are listed once.</summary>
internal sealed class ArchiveFindings
{
    private readonly SortedDictionary<ArchiveIssue, (int Count, SortedSet<string> Names)> _items = new();

    public bool IsBlocked => _items.Keys.Any(i => ArchivePolicy.EffectOf(i) == ArchiveEffect.Blocked);

    public void Add(ArchiveIssue issue, string name = "", int count = 1)
    {
        if (!_items.TryGetValue(issue, out var item))
        {
            item = (0, new SortedSet<string>(StringComparer.Ordinal));
        }

        if (name.Length > 0)
        {
            item.Names.Add(name);
        }

        _items[issue] = (item.Count + count, item.Names);
    }

    public IReadOnlyList<ArchiveFinding> ToList() => _items.Select(i => new ArchiveFinding(i.Key, i.Value.Count, Join(i.Value.Names))).ToList();

    private static string Join(SortedSet<string> names)
    {
        var text = string.Join(", ", names);
        return text.Length <= ArchivePolicy.MaxDetail ? text : text[..(ArchivePolicy.MaxDetail - 1)] + "…";
    }
}
