namespace PdfViewer.Core.Settings;

/// <summary>
/// Which category ("Reiter") of the settings window is shown: data-driven over a list of page keys, selectable by key or
/// with the arrow keys (no wrap-around, Home/End), and remembered (the last chosen key opens next time; an unknown or
/// removed key falls back to the first page). The window shows what this says; the rules are tested here.
/// </summary>
public sealed class SettingsPageSelection
{
    private readonly IReadOnlyList<string> _pages;

    public SettingsPageSelection(IReadOnlyList<string> pages, string? remembered)
    {
        if (pages.Count == 0)
        {
            throw new ArgumentException("Mindestens eine Seite ist nötig.", nameof(pages));
        }

        _pages = pages;
        Index = IndexOf(remembered) is var i and >= 0 ? i : 0;
    }

    /// <summary>Raised when another page was selected.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<string> Pages => _pages;

    public int Index { get; private set; }

    public string Current => _pages[Index];

    /// <summary>Selects a page by key; false (and no change) for an unknown key.</summary>
    public bool Select(string key)
    {
        var i = IndexOf(key);
        return i >= 0 && SelectAt(i);
    }

    /// <summary>Selects a page by index (clamped). Returns whether something was selected.</summary>
    public bool SelectAt(int index)
    {
        index = Math.Clamp(index, 0, _pages.Count - 1);
        if (index != Index)
        {
            Index = index;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return true;
    }

    /// <summary>Arrow down / right: the next page, the last one stays.</summary>
    public bool Next() => SelectAt(Index + 1);

    /// <summary>Arrow up / left: the previous page, the first one stays.</summary>
    public bool Previous() => SelectAt(Index - 1);

    public bool First() => SelectAt(0);

    public bool Last() => SelectAt(_pages.Count - 1);

    private int IndexOf(string? key)
    {
        for (var i = 0; i < _pages.Count; i++)
        {
            if (string.Equals(_pages[i], key, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
