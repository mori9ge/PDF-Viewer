namespace PdfViewer.Core.Text;

/// <summary>
/// Bounding box of one character in page points (display orientation, origin top-left, Y down).
/// Characters without geometry (generated line breaks, control characters) use <see cref="None"/>.
/// Stored as floats: 16 bytes per character keeps large pages compact.
/// </summary>
public readonly record struct CharBox(float Left, float Top, float Right, float Bottom)
{
    public static CharBox None => new(float.NaN, float.NaN, float.NaN, float.NaN);

    public bool HasBox => !float.IsNaN(Left);

    public double Width => Right - Left;
    public double Height => Bottom - Top;

    public RectD ToRect() => HasBox ? RectD.FromLtrb(Left, Top, Right, Bottom) : RectD.Empty;

    public static CharBox FromRect(RectD r) => new((float)r.Left, (float)r.Top, (float)r.Right, (float)r.Bottom);
}
