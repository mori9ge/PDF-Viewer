using PdfViewer.Core.Text;

namespace PdfViewer.Core.Search;

/// <summary>A search hit: caret range [Start, End) in the reading order of a page.</summary>
public readonly record struct SearchHit(int Page, int Start, int End);

/// <summary>
/// Full-text search over single <see cref="PageText"/>s (the original API, kept for callers and tests). It uses the
/// same normalization as the document search (<see cref="SearchNormalizer"/>, <see cref="SearchablePageText"/>):
/// line breaks and white space runs count as one space, so phrases that wrap across lines are found; ligatures and
/// protected spaces are normalized; excluded characters (watermarks) are not searched. Highlight rectangles come from
/// the same <see cref="PageText.GetRangeRects"/> logic as the selection. Documents are searched by
/// <see cref="SearchService"/>.
/// </summary>
public static class TextSearch
{
    /// <summary>All (non-overlapping) occurrences of <paramref name="query"/> on page <paramref name="page"/>; excluded characters (watermarks) are not searched.</summary>
    /// <param name="comparison">Only whether the case is ignored counts (any IgnoreCase value) or matched.</param>
    public static List<SearchHit> FindInPage(int page, PageText text, string query, StringComparison comparison = StringComparison.CurrentCultureIgnoreCase)
    {
        var matchCase = comparison is not (StringComparison.CurrentCultureIgnoreCase or StringComparison.InvariantCultureIgnoreCase or StringComparison.OrdinalIgnoreCase);
        var normalized = SearchNormalizer.NormalizeQuery(query, matchCase);
        return normalized.Length == 0 ? new List<SearchHit>() : SearchablePageText.Build(page, text).Find(normalized, matchCase);
    }

    /// <summary>
    /// Searches all pages in order on the calling (background) context, loading page texts through
    /// <paramref name="loadPage"/>. Hits are reported per page as soon as that page is searched.
    /// </summary>
    public static async Task SearchDocumentAsync(
        string query,
        int pageCount,
        Func<int, CancellationToken, Task<PageText>> loadPage,
        Action<int, IReadOnlyList<SearchHit>> onPageSearched,
        CancellationToken cancellationToken,
        StringComparison comparison = StringComparison.CurrentCultureIgnoreCase)
    {
        for (var page = 0; page < pageCount; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var text = await loadPage(page, cancellationToken).ConfigureAwait(false);
            onPageSearched(page, FindInPage(page, text, query, comparison));
        }
    }
}
