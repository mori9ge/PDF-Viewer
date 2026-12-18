using System.Globalization;

namespace PdfViewer.Core.Search;

/// <summary>Text of the hit counter in the search popup (phase J2.4): "3 / 27", "10.000+", "Keine Treffer".</summary>
public static class SearchStatus
{
    /// <summary>German digit grouping ("10.000"), independent of the system culture, like the rest of the UI.</summary>
    private static readonly NumberFormatInfo GermanNumbers = new() { NumberGroupSeparator = ".", NumberDecimalSeparator = ",", NumberDecimalDigits = 0 };

    public const string NoMatches = "Keine Treffer";
    public const string Searching = "Suche …";
    public const string TooShort = "Mindestens 2 Zeichen";

    /// <summary>A count with German grouping; "+" when the hit limit cut the search off.</summary>
    public static string FormatCount(int count, bool limitReached) =>
        count.ToString("N0", GermanNumbers) + (limitReached ? "+" : string.Empty);

    /// <summary>
    /// The counter for the query in the field and the results shown: empty without a query, a hint below
    /// <see cref="SearchController.MinQueryLength"/> characters, "Suche …" until the first hit, then "current / count"
    /// (" …" while the search still runs), "Keine Treffer" when a complete search found nothing.
    /// </summary>
    public static string Format(string query, SearchResults? results, bool running)
    {
        var length = SearchNormalizer.NormalizeQuery(query, matchCase: true).Length;
        if (length == 0)
        {
            return string.Empty;
        }

        if (length < SearchController.MinQueryLength)
        {
            return TooShort;
        }

        if (results is null || results.Count == 0)
        {
            if (results is { IsComplete: true })
            {
                return NoMatches;
            }

            // Every page searched, some only in a provisional text (decision 75): nothing so far, but not final.
            return results is not null && running && results.HasProvisional && !results.WaitingForIndex && results.PagesSearched >= results.PageCount
                ? NoMatches + Provisional
                : Searching;
        }

        // While pages still wait for the background index more hits may come: "3 / 27+" (decision 70). Hits from
        // provisional texts of scanned pages may still change with the OCR: "3 / 27 (vorläufig)" (decision 75).
        var current = results.CurrentIndex >= 0 ? (results.CurrentIndex + 1).ToString("N0", GermanNumbers) : "–";
        var waiting = running && results.WaitingForIndex;
        var provisional = running && !waiting && results.HasProvisional;
        var suffix = provisional ? Provisional : running && !results.IsComplete && !waiting ? " …" : string.Empty;
        return $"{current} / {FormatCount(results.Count, results.LimitReached || waiting)}{suffix}"; // M7: "3 / 27"
    }

    /// <summary>Appended while hits come from provisional texts (scanned pages before their OCR, decision 75).</summary>
    public const string Provisional = " (vorläufig)";

    /// <summary>
    /// Progress of the background index in the status bar, deliberately inconspicuous: "Index wird erstellt 37 %"
    /// (decision 75; the share of pages with their final text).
    /// </summary>
    public static string FormatIndexProgress(int percent) =>
        string.Create(CultureInfo.InvariantCulture, $"Index wird erstellt {Math.Clamp(percent, 0, 99)} %");

    /// <summary>The field turns red: a complete search for a valid query found nothing.</summary>
    public static bool IsNoMatch(string query, SearchResults? results) =>
        results is { IsComplete: true, Count: 0 } && SearchNormalizer.NormalizeQuery(query, matchCase: true).Length >= SearchController.MinQueryLength;
}
