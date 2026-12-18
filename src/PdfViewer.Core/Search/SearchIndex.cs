using System.Collections.Concurrent;
using PdfViewer.Core.Documents;

namespace PdfViewer.Core.Search;

/// <summary>
/// The search index of one document (phase J3.2, decision 69): the search text (<see cref="SearchablePageText"/>, only the
/// normalized text and its position map, no boxes) per source page. Keyed like the page texts by the source page
/// (<see cref="PageRef"/> with rotation 0, <see cref="Key"/>), never by the displayed page number, so reordering, rotating,
/// deleting pages and annotations leave it valid; pages inserted from another document are new keys. The full
/// <see cref="Text.PageText"/> with boxes stays in the page text cache and is only loaded for pages that are shown,
/// selected or jumped to.
/// <para>
/// Size: about 6 bytes per character (2 text, 4 position) plus 2 once a search without case was run (folded text), e.g.
/// 1.8 million characters (450 textbook pages) ≈ 14 MB. That is small against the tile cache (384 MB) and the page text
/// cache (about 75 bytes per character), so there is no LRU limit: the index lives as long as its document's session and
/// is dropped with it.
/// </para>
/// <para>
/// Provisional entries (phase J3.8, decision 75): a scanned page with an OCR text layer is first indexed from that layer
/// (milliseconds), marked provisional, and later replaced by the text with the app's own OCR (about a second per page).
/// Only a final entry is stored on disk or carried over after saving.
/// </para>
/// Thread-safe: workers add pages, searches read them and can wait for new ones (<see cref="WaitForChangeAsync"/>).
/// </summary>
public sealed class SearchIndex
{
    private readonly ConcurrentDictionary<PageRef, Entry> _pages = new();
    private readonly object _gate = new();
    private TaskCompletionSource _changed = NewSignal();
    private long _version;

    /// <summary>Raised on the changing thread after a page was added or its provisional entry became final.</summary>
    public event Action<PageRef>? PageAdded;

    /// <summary>Index key of a page: its source page; the user rotation does not change the text.</summary>
    public static PageRef Key(PageRef page) => page.Rotation == 0 ? page : page with { Rotation = 0 };

    /// <summary>Pages in the index (provisional and final).</summary>
    public int Count => _pages.Count;

    /// <summary>Pages whose entry is final.</summary>
    public int FinalCount => _pages.Values.Count(e => !e.Provisional);

    /// <summary>Increases with every change (pages added, made final or removed).</summary>
    public long Version => Interlocked.Read(ref _version);

    /// <summary>Approximate memory of all entries (see the class remarks).</summary>
    public long EstimatedBytes => _pages.Values.Sum(p => p.Text.EstimatedBytes);

    /// <summary>The page has an entry (provisional or final).</summary>
    public bool Contains(PageRef page) => _pages.ContainsKey(Key(page));

    /// <summary>The page has a final entry (its text will not change any more).</summary>
    public bool IsFinal(PageRef page) => _pages.TryGetValue(Key(page), out var entry) && !entry.Provisional;

    /// <summary>The search text of a source page; its <see cref="SearchablePageText.Page"/> is the source page index.</summary>
    public bool TryGet(PageRef page, out SearchablePageText text) => TryGet(page, out text, out _);

    /// <summary>
    /// The search text of a source page and whether it is provisional (decision 75: a scanned page from the PDF's own text
    /// layer, until the OCR replaces it). Both come from one entry, so they always belong together.
    /// </summary>
    public bool TryGet(PageRef page, out SearchablePageText text, out bool provisional)
    {
        if (_pages.TryGetValue(Key(page), out var found))
        {
            text = found.Text;
            provisional = found.Provisional;
            return true;
        }

        text = SearchablePageText.Empty(page.SourcePageIndex);
        provisional = false;
        return false;
    }

    /// <summary>
    /// Adds the final text of a page. It replaces a provisional entry; an existing final entry stays (the text of a source
    /// page never changes once final). Returns false if nothing changed.
    /// </summary>
    public bool Add(PageRef page, SearchablePageText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var key = Key(page);
        var entry = new Entry(text.ForPage(key.SourcePageIndex), Provisional: false);
        while (true)
        {
            if (_pages.TryAdd(key, entry))
            {
                break;
            }

            if (!_pages.TryGetValue(key, out var existing))
            {
                continue; // removed meanwhile: try to add again
            }

            if (!existing.Provisional)
            {
                return false;
            }

            if (_pages.TryUpdate(key, entry, existing))
            {
                break;
            }
        }

        Changed();
        PageAdded?.Invoke(key);
        return true;
    }

    /// <summary>
    /// Adds a provisional text (decision 75): searchable at once, replaced by <see cref="Add"/> later. Ignored if the page
    /// has an entry already.
    /// </summary>
    public bool AddProvisional(PageRef page, SearchablePageText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var key = Key(page);
        if (!_pages.TryAdd(key, new Entry(text.ForPage(key.SourcePageIndex), Provisional: true)))
        {
            return false;
        }

        Changed();
        PageAdded?.Invoke(key);
        return true;
    }

    /// <summary>Makes a provisional entry final as it is (its final text could not be made, e.g. the OCR failed).</summary>
    public bool MakeFinal(PageRef page) =>
        _pages.TryGetValue(Key(page), out var entry) && entry.Provisional && Add(page, entry.Text);

    /// <summary>
    /// Makes a final entry also available under <paramref name="alias"/> (after saving, see <c>PageTextCache.Alias</c>).
    /// Provisional entries are not carried over: the saved file's page is indexed again.
    /// </summary>
    public bool Alias(PageRef existing, PageRef alias) =>
        _pages.TryGetValue(Key(existing), out var entry) && !entry.Provisional && Add(alias, entry.Text);

    /// <summary>Drops all entries of a source document.</summary>
    public int RemoveSource(int sourceId)
    {
        var removed = 0;
        foreach (var key in _pages.Keys)
        {
            if (key.SourceId == sourceId && _pages.TryRemove(key, out _))
            {
                removed++;
            }
        }

        if (removed > 0)
        {
            Changed();
        }

        return removed;
    }

    /// <summary>Drops everything (the session ends).</summary>
    public void Clear()
    {
        _pages.Clear();
        Changed();
    }

    /// <summary>Completes as soon as <see cref="Version"/> differs from <paramref name="version"/>.</summary>
    public Task WaitForChangeAsync(long version, CancellationToken cancellationToken)
    {
        Task signal;
        lock (_gate)
        {
            if (Version != version)
            {
                return Task.CompletedTask;
            }

            signal = _changed.Task;
        }

        return signal.WaitAsync(cancellationToken);
    }

    private void Changed()
    {
        TaskCompletionSource previous;
        lock (_gate)
        {
            Interlocked.Increment(ref _version);
            previous = _changed;
            _changed = NewSignal();
        }

        previous.TrySetResult();
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed record Entry(SearchablePageText Text, bool Provisional);
}

/// <summary>
/// What the first pass of the index produced for a page (decision 75): its search text, and whether it is provisional
/// (a scanned page from the PDF's own text layer, to be replaced by the OCR text in the second pass).
/// </summary>
public sealed record IndexEntry(SearchablePageText Text, bool Provisional);
