namespace PdfViewer.Core.Text;

/// <summary>
/// One visual line of a text stream. Covers the reading positions [<see cref="Start"/>, <see cref="End"/>).
/// Positioned characters of the line are kept sorted along the reading direction for binary search.
/// </summary>
public sealed class TextLine
{
    internal TextLine(int start, int end, int streamIndex, int row, TextOrientation orientation, double v0, double v1, int[] boxedPositions, double[] u0, double[] u1, RectD bounds)
    {
        Start = start;
        End = end;
        StreamIndex = streamIndex;
        Row = row;
        Orientation = orientation;
        V0 = v0;
        V1 = v1;
        BoxedPositions = boxedPositions;
        U0 = u0;
        U1 = u1;
        Bounds = bounds;
        UMax = u1.Length > 0 ? u1.Max() : 0;
    }

    /// <summary>First reading position of the line.</summary>
    public int Start { get; }

    /// <summary>Reading position after the last character of the line (exclusive).</summary>
    public int End { get; }

    /// <summary>Index of the text stream the line belongs to (0 = main stream).</summary>
    public int StreamIndex { get; }

    /// <summary>
    /// Row within the stream. A row split at a very large gap (see <see cref="TextLayoutOptions.RowSplitGapFactor"/>)
    /// gives several lines with the same row and band; copying joins them with a tab instead of a line break.
    /// </summary>
    public int Row { get; }

    /// <summary>
    /// Block within the stream (a column or a block above or below columns, see <see cref="ColumnDetector"/>); 0 for
    /// all lines of a stream without columns. Paragraphs never continue into another block.
    /// </summary>
    internal int Block { get; init; }

    /// <summary>Reading frame of the line (that of its stream).</summary>
    public TextOrientation Orientation { get; }

    /// <summary>Band of the line across the reading direction, in frame coordinates.</summary>
    public double V0 { get; }

    public double V1 { get; }

    public double Height => V1 - V0;

    public double CenterV => (V0 + V1) / 2;

    /// <summary>Bounding box of the line (its band and the extent of its characters) in display page coordinates.</summary>
    public RectD Bounds { get; }

    /// <summary>Reading positions of characters with a box, in reading direction order.</summary>
    internal int[] BoxedPositions { get; }

    /// <summary>Start/end of each boxed character along the reading direction (frame u).</summary>
    internal double[] U0 { get; }

    internal double[] U1 { get; }

    /// <summary>Start of the line along the reading direction (frame u).</summary>
    internal double UMin => U0.Length > 0 ? U0[0] : 0;

    /// <summary>End of the line along the reading direction (frame u).</summary>
    internal double UMax { get; }
}
