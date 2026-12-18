namespace PdfViewer.Core.Printing;

/// <summary>Order of the pages on an N-up side.</summary>
public enum NUpOrder
{
    /// <summary>Row by row: left to right, then the next row (Z order).</summary>
    LeftToRight,

    /// <summary>Column by column: top to bottom, then the next column (N order).</summary>
    TopToBottom,
}

/// <summary>Look of N-up sides.</summary>
/// <param name="Order">Order of the pages.</param>
/// <param name="GapPoints">Distance between the cells in points.</param>
/// <param name="Frames">A thin frame around every page.</param>
public sealed record NUpOptions(NUpOrder Order = NUpOrder.LeftToRight, double GapPoints = 8, bool Frames = false);

/// <summary>
/// Several pages per side (H2.4): 1, 2, 4, 6 or 9. The printable area is divided into a grid of equal cells (2: 1 × 2 on
/// portrait paper, 2 × 1 on landscape paper; 6: 2 × 3 or 3 × 2), every page is fitted into its cell and centered there.
/// </summary>
public static class NUpLayout
{
    private static readonly int[] SupportedCounts = { 1, 2, 4, 6, 9 };

    public static IReadOnlyList<int> Supported => SupportedCounts;

    /// <summary>A supported count, otherwise 1.</summary>
    public static int Normalize(int pagesPerSheet) => SupportedCounts.Contains(pagesPerSheet) ? pagesPerSheet : 1;

    /// <summary>Columns and rows of the grid.</summary>
    public static (int Columns, int Rows) Grid(int pagesPerSheet, bool landscape) => Normalize(pagesPerSheet) switch
    {
        2 => landscape ? (2, 1) : (1, 2),
        4 => (2, 2),
        6 => landscape ? (3, 2) : (2, 3),
        9 => (3, 3),
        _ => (1, 1),
    };

    /// <summary>
    /// Paper orientation of an N-up side. Automatic: 2 and 6 pages per side turn the paper against the page orientation
    /// (two portrait pages side by side on landscape paper), 4 and 9 keep it.
    /// </summary>
    public static bool UseLandscape(int pagesPerSheet, SizeD firstPage, PrintLayoutOptions options)
    {
        var n = Normalize(pagesPerSheet);
        if (options.Orientation != PrintOrientation.Auto || n == 1)
        {
            return PrintLayoutCalculator.UseLandscape(firstPage, options);
        }

        if (!options.CanChangeOrientation)
        {
            return false;
        }

        var pageLandscape = PrintLayoutCalculator.IsLandscape(firstPage);
        return n is 2 or 6 ? !pageLandscape : pageLandscape;
    }

    /// <summary>The cells of a side in page order (row by row or column by column), separated by the gap.</summary>
    public static IReadOnlyList<RectD> Cells(int pagesPerSheet, RectD area, bool landscape, NUpOptions options)
    {
        var n = Normalize(pagesPerSheet);
        var (columns, rows) = Grid(n, landscape);
        var gap = double.IsFinite(options.GapPoints) ? Math.Max(0, options.GapPoints) : 0;
        gap = Math.Min(gap, Math.Min(area.Width / Math.Max(1, columns - 1 + columns), area.Height / Math.Max(1, rows - 1 + rows)));
        var cellWidth = Math.Max(0.01, (area.Width - ((columns - 1) * gap)) / columns);
        var cellHeight = Math.Max(0.01, (area.Height - ((rows - 1) * gap)) / rows);
        var cells = new List<RectD>(n);
        for (var k = 0; k < n; k++)
        {
            var (column, row) = options.Order == NUpOrder.TopToBottom ? (k / rows, k % rows) : (k % columns, k / columns);
            cells.Add(new RectD(area.X + (column * (cellWidth + gap)), area.Y + (row * (cellHeight + gap)), cellWidth, cellHeight));
        }

        return cells;
    }
}
