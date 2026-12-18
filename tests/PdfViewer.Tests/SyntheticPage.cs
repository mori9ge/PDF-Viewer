using PdfViewer.Core;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>
/// Builds PageText instances from plain lines, laying out monospaced boxes like PDFium would deliver them
/// (loose boxes, generated "\r\n" without box between lines). Optional page rotation transforms all boxes
/// into display orientation the same way a /Rotate page is displayed.
/// </summary>
internal static class SyntheticPage
{
    public const double CharWidth = 6;
    public const double LineHeight = 12;
    public const double LineAdvance = 16;
    public const double X0 = 50;
    public const double Y0 = 50;
    public const double PageWidth = 600;
    public const double PageHeight = 800;

    /// <param name="lines">Line texts. Use '|' to insert a wide visual gap (no character).</param>
    /// <param name="rotation">Page rotation in degrees (0, 90, 180, 270).</param>
    /// <param name="spacesHaveBoxes">False simulates generated spaces without geometry.</param>
    public static PageText Build(IEnumerable<string> lines, int rotation = 0, int page = 0, bool spacesHaveBoxes = true, bool lineBreaks = true)
    {
        var text = new System.Text.StringBuilder();
        var boxes = new List<CharBox>();
        var lineList = lines.ToList();
        for (var li = 0; li < lineList.Count; li++)
        {
            var x = X0;
            var y = Y0 + (li * LineAdvance);
            foreach (var c in lineList[li])
            {
                if (c == '|')
                {
                    x += 10 * CharWidth;
                    continue;
                }

                text.Append(c);
                var box = c == ' ' && !spacesHaveBoxes
                    ? CharBox.None
                    : CharBox.FromRect(Rotate(new RectD(x, y, CharWidth, LineHeight), rotation));
                boxes.Add(box);
                x += CharWidth;
            }

            if (lineBreaks && li < lineList.Count - 1)
            {
                text.Append("\r\n");
                boxes.Add(CharBox.None);
                boxes.Add(CharBox.None);
            }
        }

        return new PageText(page, text.ToString(), boxes.ToArray());
    }

    /// <summary>Unrotated page point -> display point for a page with the given /Rotate.</summary>
    public static PointD RotatePoint(PointD p, int rotation) => rotation switch
    {
        90 => new PointD(PageHeight - p.Y, p.X),
        180 => new PointD(PageWidth - p.X, PageHeight - p.Y),
        270 => new PointD(p.Y, PageWidth - p.X),
        _ => p,
    };

    public static RectD Rotate(RectD r, int rotation)
    {
        var a = RotatePoint(new PointD(r.Left, r.Top), rotation);
        var b = RotatePoint(new PointD(r.Right, r.Bottom), rotation);
        return RectD.FromLtrb(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
    }

    /// <summary>Display point at the center of character <paramref name="col"/> of line <paramref name="line"/>.</summary>
    public static PointD CharCenter(int line, int col, int rotation = 0, double fraction = 0.5) =>
        RotatePoint(new PointD(X0 + ((col + fraction) * CharWidth), Y0 + (line * LineAdvance) + (LineHeight / 2)), rotation);
}
