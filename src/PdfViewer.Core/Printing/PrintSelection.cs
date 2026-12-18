using PdfViewer.Core.Documents;

namespace PdfViewer.Core.Printing;

/// <summary>Which pages the print dialog prints.</summary>
public enum PrintRangeKind
{
    All,
    CurrentPage,

    /// <summary>The pages selected in the sidebar (only offered when there is a selection).</summary>
    SelectedPages,

    /// <summary>Pages typed as ranges ("1-3, 5, 8-"), see <see cref="PrintRangeParser"/>.</summary>
    Custom,
}

/// <summary>Odd or even pages only, by their page number in the document (1, 3, 5 … are odd).</summary>
public enum PageParity
{
    All,
    Odd,
    Even,
}

/// <summary>Result of <see cref="PrintSelection.Resolve"/>.</summary>
/// <param name="PageIndices">0-based indices of the displayed pages, in print order (duplicates possible).</param>
/// <param name="Error">German message for the user, or null.</param>
/// <param name="ErrorPosition">Position of the error in the range text (1-based), 0 if the error is not in the text.</param>
public sealed record PrintSelectionResult(IReadOnlyList<int> PageIndices, string? Error = null, int ErrorPosition = 0)
{
    public bool IsValid => Error is null;

    /// <summary>The pages to print as <see cref="PageRef"/>s of the given page list (a snapshot).</summary>
    public IReadOnlyList<PageRef> ToPageRefs(IReadOnlyList<PageRef> pages) => PageIndices.Select(i => pages[i]).ToList();

    /// <summary>1-based page numbers (for the job name).</summary>
    public IReadOnlyList<int> PageNumbers => PageIndices.Select(i => i + 1).ToList();
}

/// <summary>
/// The page range of a print job: range kind, typed ranges, odd/even, reversed. <see cref="Resolve"/> turns it into the
/// ordered list of displayed pages. Order of application: range (in its own order), then odd/even by page number, then
/// reversing.
/// </summary>
public sealed record PrintSelection(
    PrintRangeKind Kind = PrintRangeKind.All,
    string CustomRange = "",
    PageParity Parity = PageParity.All,
    bool Reverse = false,
    DuplicateMode Duplicates = DuplicateMode.Keep)
{
    /// <param name="pageCount">Displayed pages of the document.</param>
    /// <param name="currentPage">0-based index of the page shown in the main view.</param>
    /// <param name="selectedPages">0-based indices selected in the sidebar (any order).</param>
    public PrintSelectionResult Resolve(int pageCount, int currentPage, IReadOnlyCollection<int> selectedPages)
    {
        if (pageCount <= 0)
        {
            return new PrintSelectionResult(Array.Empty<int>(), "Es ist kein Dokument geöffnet.");
        }

        IReadOnlyList<int> pages;
        switch (Kind)
        {
            case PrintRangeKind.CurrentPage:
                pages = new[] { Math.Clamp(currentPage, 0, pageCount - 1) };
                break;
            case PrintRangeKind.SelectedPages:
                pages = selectedPages.Where(p => p >= 0 && p < pageCount).Distinct().Order().ToList();
                if (pages.Count == 0)
                {
                    return new PrintSelectionResult(Array.Empty<int>(), "In der Seitenleiste sind keine Seiten ausgewählt.");
                }

                break;
            case PrintRangeKind.Custom:
                var parsed = PrintRangeParser.Parse(CustomRange, pageCount, Duplicates);
                if (!parsed.IsValid)
                {
                    return new PrintSelectionResult(Array.Empty<int>(), parsed.Error, parsed.ErrorPosition);
                }

                pages = parsed.Pages.Select(p => p - 1).ToList();
                break;
            default:
                pages = Enumerable.Range(0, pageCount).ToList();
                break;
        }

        if (Parity != PageParity.All)
        {
            var odd = Parity == PageParity.Odd;
            pages = pages.Where(i => (i % 2 == 0) == odd).ToList(); // index 0 = page 1 (odd)
            if (pages.Count == 0)
            {
                return new PrintSelectionResult(Array.Empty<int>(), odd ? "Im gewählten Bereich gibt es keine ungeraden Seiten." : "Im gewählten Bereich gibt es keine geraden Seiten.");
            }
        }

        if (Reverse)
        {
            pages = pages.Reverse().ToList();
        }

        return new PrintSelectionResult(pages);
    }
}
