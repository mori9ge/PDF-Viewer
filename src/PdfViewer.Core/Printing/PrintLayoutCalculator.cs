namespace PdfViewer.Core.Printing;

/// <summary>How a page is scaled onto the sheet.</summary>
public enum PrintScaleMode
{
    /// <summary>"An Druckbereich anpassen": as large as fits into the printable area (default).</summary>
    Fit,

    /// <summary>"Nur verkleinern, wenn zu groß": actual size, smaller pages are not enlarged.</summary>
    ShrinkOnly,

    /// <summary>"Tatsächliche Größe (100 %)": may run past the printable area (it is cut off there).</summary>
    ActualSize,

    /// <summary>"Eigener Faktor": 10 to 400 %.</summary>
    Custom,
}

/// <summary>Paper orientation of the job.</summary>
public enum PrintOrientation
{
    /// <summary>Per page: landscape pages on landscape paper, portrait pages on portrait paper.</summary>
    Auto,
    Portrait,
    Landscape,
}

/// <summary>
/// One side of a sheet in the orientation it is printed in: paper size and the printable area (both in points, origin
/// top-left of the paper). The application measures both from the printer for each orientation.
/// </summary>
public readonly record struct PrintSheet(SizeD Paper, RectD Imageable)
{
    /// <summary>A4 portrait without margins (until the printer has reported its paper).</summary>
    public static PrintSheet A4Portrait { get; } = new(new SizeD(595.28, 841.89), new RectD(0, 0, 595.28, 841.89));

    public bool IsLandscape => Paper.Width > Paper.Height;

    /// <summary>The same sheet turned by 90° (paper and printable area swapped, margins turned counter-clockwise).</summary>
    public PrintSheet Turned()
    {
        // Counter-clockwise: the left margin becomes the bottom one, the top margin the left one.
        var r = Imageable;
        return new PrintSheet(
            new SizeD(Paper.Height, Paper.Width),
            new RectD(r.Top, Paper.Width - r.Right, r.Height, r.Width));
    }
}

/// <summary>Layout options of the print dialog.</summary>
/// <param name="ScaleMode">Scaling (default: fit to the printable area).</param>
/// <param name="CustomScalePercent">Factor for <see cref="PrintScaleMode.Custom"/>, clamped to 10..400.</param>
/// <param name="Center">Center the page in the printable area; otherwise it starts at its top-left corner.</param>
/// <param name="Orientation">Paper orientation (default: per page).</param>
/// <param name="MarginPoints">Additional distance from the paper edge (the printable area is used if larger).</param>
/// <param name="CanChangeOrientation">
/// The printer can print landscape (and per page). If not, <see cref="PrintOrientation.Auto"/> turns landscape pages by
/// 90° on portrait paper instead.
/// </param>
public sealed record PrintLayoutOptions(
    PrintScaleMode ScaleMode = PrintScaleMode.Fit,
    double CustomScalePercent = 100,
    bool Center = true,
    PrintOrientation Orientation = PrintOrientation.Auto,
    double MarginPoints = 0,
    bool CanChangeOrientation = true);

/// <summary>Where a page goes on the sheet.</summary>
/// <param name="Bounds">The page as printed (after <paramref name="QuarterTurns"/>), in points on the sheet. May extend past <paramref name="Clip"/>.</param>
/// <param name="Scale">Printed size / page size.</param>
/// <param name="QuarterTurns">Additional clockwise quarter turns of the page content on the sheet (0, or 3 for a landscape page turned onto portrait paper).</param>
/// <param name="Clip">The area the page is cut to (printable area or N-up cell).</param>
/// <param name="Overflows">The page does not fit into <paramref name="Clip"/> (actual size or a large factor).</param>
public readonly record struct PagePlacement(RectD Bounds, double Scale, int QuarterTurns, RectD Clip, bool Overflows);

/// <summary>
/// Places a page on a sheet: orientation, scale and position from the page size (points, as displayed, after the user's
/// rotation), the paper, the printable area of the printer and the options. Pure geometry, no printer access; robust
/// against extreme sizes (A0, very narrow strips, zero or invalid values) without overflow or division by zero.
/// </summary>
public static class PrintLayoutCalculator
{
    public const double MinCustomPercent = 10;
    public const double MaxCustomPercent = 400;

    /// <summary>Smallest size used for a page or area side, so degenerate values never divide by zero.</summary>
    private const double MinSide = 0.01;

    /// <summary>Whether this page is printed on landscape paper.</summary>
    /// <param name="defaultLandscape">Orientation used by <see cref="PrintOrientation.Auto"/> when the printer cannot change it.</param>
    public static bool UseLandscape(SizeD page, PrintLayoutOptions options, bool defaultLandscape = false) => options.Orientation switch
    {
        PrintOrientation.Portrait => false,
        PrintOrientation.Landscape => true,
        _ => options.CanChangeOrientation ? IsLandscape(page) : defaultLandscape,
    };

    /// <summary>Wider than high (squares count as portrait).</summary>
    public static bool IsLandscape(SizeD size) => Sanitize(size.Width) > Sanitize(size.Height);

    /// <summary>
    /// The area pages are placed into: the printable area, further reduced by the margin from the paper edge. Falls
    /// back to the paper if the printer reports nothing usable.
    /// </summary>
    public static RectD AvailableArea(PrintSheet sheet, double marginPoints)
    {
        var paper = new RectD(0, 0, Sanitize(sheet.Paper.Width), Sanitize(sheet.Paper.Height));
        var imageable = Intersect(IsUsable(sheet.Imageable) ? sheet.Imageable : paper, paper);
        if (!IsUsable(imageable))
        {
            imageable = paper;
        }

        var margin = double.IsFinite(marginPoints) ? Math.Clamp(marginPoints, 0, Math.Min(paper.Width, paper.Height) / 2 - MinSide) : 0;
        var inner = RectD.FromLtrb(margin, margin, paper.Width - margin, paper.Height - margin);
        var area = Intersect(imageable, inner);
        return IsUsable(area) ? area : imageable;
    }

    /// <summary>Places a page on a sheet (one page per side).</summary>
    public static PagePlacement Place(SizeD page, PrintSheet sheet, PrintLayoutOptions options)
    {
        // A landscape page on portrait paper (or the reverse) is turned only if the orientation is automatic but the
        // printer cannot switch it.
        var turn = options.Orientation == PrintOrientation.Auto
            && !options.CanChangeOrientation
            && IsLandscape(page) != sheet.IsLandscape
            && Math.Abs(Sanitize(page.Width) - Sanitize(page.Height)) > MinSide;
        return PlaceInArea(page, AvailableArea(sheet, options.MarginPoints), options, turn ? 3 : 0);
    }

    /// <summary>Places a page into an area of the sheet (the printable area, or a cell of an N-up sheet).</summary>
    /// <param name="quarterTurns">Clockwise quarter turns of the content on the sheet.</param>
    public static PagePlacement PlaceInArea(SizeD page, RectD area, PrintLayoutOptions options, int quarterTurns = 0)
    {
        quarterTurns = ((quarterTurns % 4) + 4) % 4;
        var width = Sanitize(page.Width);
        var height = Sanitize(page.Height);
        if (quarterTurns % 2 == 1)
        {
            (width, height) = (height, width);
        }

        area = IsUsable(area) ? area : new RectD(area.X, area.Y, Math.Max(area.Width, MinSide), Math.Max(area.Height, MinSide));
        var fit = Math.Min(area.Width / width, area.Height / height);
        if (!double.IsFinite(fit) || fit <= 0)
        {
            fit = 1;
        }

        var scale = options.ScaleMode switch
        {
            PrintScaleMode.ShrinkOnly => Math.Min(1, fit),
            PrintScaleMode.ActualSize => 1,
            PrintScaleMode.Custom => Math.Clamp(double.IsFinite(options.CustomScalePercent) ? options.CustomScalePercent : 100, MinCustomPercent, MaxCustomPercent) / 100,
            _ => fit,
        };

        var w = width * scale;
        var h = height * scale;
        var x = options.Center ? area.X + ((area.Width - w) / 2) : area.X;
        var y = options.Center ? area.Y + ((area.Height - h) / 2) : area.Y;
        const double tolerance = 0.5; // points: rounding of the printer's printable area
        var overflows = w > area.Width + tolerance || h > area.Height + tolerance;
        return new PagePlacement(new RectD(x, y, w, h), scale, quarterTurns, area, overflows);
    }

    private static double Sanitize(double value) => double.IsFinite(value) && value > MinSide ? Math.Min(value, 1e6) : MinSide;

    private static bool IsUsable(RectD r) =>
        double.IsFinite(r.X) && double.IsFinite(r.Y) && double.IsFinite(r.Width) && double.IsFinite(r.Height) && r.Width > MinSide && r.Height > MinSide;

    private static RectD Intersect(RectD a, RectD b)
    {
        var left = Math.Max(a.Left, b.Left);
        var top = Math.Max(a.Top, b.Top);
        var right = Math.Min(a.Right, b.Right);
        var bottom = Math.Min(a.Bottom, b.Bottom);
        return right > left && bottom > top ? RectD.FromLtrb(left, top, right, bottom) : new RectD(left, top, 0, 0);
    }
}
