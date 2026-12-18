namespace PdfViewer.Core.Text;

/// <summary>
/// Characters of one orientation with their own lines and reading order (e.g. the running text, or a margin
/// note rotated by 90°). Streams occupy consecutive reading-position ranges: the main stream first, then the
/// others ordered by size. Excluded characters (decorative, duplicates) follow after all streams.
/// </summary>
public sealed class TextFlow
{
    internal TextFlow(int index, TextOrientation orientation, bool isOtherAngle, int start, int end, int firstLine, int lineCount, int charCount, double[] lineCenters, TextBlock[] blocks)
    {
        Index = index;
        Orientation = orientation;
        IsOtherAngle = isOtherAngle;
        Start = start;
        End = end;
        FirstLine = firstLine;
        LineCount = lineCount;
        CharCount = charCount;
        LineCenters = lineCenters;
        Blocks = blocks;
    }

    /// <summary>Position in <see cref="PageText.Streams"/>; 0 is the main stream.</summary>
    public int Index { get; }

    public bool IsMain => Index == 0;

    /// <summary>Reading frame (for odd angles the nearest quadrant).</summary>
    public TextOrientation Orientation { get; }

    /// <summary>The characters are not at a multiple of 90° (e.g. diagonal text).</summary>
    public bool IsOtherAngle { get; }

    /// <summary>First reading position.</summary>
    public int Start { get; }

    /// <summary>Reading position after the stream (exclusive).</summary>
    public int End { get; }

    /// <summary>Index of the first line in <see cref="PageText.Lines"/>.</summary>
    public int FirstLine { get; }

    public int LineCount { get; }

    /// <summary>Number of positioned characters.</summary>
    public int CharCount { get; }

    /// <summary>Number of blocks (columns and the blocks around them); 1 for a stream without columns.</summary>
    public int BlockCount => Blocks.Length;

    /// <summary>Line centers (frame v), ascending within each block, for binary search.</summary>
    internal double[] LineCenters { get; }

    /// <summary>Runs of lines of one block in reading order (see <see cref="ColumnDetector"/>).</summary>
    internal TextBlock[] Blocks { get; }
}

/// <summary>
/// Consecutive lines of one block of a stream (a column, or text above or below columns) and their extent in the
/// stream's reading frame. <paramref name="FirstLine"/> is relative to the stream's first line.
/// </summary>
internal readonly record struct TextBlock(int FirstLine, int LineCount, double U0, double V0, double U1, double V1)
{
    /// <summary>Distance of a frame point to the block's rectangle (0 inside).</summary>
    public double DistanceTo(double u, double v)
    {
        var du = u < U0 ? U0 - u : u > U1 ? u - U1 : 0;
        var dv = v < V0 ? V0 - v : v > V1 ? v - V1 : 0;
        return Math.Sqrt((du * du) + (dv * dv));
    }
}
