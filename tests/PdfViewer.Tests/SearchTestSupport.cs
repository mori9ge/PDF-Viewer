using System.Collections.Concurrent;
using PdfViewer.Core.Search;

namespace PdfViewer.Tests;

/// <summary>A document in memory: one synthetic page per string, optionally held back per page by a gate.</summary>
internal sealed class MemorySearchSource : ISearchTextSource
{
    private readonly SearchablePageText[] _pages;

    public MemorySearchSource(params string[] pages)
    {
        _pages = pages.Select((p, i) => SearchablePageText.Build(i, SyntheticPage.Build(p.Split('\n'), page: i))).ToArray();
    }

    public int PageCount => _pages.Length;

    /// <summary>Awaited before a page is returned (null: none).</summary>
    public Func<int, CancellationToken, Task>? Gate { get; set; }

    /// <summary>Pages requested, in order.</summary>
    public ConcurrentQueue<int> Requested { get; } = new();

    /// <summary>The token of the last request.</summary>
    public CancellationToken LastToken { get; private set; }

    public async Task<SearchablePageText> GetPageAsync(int page, CancellationToken cancellationToken)
    {
        Requested.Enqueue(page);
        LastToken = cancellationToken;
        if (Gate is { } gate)
        {
            await gate(page, cancellationToken).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return _pages[page];
    }
}

/// <summary>The UI thread of a test: posted actions run when the test drains the queue.</summary>
internal sealed class ManualDispatcher
{
    private readonly ConcurrentQueue<Action> _queue = new();

    public void Post(Action action) => _queue.Enqueue(action);

    public int Drain()
    {
        var count = 0;
        while (_queue.TryDequeue(out var action))
        {
            action();
            count++;
        }

        return count;
    }
}

/// <summary>A view that records what the search controller shows.</summary>
internal sealed class RecordingSearchTarget : ISearchTarget
{
    public RecordingSearchTarget(ISearchTextSource? source) => Source = source;

    public ISearchTextSource? Source { get; set; }

    public SearchOrigin Origin { get; set; }

    public SearchResults? Shown { get; private set; }

    public int ShowCalls { get; private set; }

    public List<SearchHit> Revealed { get; } = new();

    public ISearchTextSource? CreateSearchSource() => Source;

    public SearchOrigin GetSearchOrigin() => Origin;

    public void ShowSearchResults(SearchResults? results)
    {
        Shown = results;
        ShowCalls++;
    }

    public void RevealSearchHit(SearchHit hit) => Revealed.Add(hit);
}
