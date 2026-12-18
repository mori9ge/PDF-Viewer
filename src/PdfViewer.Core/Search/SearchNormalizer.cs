using System.Text;

namespace PdfViewer.Core.Search;

/// <summary>
/// Normalization shared by the query and the searched page text (phase J2.5), so both sides compare in the same form:
/// <list type="bullet">
/// <item>Ligatures (ﬀ ﬁ ﬂ ﬃ ﬄ ﬅ ﬆ, Ĳ ĳ) are expanded to their letters: "ﬁnden" is found by "finden" and vice versa.</item>
/// <item>White space of any kind (spaces, protected spaces U+00A0/U+202F/U+2007, tabs, line breaks, control characters)
/// and runs of it count as one space, so phrases wrapping across lines are found.</item>
/// <item>Invisible format characters (zero-width space, joiners, BOM) are dropped.</item>
/// <item>Soft hyphens read as '-'; PDFium's line-end marker U+0002 (a control character) counts as space.</item>
/// <item>Without "Groß-/Kleinschreibung beachten" every character is folded with <see cref="char.ToLowerInvariant"/>;
/// folding is one character to one character, so the position map of the text stays valid.</item>
/// </list>
/// </summary>
public static class SearchNormalizer
{
    /// <summary>Put between two text streams of a page: never part of a query, so no hit spans two streams.</summary>
    public const char StreamSeparator = (char)0xFFFF;

    /// <summary>The expansion of a ligature, or null for every other character.</summary>
    public static string? Ligature(char c) => c switch
    {
        (char)0xFB00 => "ff",
        (char)0xFB01 => "fi",
        (char)0xFB02 => "fl",
        (char)0xFB03 => "ffi",
        (char)0xFB04 => "ffl",
        (char)0xFB05 => "st",
        (char)0xFB06 => "st",
        (char)0x0132 => "IJ",
        (char)0x0133 => "ij",
        _ => null,
    };

    /// <summary>White space for the search: any Unicode space (incl. protected spaces), line breaks, control characters.</summary>
    public static bool IsSpace(char c) => char.IsWhiteSpace(c) || char.IsControl(c);

    /// <summary>Invisible characters that are dropped (zero-width space, non-joiner, joiner, word joiner, BOM).</summary>
    public static bool IsIgnored(char c) => c is (char)0x200B or (char)0x200C or (char)0x200D or (char)0x2060 or (char)0xFEFF;

    /// <summary>Character as it is compared (soft hyphen as hyphen); ligatures and spaces are handled by the callers.</summary>
    public static char Map(char c) => c == (char)0x00AD ? '-' : c;

    /// <summary>Case folding when the case is not to be matched.</summary>
    public static char Fold(char c) => char.ToLowerInvariant(c);

    /// <summary>Folds a whole normalized string (one character per character).</summary>
    public static string Fold(string s)
    {
        return string.Create(s.Length, s, static (span, source) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                span[i] = Fold(source[i]);
            }
        });
    }

    /// <summary>
    /// The query in the form it is searched: normalized like the page text, trimmed, and folded unless
    /// <paramref name="matchCase"/>. An empty result means "nothing to search".
    /// </summary>
    public static string NormalizeQuery(string? query, bool matchCase)
    {
        if (string.IsNullOrEmpty(query))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(query.Length);
        foreach (var c in query)
        {
            if (IsIgnored(c) || c == StreamSeparator)
            {
                continue;
            }

            if (IsSpace(c))
            {
                if (sb.Length > 0 && sb[^1] != ' ')
                {
                    sb.Append(' ');
                }

                continue;
            }

            if (Ligature(c) is { } expansion)
            {
                sb.Append(expansion);
            }
            else
            {
                sb.Append(Map(c));
            }
        }

        if (sb.Length > 0 && sb[^1] == ' ')
        {
            sb.Length--;
        }

        var normalized = sb.ToString();
        return matchCase ? normalized : Fold(normalized);
    }
}
