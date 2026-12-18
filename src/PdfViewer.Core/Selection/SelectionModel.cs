using PdfViewer.Core.Text;

namespace PdfViewer.Core.Selection;

/// <summary>
/// Text selection across pages. Anchor stays where the selection started, focus follows the mouse;
/// focus may lie before the anchor (dragging backwards). All operations are cheap and UI-thread safe:
/// geometry is only computed per page on demand via <see cref="GetPageRects"/>.
/// <para>
/// A selection belongs to one text stream (<see cref="Stream"/>, 0 = main stream): on every page its range is
/// clamped to that stream's reading positions, so it never runs into rotated margin text or excluded characters.
/// Selections in other streams stay on their page (the view restricts hit testing accordingly).
/// </para>
/// </summary>
public sealed class SelectionModel
{
    private TextPosition? _anchor;
    private TextPosition? _focus;

    /// <summary>Raised after every change.</summary>
    public event EventHandler? Changed;

    public TextPosition? Anchor => _anchor;
    public TextPosition? Focus => _focus;

    /// <summary>Text stream the selection belongs to (0 = main stream).</summary>
    public int Stream { get; private set; }

    /// <summary>Incremented on every change; lets views cache derived geometry.</summary>
    public int Version { get; private set; }

    public bool IsEmpty => _anchor is null || _focus is null || _anchor == _focus;

    /// <summary>Ordered start (inclusive) and end (exclusive caret) or null.</summary>
    public (TextPosition Start, TextPosition End)? Range
    {
        get
        {
            if (IsEmpty)
            {
                return null;
            }

            var a = _anchor!.Value;
            var f = _focus!.Value;
            return a <= f ? (a, f) : (f, a);
        }
    }

    /// <summary>Starts a new (empty) selection at a caret in a stream, e.g. on mouse down.</summary>
    public void Start(TextPosition position, int stream = 0) => Set(position, position, stream);

    /// <summary>Moves the focus (dragging, Shift+click). Starts a selection if none exists.</summary>
    public void ExtendTo(TextPosition position) => Set(_anchor ?? position, position, Stream);

    /// <summary>Selects the word at a reading position (double click).</summary>
    public void SelectWord(int page, PageText text, int readingPosition)
    {
        var (s, e) = text.GetWordRange(readingPosition);
        Set(new TextPosition(page, s), new TextPosition(page, e), Math.Max(0, text.StreamIndexOfPosition(s)));
    }

    /// <summary>Selects the line at a reading position (triple click).</summary>
    public void SelectLine(int page, PageText text, int readingPosition)
    {
        var (s, e) = text.GetLineRange(readingPosition);
        Set(new TextPosition(page, s), new TextPosition(page, e), Math.Max(0, text.StreamIndexOfPosition(s)));
    }

    /// <summary>Selects the main stream of the whole document (Ctrl+A). Needs no page text to be loaded.</summary>
    public void SelectAll(int pageCount)
    {
        if (pageCount <= 0)
        {
            Clear();
            return;
        }

        Set(new TextPosition(0, 0), new TextPosition(pageCount - 1, TextPosition.EndOfPage), 0);
    }

    public void Clear()
    {
        if (_anchor is null && _focus is null)
        {
            return;
        }

        _anchor = null;
        _focus = null;
        Stream = 0;
        Version++;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Anchor, focus and stream (the selection a tab is left with).</summary>
    public Sessions.SelectionSnapshot Capture() => new(_anchor, _focus, Stream);

    /// <summary>Restores a captured selection (tab activated again; the page list did not change meanwhile).</summary>
    public void Restore(Sessions.SelectionSnapshot snapshot)
    {
        if (snapshot.Anchor is { } anchor && snapshot.Focus is { } focus)
        {
            Set(anchor, focus, snapshot.Stream);
        }
        else
        {
            Clear();
        }
    }

    /// <summary>Whether the selection touches the page at all.</summary>
    public bool IntersectsPage(int page) =>
        Range is { } r && page >= r.Start.Page && page <= r.End.Page;

    /// <summary>
    /// Caret range [start, end) of the selection on a page, clamped to the selection's stream on that page;
    /// null if nothing of the page is selected.
    /// </summary>
    public (int Start, int End)? GetPageRange(int page, PageText text)
    {
        if (Range is not { } r || page < r.Start.Page || page > r.End.Page || Stream >= text.Streams.Count)
        {
            return null;
        }

        var stream = text.Streams[Stream];
        var s = page == r.Start.Page ? r.Start.CharIndex : 0;
        var e = page == r.End.Page ? r.End.CharIndex : int.MaxValue;
        s = Math.Clamp(s, stream.Start, stream.End);
        e = Math.Clamp(e, stream.Start, stream.End);
        return e > s ? (s, e) : null;
    }

    /// <summary>Highlight rectangles on a page in page points: merged per line, not per character.</summary>
    public List<RectD> GetPageRects(int page, PageText text) =>
        GetPageRange(page, text) is { } r ? text.GetRangeRects(r.Start, r.End) : new List<RectD>();

    private void Set(TextPosition anchor, TextPosition focus, int stream)
    {
        if (_anchor == anchor && _focus == focus && Stream == stream)
        {
            return;
        }

        _anchor = anchor;
        _focus = focus;
        Stream = stream;
        Version++;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
