namespace PdfViewer.Core.Documents;

/// <summary>
/// One page of the displayed document: a page of a source document plus an additional rotation chosen by the user.
/// The displayed document is a list of these (<see cref="PageListModel"/>); source documents are never changed.
/// <para>
/// Caches (tiles, thumbnails, page texts) are keyed by this value, not by the displayed page number, so reordering,
/// inserting or deleting pages never invalidates them. The rotation is part of the key because a rotated page renders
/// and lays out differently. The same source page shown twice with the same rotation shares its cache entries.
/// </para>
/// </summary>
/// <param name="SourceId">Identifies the opened source document.</param>
/// <param name="SourcePageIndex">0-based page index within the source document.</param>
/// <param name="Rotation">Additional clockwise rotation in degrees (0, 90, 180, 270) on top of the page's own /Rotate.</param>
public readonly record struct PageRef(int SourceId, int SourcePageIndex, int Rotation = 0)
{
    /// <summary>Width and height swap for 90° and 270°.</summary>
    public bool SwapsSides => Rotation is 90 or 270;

    /// <summary>Quarter turns (0..3) for PDFium's rotate parameter.</summary>
    public int QuarterTurns => Rotation / 90;

    /// <summary>The same page rotated by <paramref name="degrees"/> (a multiple of 90, negative = counter-clockwise).</summary>
    public PageRef Rotated(int degrees) => this with { Rotation = NormalizeRotation(Rotation + degrees) };

    /// <summary>Normalizes to 0, 90, 180 or 270; other values are rounded to the nearest quarter turn.</summary>
    public static int NormalizeRotation(int degrees)
    {
        var quarter = (int)Math.Round(degrees / 90.0, MidpointRounding.AwayFromZero);
        return ((quarter % 4) + 4) % 4 * 90;
    }

    /// <summary>Display size of the page for its rotation, given the size at rotation 0.</summary>
    public SizeD Apply(SizeD unrotated) => SwapsSides ? new SizeD(unrotated.Height, unrotated.Width) : unrotated;

    public override string ToString() => Rotation == 0 ? $"s{SourceId}p{SourcePageIndex}" : $"s{SourceId}p{SourcePageIndex}r{Rotation}";
}
