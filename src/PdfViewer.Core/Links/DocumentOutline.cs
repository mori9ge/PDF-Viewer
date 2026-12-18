namespace PdfViewer.Core.Links;

/// <summary>One entry of the outline (bookmarks) of a PDF (L5, decision 95).</summary>
/// <param name="Title">The title as shown (trimmed, line breaks as spaces, at most <see cref="OutlineBuilder.MaxTitleLength"/> characters).</param>
/// <param name="Destination">Target page (of the file, 0-based) and position; null if the entry has no usable target.</param>
/// <param name="Level">Depth in the tree, 0 for top-level entries.</param>
/// <param name="Children">The entries below it, in file order.</param>
public sealed record OutlineEntry(string Title, LinkDestination? Destination, int Level, IReadOnlyList<OutlineEntry> Children)
{
    /// <summary>The entry leads to a page of a file with <paramref name="pageCount"/> pages (otherwise it is shown, but not clickable).</summary>
    public bool HasTarget(int pageCount) => Destination is { PageIndex: >= 0 } d && d.PageIndex < pageCount;
}

/// <summary>The outline of one source file; <see cref="Truncated"/> when a limit or a cycle cut it short.</summary>
public sealed record DocumentOutline(int SourceId, IReadOnlyList<OutlineEntry> Roots, int Count, bool Truncated)
{
    public static DocumentOutline Empty(int sourceId) => new(sourceId, Array.Empty<OutlineEntry>(), 0, false);

    /// <summary>The document has a table of contents (the menu entry "Inhaltsverzeichnis" is enabled).</summary>
    public bool HasEntries => Roots.Count > 0;
}

/// <summary>Access to an outline tree of a file (the PDFium bookmarks; tests: synthetic trees).</summary>
/// <typeparam name="TNode">Handle of one bookmark.</typeparam>
public interface IOutlineSource<TNode>
    where TNode : notnull
{
    /// <summary>First child of <paramref name="parent"/>, or of the outline root when null; default when none.</summary>
    TNode? FirstChild(TNode? parent);

    TNode? NextSibling(TNode node);

    /// <summary>A number that is equal for the same bookmark (cycle detection).</summary>
    long Identity(TNode node);

    string Title(TNode node);

    LinkDestination? Destination(TNode node);
}

/// <summary>
/// Reads an outline tree once, in the background, with protection against damaged files: a bookmark reached a second
/// time (a cycle through /First, /Next) ends that branch, at most <see cref="MaxDepth"/> levels and
/// <see cref="MaxEntries"/> entries are read, titles are cut at <see cref="MaxTitleLength"/> characters. The view creates
/// the items of a branch only when it is expanded.
/// </summary>
public static class OutlineBuilder
{
    public const int MaxDepth = 32;
    public const int MaxEntries = 10_000;
    public const int MaxTitleLength = 300;

    public static DocumentOutline Build<TNode>(int sourceId, IOutlineSource<TNode> source, CancellationToken cancellationToken = default)
        where TNode : notnull
    {
        ArgumentNullException.ThrowIfNull(source);
        var seen = new HashSet<long>();
        var count = 0;
        var truncated = false;

        List<OutlineEntry> Level(TNode? parent, int depth)
        {
            var entries = new List<OutlineEntry>();
            if (depth >= MaxDepth)
            {
                truncated |= source.FirstChild(parent) is not null;
                return entries;
            }

            for (var node = source.FirstChild(parent); node is not null; node = source.NextSibling(node))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!seen.Add(source.Identity(node)) || count >= MaxEntries)
                {
                    truncated = true; // a cycle or too many entries
                    break;
                }

                count++;
                var children = Level(node, depth + 1);
                entries.Add(new OutlineEntry(CleanTitle(source.Title(node)), source.Destination(node), depth, children));
            }

            return entries;
        }

        var roots = Level(default, 0);
        return new DocumentOutline(sourceId, roots, count, truncated);
    }

    /// <summary>Line breaks and control characters as spaces, trimmed, cut to <see cref="MaxTitleLength"/>.</summary>
    public static string CleanTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return "(ohne Titel)";
        }

        var chars = title.Select(c => char.IsControl(c) ? ' ' : c).ToArray();
        var clean = string.Join(' ', new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return clean.Length <= MaxTitleLength ? clean : clean[..(MaxTitleLength - 1)] + "…";
    }
}
