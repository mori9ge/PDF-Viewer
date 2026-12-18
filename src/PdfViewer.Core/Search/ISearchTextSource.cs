using PdfViewer.Core.Documents;
using PdfViewer.Core.Text;

namespace PdfViewer.Core.Search;

/// <summary>
/// Where the search gets the text of a document from (phase J2.6). The search itself (<see cref="SearchService"/>) only
/// asks for <see cref="SearchablePageText"/> page by page, so a later search index (texts prepared once in a background
/// job and kept per source page) replaces <see cref="PageTextSearchSource"/> without changing the search, the results or
/// the UI. Implementations are called from a background thread and must be thread-safe.
/// </summary>
public interface ISearchTextSource
{
    /// <summary>Number of displayed pages.</summary>
    int PageCount { get; }

    /// <summary>The searchable text of a displayed page.</summary>
    Task<SearchablePageText> GetPageAsync(int page, CancellationToken cancellationToken);
}

/// <summary>
/// Text source without an index: loads each page text on demand (in the viewer through the session's
/// <c>PageTextCache</c>, which loads in the background, may run OCR and keeps recent texts) and prepares it for searching.
/// </summary>
public sealed class PageTextSearchSource : ISearchTextSource
{
    private readonly Func<int, CancellationToken, Task<PageText>> _loadPage;

    public PageTextSearchSource(int pageCount, Func<int, CancellationToken, Task<PageText>> loadPage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageCount);
        ArgumentNullException.ThrowIfNull(loadPage);
        PageCount = pageCount;
        _loadPage = loadPage;
    }

    public int PageCount { get; }

    public async Task<SearchablePageText> GetPageAsync(int page, CancellationToken cancellationToken)
    {
        var text = await _loadPage(page, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return SearchablePageText.Build(page, text);
    }
}

/// <summary>
/// A text source backed by a search index that may still be growing (phase J3.3, decision 70): pages that are indexed
/// are available at once (<see cref="TryGetIndexed"/>), others arrive later. <see cref="SearchService"/> searches what is
/// there and adds the rest as it is indexed, instead of waiting page by page.
/// </summary>
public interface IIndexedSearchTextSource : ISearchTextSource
{
    /// <summary>Displayed pages already indexed.</summary>
    int IndexedCount { get; }

    /// <summary>Changes whenever pages were indexed.</summary>
    long Version { get; }

    /// <summary>
    /// The text of an indexed page, without waiting; false while it is not indexed yet. <paramref name="provisional"/>: the
    /// text will still be replaced (a scanned page before its OCR, decision 75).
    /// </summary>
    bool TryGetIndexed(int page, out SearchablePageText text, out bool provisional);

    /// <summary>Completes when <see cref="Version"/> differs from <paramref name="version"/>.</summary>
    Task WaitForChangeAsync(long version, CancellationToken cancellationToken);
}

/// <summary>
/// The search text of a document's displayed pages from its <see cref="SearchIndex"/> (decision 69). Takes a snapshot of
/// the page list: displayed page i is the source page <c>pages[i]</c> (any rotation, the index ignores it), so the hits
/// carry displayed page indices while the index stays keyed by source page.
/// </summary>
public sealed class IndexSearchSource : IIndexedSearchTextSource
{
    private readonly IReadOnlyList<PageRef> _pages;
    private readonly SearchIndex _index;
    private readonly Action<int>? _request;

    /// <param name="pages">Displayed pages (snapshot).</param>
    /// <param name="index">The document's index.</param>
    /// <param name="request">Asks the indexer to take a page next (a search waits for it).</param>
    public IndexSearchSource(IReadOnlyList<PageRef> pages, SearchIndex index, Action<int>? request = null)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(index);
        _pages = pages;
        _index = index;
        _request = request;
    }

    public int PageCount => _pages.Count;

    public long Version => _index.Version;

    public int IndexedCount
    {
        get
        {
            var count = 0;
            foreach (var page in _pages)
            {
                if (_index.Contains(page))
                {
                    count++;
                }
            }

            return count;
        }
    }

    public bool TryGetIndexed(int page, out SearchablePageText text) => TryGetIndexed(page, out text, out _);

    public bool TryGetIndexed(int page, out SearchablePageText text, out bool provisional)
    {
        if (page >= 0 && page < _pages.Count && _index.TryGet(_pages[page], out var found, out provisional))
        {
            text = found.ForPage(page);
            return true;
        }

        text = SearchablePageText.Empty(page);
        provisional = false;
        return false;
    }

    public Task WaitForChangeAsync(long version, CancellationToken cancellationToken) => _index.WaitForChangeAsync(version, cancellationToken);

    /// <summary>The page's text; waits until it is indexed (asking the indexer to take it next).</summary>
    public async Task<SearchablePageText> GetPageAsync(int page, CancellationToken cancellationToken)
    {
        if (page < 0 || page >= _pages.Count)
        {
            return SearchablePageText.Empty(page);
        }

        while (true)
        {
            var version = Version;
            if (TryGetIndexed(page, out var text))
            {
                return text;
            }

            _request?.Invoke(page);
            await WaitForChangeAsync(version, cancellationToken).ConfigureAwait(false);
        }
    }
}
