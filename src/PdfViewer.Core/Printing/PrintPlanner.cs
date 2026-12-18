using System.Globalization;

namespace PdfViewer.Core.Printing;

/// <summary>Options of a print plan besides the page range.</summary>
/// <param name="Layout">Scaling, orientation, centering.</param>
/// <param name="Copies">Number of copies (1..999).</param>
/// <param name="Collate">Sort copies (1, 2, 3, 1, 2, 3) instead of 1, 1, 2, 2, 3, 3.</param>
/// <param name="Duplex">Both sides of the sheet.</param>
/// <param name="CopiesByDriver">The driver makes the copies (and collates them); otherwise the plan repeats the sides (<see cref="PrintCopies"/>).</param>
/// <param name="PagesPerSheet">N-up: 1, 2, 4, 6 or 9 pages per side.</param>
/// <param name="NUp">Order and look of N-up sides.</param>
public sealed record PrintPlanOptions(
    PrintLayoutOptions Layout,
    int Copies = 1,
    bool Collate = true,
    bool Duplex = false,
    bool CopiesByDriver = true,
    int PagesPerSheet = 1,
    NUpOptions? NUp = null);

/// <summary>A page on a printed side.</summary>
/// <param name="Position">Index into the list of printed pages (the selection, in print order).</param>
public sealed record PrintedPage(int Position, PagePlacement Placement);

/// <summary>One printed side of a sheet; no pages = an empty side (duplex: next copy starts on a new sheet).</summary>
/// <param name="Frames">N-up: a thin frame around every page.</param>
public sealed record PrintSide(bool Landscape, PrintSheet Sheet, IReadOnlyList<PrintedPage> Pages, bool Frames = false)
{
    public bool IsBlank => Pages.Count == 0;
}

/// <summary>Everything that is sent to the printer, side by side, plus the numbers for the summary.</summary>
/// <param name="Sides">The sides sent to the printer (with software copies: all copies).</param>
/// <param name="PageCount">Pages of the selection (one copy).</param>
/// <param name="SidesPerCopy">Printed sides of one copy.</param>
public sealed record PrintPlan(IReadOnlyList<PrintSide> Sides, int PageCount, int SidesPerCopy, int Copies, bool CopiesByDriver, bool Duplex)
{
    /// <summary>Pages printed in total (all copies).</summary>
    public int PrintedPages => PageCount * Copies;

    /// <summary>Sheets of paper in total (duplex: two sides per sheet, every copy starts on a new sheet).</summary>
    public int Sheets => PrintCopies.Sheets(SidesPerCopy, Duplex) * Copies;

    /// <summary>„6 Seiten auf 3 Blatt“.</summary>
    public string Summary => string.Create(CultureInfo.GetCultureInfo("de-DE"), $"{PrintedPages} {(PrintedPages == 1 ? "Seite" : "Seiten")} auf {Sheets} Blatt");
}

/// <summary>
/// Builds the sides of a print job from the sizes of the selected pages (points, as displayed): orientation and
/// placement per page (<see cref="PrintLayoutCalculator"/>), N-up grouping (<see cref="NUpLayout"/>), and the copies when
/// the driver cannot make them (<see cref="PrintCopies"/>). The preview shows exactly these sides; the print job sends
/// them in this order.
/// </summary>
public static class PrintPlanner
{
    /// <summary>
    /// The side with these pages placed on <paramref name="sheet"/>. The print job uses it again when the printer
    /// reports a slightly different paper or printable area for a page than measured before (the driver has the last word).
    /// </summary>
    /// <param name="positions">Positions of the pages on this side (1 page, or up to N for N-up).</param>
    public static PrintSide PlaceSide(IReadOnlyList<int> positions, IReadOnlyList<SizeD> pageSizes, bool landscape, PrintSheet sheet, PrintPlanOptions options)
    {
        var n = NUpLayout.Normalize(options.PagesPerSheet);
        if (n == 1)
        {
            var single = positions.Select(p => new PrintedPage(p, PrintLayoutCalculator.Place(pageSizes[p], sheet, options.Layout))).ToList();
            return new PrintSide(landscape, sheet, single);
        }

        // N-up: every page fitted into its cell (never larger than the cell, so pages cannot overlap).
        var nup = options.NUp ?? new NUpOptions();
        var layout = options.Layout with
        {
            Center = true,
            ScaleMode = options.Layout.ScaleMode == PrintScaleMode.ShrinkOnly ? PrintScaleMode.ShrinkOnly : PrintScaleMode.Fit,
        };
        var cells = NUpLayout.Cells(n, PrintLayoutCalculator.AvailableArea(sheet, options.Layout.MarginPoints), landscape, nup);
        var pages = positions.Select((p, k) => new PrintedPage(p, PrintLayoutCalculator.PlaceInArea(pageSizes[p], cells[k], layout))).ToList();
        return new PrintSide(landscape, sheet, pages, nup.Frames);
    }

    /// <param name="pageSizes">Display size of every printed page, in print order.</param>
    /// <param name="sheetFor">The sheet (paper and printable area) for portrait (false) or landscape (true).</param>
    public static PrintPlan Build(IReadOnlyList<SizeD> pageSizes, PrintPlanOptions options, Func<bool, PrintSheet> sheetFor)
    {
        var perCopy = new List<PrintSide>();
        var n = NUpLayout.Normalize(options.PagesPerSheet);
        for (var first = 0; first < pageSizes.Count; first += n)
        {
            var positions = Enumerable.Range(first, Math.Min(n, pageSizes.Count - first)).ToList();
            var landscape = n == 1
                ? PrintLayoutCalculator.UseLandscape(pageSizes[first], options.Layout)
                : NUpLayout.UseLandscape(n, pageSizes[first], options.Layout);
            perCopy.Add(PlaceSide(positions, pageSizes, landscape, sheetFor(landscape), options));
        }

        var copies = Math.Clamp(options.Copies, 1, PrintCopies.MaxCopies);
        if (options.CopiesByDriver || copies == 1)
        {
            return new PrintPlan(perCopy, pageSizes.Count, perCopy.Count, copies, options.CopiesByDriver, options.Duplex);
        }

        var sides = new List<PrintSide>();
        foreach (var index in PrintCopies.Sequence(perCopy.Count, copies, options.Collate, options.Duplex))
        {
            if (index is { } i)
            {
                sides.Add(perCopy[i]);
            }
            else
            {
                var previous = sides.Count > 0 ? sides[^1] : perCopy[0];
                sides.Add(previous with { Pages = Array.Empty<PrintedPage>() });
            }
        }

        return new PrintPlan(sides, pageSizes.Count, perCopy.Count, copies, CopiesByDriver: false, options.Duplex);
    }
}
