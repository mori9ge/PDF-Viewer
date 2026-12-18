using PdfViewer.Core.Search;

namespace PdfViewer.Core.Text;

/// <summary>
/// The characters of a page as the text provider extracted them, before any layout (phase J3.2, decision 69): text in
/// content order, a box and metrics per character. The native extraction runs under the PDFium lock and produces only
/// this; the layout runs afterwards on the calling thread, outside the lock (so tile rendering is not blocked by it and
/// several pages can be laid out at once). Both <see cref="PageText"/> (selection, highlights) and the search text of the
/// index come from the same raw data with the same layout, so a hit found in the index has exactly the reading positions
/// the page text gives it later.
/// </summary>
/// <param name="PageIndex">Page index as given by the provider.</param>
/// <param name="Text">Characters in content order.</param>
/// <param name="Boxes">Box per character (<see cref="CharBox.None"/> without geometry).</param>
/// <param name="Metrics">Angle, font size and generated flag per character.</param>
/// <param name="IsScanWithTextLayer">See <see cref="PageText.IsScanWithTextLayer"/>.</param>
public sealed record RawPageText(int PageIndex, string Text, CharBox[] Boxes, CharMetrics[] Metrics, bool IsScanWithTextLayer)
{
    public static RawPageText Empty(int pageIndex) => new(pageIndex, string.Empty, Array.Empty<CharBox>(), Array.Empty<CharMetrics>(), false);

    public int Length => Text.Length;

    /// <summary>The full page text: classification, streams, lines, reading order, paragraphs.</summary>
    public PageText ToPageText(TextLayoutOptions? options = null) =>
        new(PageIndex, Text, Boxes, Metrics, options) { IsScanWithTextLayer = IsScanWithTextLayer };

    /// <summary>
    /// The search text of the page without building a <see cref="PageText"/>: the same layout
    /// (<see cref="TextLayoutBuilder"/>), but nothing the search does not need (paragraphs, line geometry for hit tests).
    /// Equal to <c>SearchablePageText.Build(page, ToPageText(options))</c>.
    /// </summary>
    public SearchablePageText ToSearchText(int page, TextLayoutOptions? options = null)
    {
        if (Length == 0)
        {
            return SearchablePageText.Empty(page);
        }

        var layout = TextLayoutBuilder.Build(Text, Boxes, Metrics, options ?? TextLayoutOptions.Default);
        return SearchablePageText.Build(page, new SearchLayout(Text, Boxes, Metrics, layout));
    }
}

/// <summary>What <see cref="SearchablePageText.Build(int, ISearchLayout)"/> reads of a laid-out page.</summary>
internal interface ISearchLayout
{
    string Text { get; }

    int ExcludedStart { get; }

    bool HasText { get; }

    int CharAt(int readingPosition);

    int StreamIndexOfPosition(int readingPosition);

    int LineIndexOfPosition(int readingPosition);
}

/// <summary>
/// The parts of a <see cref="TextLayout"/> the search needs, with the same lookups as <see cref="PageText"/>
/// (<see cref="PageText.StreamIndexOfPosition"/>, <see cref="PageText.LineIndexOfPosition"/>, <see cref="PageText.HasText"/>).
/// </summary>
internal sealed class SearchLayout : ISearchLayout
{
    private readonly TextLayout _layout;
    private readonly int[] _lineStarts;

    public SearchLayout(string text, CharBox[] boxes, CharMetrics[] metrics, TextLayout layout)
    {
        Text = text;
        _layout = layout;
        _lineStarts = new int[layout.Lines.Length];
        for (var i = 0; i < _lineStarts.Length; i++)
        {
            _lineStarts[i] = layout.Lines[i].Start;
        }

        for (var i = 0; i < text.Length && !HasText; i++)
        {
            HasText = boxes[i].HasBox && !metrics[i].IsGenerated && !layout.Classes[i].IsExcluded() && !char.IsWhiteSpace(text[i]);
        }
    }

    public string Text { get; }

    public int ExcludedStart => _layout.ExcludedStart;

    public bool HasText { get; }

    public int CharAt(int readingPosition) => _layout.ReadingOrder[readingPosition];

    public int StreamIndexOfPosition(int readingPosition)
    {
        foreach (var s in _layout.Streams)
        {
            if (readingPosition >= s.Start && readingPosition < s.End)
            {
                return s.Index;
            }
        }

        return -1;
    }

    public int LineIndexOfPosition(int readingPosition)
    {
        var lines = _layout.Lines.Length;
        if (lines == 0 || (ExcludedStart < Text.Length && readingPosition >= ExcludedStart))
        {
            return -1;
        }

        var idx = Array.BinarySearch(_lineStarts, readingPosition);
        if (idx < 0)
        {
            idx = ~idx - 1;
        }

        return Math.Clamp(idx, 0, lines - 1);
    }
}
