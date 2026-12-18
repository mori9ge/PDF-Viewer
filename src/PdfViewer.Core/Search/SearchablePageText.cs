using System.Text;
using PdfViewer.Core.Text;

namespace PdfViewer.Core.Search;

/// <summary>
/// The text of one page prepared for searching (phase J2.5): the reading-order text without excluded characters
/// (watermarks, logos, duplicates: everything from <see cref="PageText.ExcludedStart"/> on), normalized with
/// <see cref="SearchNormalizer"/>, and for every character of it the reading position in the <see cref="PageText"/> it
/// came from. Hits map back to caret ranges of the page text, so their rectangles come from the same line logic as the
/// selection (<see cref="PageText.GetRangeRects"/>). Line breaks count as one space; text streams (main text, rotated
/// margin text, margin labels) are separated by <see cref="SearchNormalizer.StreamSeparator"/>, so a hit never spans two
/// streams. Immutable and thread-safe.
/// <para>
/// The search index (phase J3.2, decision 69) keeps one per source page: the content (text, positions, folded text) does
/// not depend on where the page is displayed, <see cref="ForPage"/> gives it the displayed page index of its hits without
/// copying. It is built either from a <see cref="PageText"/> or, without one, directly from the raw characters
/// (<see cref="RawPageText.ToSearchText"/>) with the same layout.
/// </para>
/// <para>
/// Position map (normalized index ↔ page text): <see cref="PositionAt"/> gives the reading position of a normalized
/// character, <see cref="CharIndexAt"/> the character index (content order, as PDFium delivered it) through the page
/// text's reading order, <see cref="IndexOfPosition"/> the way back. Both letters of an expanded ligature map to the
/// ligature; a run of white space maps to its first character; the space put in for a line break maps to the last
/// character of the line before; characters without a box (spaces PDFium generated) are part of the line they follow.
/// Positions never decrease along the normalized text.
/// </para>
/// </summary>
public sealed class SearchablePageText
{
    private readonly Content _content;

    /// <param name="page">Displayed page index of the hits.</param>
    /// <param name="text">Normalized text (not case folded).</param>
    /// <param name="positions">Reading position in the page text for every character of <paramref name="text"/>.</param>
    public SearchablePageText(int page, string text, int[] positions)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(positions);
        if (positions.Length != text.Length)
        {
            throw new ArgumentException("One position per character is required.", nameof(positions));
        }

        Page = page;
        _content = new Content(text, positions);
    }

    private SearchablePageText(int page, Content content)
    {
        Page = page;
        _content = content;
    }

    public int Page { get; }

    /// <summary>Normalized text (case kept).</summary>
    public string Text => _content.Text;

    /// <summary>Case-folded <see cref="Text"/>, built on first use (shared by all <see cref="ForPage"/> views).</summary>
    public string FoldedText => _content.Folded;

    /// <summary>Approximate memory of the content: text, positions and (once built) the folded text.</summary>
    public long EstimatedBytes => (Text.Length * 6L) + (_content.HasFolded ? Text.Length * 2L : 0) + 64;

    public static SearchablePageText Empty(int page) => new(page, string.Empty, Array.Empty<int>());

    /// <summary>The same content for another displayed page index (no copy).</summary>
    public SearchablePageText ForPage(int page) => page == Page ? this : new SearchablePageText(page, _content);

    /// <summary>Reading position of a character of <see cref="Text"/>.</summary>
    public int PositionAt(int index) => _content.Positions[index];

    /// <summary>Character index (content order) in <paramref name="pageText"/> of a character of <see cref="Text"/>.</summary>
    public int CharIndexAt(int index, PageText pageText)
    {
        ArgumentNullException.ThrowIfNull(pageText);
        return pageText.CharAt(_content.Positions[index]);
    }

    /// <summary>
    /// The first character of <see cref="Text"/> whose reading position is at or after <paramref name="readingPosition"/>
    /// (<see cref="Text"/>.Length if none): where a caret position of the page text lies in the normalized text.
    /// </summary>
    public int IndexOfPosition(int readingPosition)
    {
        var positions = _content.Positions;
        int lo = 0, hi = positions.Length;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (positions[mid] < readingPosition)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    /// <summary>Prepares a page text for searching; <paramref name="page"/> is the displayed page index of the hits.</summary>
    public static SearchablePageText Build(int page, PageText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Build(page, (ISearchLayout)text);
    }

    /// <summary>Prepares a laid-out page (a <see cref="PageText"/> or the layout alone) for searching.</summary>
    internal static SearchablePageText Build(int page, ISearchLayout text)
    {
        if (!text.HasText)
        {
            return Empty(page);
        }

        var end = text.ExcludedStart;
        var sb = new StringBuilder(end);
        var map = new List<int>(end);
        var currentLine = -1;
        var currentStream = -1;
        for (var p = 0; p < end; p++)
        {
            var c = text.Text[text.CharAt(p)];
            var stream = text.StreamIndexOfPosition(p);
            var line = text.LineIndexOfPosition(p);
            var newStream = stream != currentStream && currentStream >= 0;
            var newLine = line != currentLine && currentLine >= 0;
            currentStream = stream;
            currentLine = line;

            if (newStream)
            {
                TrimSpace(sb, map);
                if (sb.Length > 0)
                {
                    sb.Append(SearchNormalizer.StreamSeparator);
                    map.Add(p - 1);
                }
            }
            else if (newLine)
            {
                AppendSpace(sb, map, p - 1);
            }

            if (SearchNormalizer.IsIgnored(c))
            {
                continue;
            }

            if (SearchNormalizer.IsSpace(c))
            {
                AppendSpace(sb, map, p);
                continue;
            }

            if (SearchNormalizer.Ligature(c) is { } expansion)
            {
                foreach (var e in expansion)
                {
                    sb.Append(e);
                    map.Add(p);
                }
            }
            else
            {
                sb.Append(SearchNormalizer.Map(c));
                map.Add(p);
            }
        }

        return new SearchablePageText(page, sb.ToString(), map.ToArray());
    }

    /// <summary>
    /// All non-overlapping occurrences of an already normalized query (<see cref="SearchNormalizer.NormalizeQuery"/>
    /// with the same <paramref name="matchCase"/>), at most <paramref name="maxHits"/>, in reading order.
    /// </summary>
    public List<SearchHit> Find(string normalizedQuery, bool matchCase, int maxHits = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(normalizedQuery);
        var hits = new List<SearchHit>();
        if (normalizedQuery.Length == 0 || Text.Length == 0 || maxHits <= 0)
        {
            return hits;
        }

        var haystack = matchCase ? Text : FoldedText;
        var positions = _content.Positions;
        var index = 0;
        while (index <= haystack.Length - normalizedQuery.Length)
        {
            var found = haystack.IndexOf(normalizedQuery, index, StringComparison.Ordinal);
            if (found < 0)
            {
                break;
            }

            var last = found + normalizedQuery.Length - 1;
            hits.Add(new SearchHit(Page, positions[found], positions[last] + 1));
            if (hits.Count >= maxHits)
            {
                break;
            }

            index = found + normalizedQuery.Length;
        }

        return hits;
    }

    private static void AppendSpace(StringBuilder sb, List<int> map, int position)
    {
        if (sb.Length > 0 && sb[^1] != ' ' && sb[^1] != SearchNormalizer.StreamSeparator)
        {
            sb.Append(' ');
            map.Add(position);
        }
    }

    private static void TrimSpace(StringBuilder sb, List<int> map)
    {
        if (sb.Length > 0 && sb[^1] == ' ')
        {
            sb.Length--;
            map.RemoveAt(map.Count - 1);
        }
    }

    /// <summary>The page-independent part, shared by all views of one page.</summary>
    private sealed class Content(string text, int[] positions)
    {
        private string? _folded;

        public string Text { get; } = text;

        public int[] Positions { get; } = positions;

        public bool HasFolded => Volatile.Read(ref _folded) is not null;

        public string Folded
        {
            get
            {
                var folded = Volatile.Read(ref _folded);
                if (folded is null)
                {
                    folded = SearchNormalizer.Fold(Text);
                    Interlocked.CompareExchange(ref _folded, folded, null);
                }

                return folded;
            }
        }
    }
}
