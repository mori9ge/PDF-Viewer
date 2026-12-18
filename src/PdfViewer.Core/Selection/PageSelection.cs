namespace PdfViewer.Core.Selection;

/// <summary>
/// Selected pages of the sidebar (display indices). Explorer-like rules:
/// <list type="bullet">
/// <item>Click: only this page; it becomes anchor and focus.</item>
/// <item>Ctrl+Click: toggles the page, keeps the others; anchor and focus move to it.</item>
/// <item>Shift+Click: exactly the range anchor..page (the anchor stays).</item>
/// <item>Ctrl+Shift+Click: adds the range anchor..page to the existing selection.</item>
/// <item>Ctrl+A: all pages.</item>
/// </list>
/// </summary>
public sealed class PageSelection
{
    private readonly SortedSet<int> _selected = new();

    /// <summary>Raised after every change.</summary>
    public event EventHandler? Changed;

    public int PageCount { get; private set; }

    /// <summary>Start of Shift ranges; -1 if none.</summary>
    public int Anchor { get; private set; } = -1;

    /// <summary>Last clicked or keyboard-selected page; -1 if none.</summary>
    public int Focus { get; private set; } = -1;

    /// <summary>Selected pages in ascending order.</summary>
    public IReadOnlyCollection<int> SelectedPages => _selected;

    public int Count => _selected.Count;

    public bool IsEmpty => _selected.Count == 0;

    public bool IsSelected(int page) => _selected.Contains(page);

    /// <summary>Clears the selection for a document with <paramref name="pageCount"/> pages.</summary>
    public void Reset(int pageCount)
    {
        PageCount = Math.Max(0, pageCount);
        _selected.Clear();
        Anchor = -1;
        Focus = -1;
        RaiseChanged();
    }

    public void Click(int page)
    {
        if (!IsValid(page))
        {
            return;
        }

        _selected.Clear();
        _selected.Add(page);
        Anchor = Focus = page;
        RaiseChanged();
    }

    public void ToggleClick(int page)
    {
        if (!IsValid(page))
        {
            return;
        }

        if (!_selected.Remove(page))
        {
            _selected.Add(page);
        }

        Anchor = Focus = page;
        RaiseChanged();
    }

    /// <param name="page">End of the range.</param>
    /// <param name="add">True (Ctrl+Shift) adds the range to the selection, false replaces the selection.</param>
    public void RangeClick(int page, bool add = false)
    {
        if (!IsValid(page))
        {
            return;
        }

        if (Anchor < 0 || Anchor >= PageCount)
        {
            Click(page);
            return;
        }

        if (!add)
        {
            _selected.Clear();
        }

        for (var p = Math.Min(Anchor, page); p <= Math.Max(Anchor, page); p++)
        {
            _selected.Add(p);
        }

        Focus = page;
        RaiseChanged();
    }

    public void SelectAll()
    {
        if (PageCount == 0)
        {
            return;
        }

        _selected.Clear();
        for (var p = 0; p < PageCount; p++)
        {
            _selected.Add(p);
        }

        if (Anchor < 0)
        {
            Anchor = 0;
        }

        Focus = Focus < 0 ? 0 : Focus;
        RaiseChanged();
    }

    /// <summary>Keyboard navigation: like a click, or like Shift+Click with <paramref name="extend"/>.</summary>
    public void MoveFocus(int page, bool extend)
    {
        if (extend)
        {
            RangeClick(page);
        }
        else
        {
            Click(page);
        }
    }

    /// <summary>
    /// Replaces the selection (after an edit: moved, inserted pages) for a new page count. Pages outside the range
    /// are ignored; the focus is clamped.
    /// </summary>
    public void Set(int pageCount, IEnumerable<int> pages, int focus)
    {
        PageCount = Math.Max(0, pageCount);
        _selected.Clear();
        foreach (var p in pages)
        {
            if (IsValid(p))
            {
                _selected.Add(p);
            }
        }

        Focus = PageCount == 0 ? -1 : Math.Clamp(focus, 0, PageCount - 1);
        Anchor = _selected.Count > 0 ? _selected.Min : Focus;
        RaiseChanged();
    }

    /// <summary>Restores a selection as a tab left it (pages, anchor, focus), clamped to <paramref name="pageCount"/>.</summary>
    public void Restore(int pageCount, IEnumerable<int> pages, int anchor, int focus)
    {
        PageCount = Math.Max(0, pageCount);
        _selected.Clear();
        foreach (var p in pages)
        {
            if (IsValid(p))
            {
                _selected.Add(p);
            }
        }

        Anchor = IsValid(anchor) ? anchor : -1;
        Focus = IsValid(focus) ? focus : -1;
        RaiseChanged();
    }

    private bool IsValid(int page) => page >= 0 && page < PageCount;

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
