using System.Globalization;
using System.Text;

namespace PdfViewer.Core.Text;

/// <summary>
/// Character table of a page for diagnosis (F4 in the app): index in the PDFium character stream, Unicode,
/// box, angle, font size, generated flag, classification, stream, reading position and line.
/// </summary>
public static class PageTextDiagnostics
{
    private static readonly System.Buffers.SearchValues<char> CsvSpecial = System.Buffers.SearchValues.Create(",\"\r\n");

    private static readonly string[] Columns =
    {
        "Index", "Unicode", "Zeichen", "Links", "Oben", "Rechts", "Unten", "Winkel", "Schriftgroesse", "Generiert", "Klasse", "Strom", "Leseindex", "Zeile",
    };

    /// <summary>CSV (RFC 4180, comma separated, invariant culture: decimal point).</summary>
    public static string ToCsv(PageText text)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(',', Columns));
        foreach (var row in Rows(text))
        {
            sb.AppendLine(string.Join(',', row.Select(EscapeCsv)));
        }

        return sb.ToString();
    }

    /// <summary>Fixed-width table for the log.</summary>
    public static string ToTable(PageText text)
    {
        var sb = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;
        sb.AppendLine(inv, $"{"Index",6} {"U+",6} {"Z",2} {"Links",8} {"Oben",8} {"Rechts",8} {"Unten",8} {"Winkel",7} {"Größe",6} {"Gen",3} {"Klasse",-10} {"Strom",5} {"Lese",6} {"Zeile",5}");
        foreach (var r in Rows(text))
        {
            sb.AppendLine(inv, $"{r[0],6} {r[1],6} {r[2],2} {r[3],8} {r[4],8} {r[5],8} {r[6],8} {r[7],7} {r[8],6} {r[9],3} {r[10],-10} {r[11],5} {r[12],6} {r[13],5}");
        }

        return sb.ToString();
    }

    /// <summary>Number of characters per classification (for a one-line summary).</summary>
    public static string Summary(PageText text)
    {
        var counts = new int[4];
        var generated = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text.Metrics[i].IsGenerated)
            {
                generated++;
            }
            else
            {
                counts[(int)text.Classes[i]]++;
            }
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"{text.Length} Zeichen: Body {counts[0]}, Rotated {counts[1]}, Decorative {counts[2]}, Duplicate {counts[3]}, generiert {generated}; {text.Lines.Count} Zeilen");
    }

    private static IEnumerable<string[]> Rows(PageText text)
    {
        var inv = CultureInfo.InvariantCulture;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text.Text[i];
            var box = text.Boxes[i];
            var m = text.Metrics[i];
            var position = text.ReadingPositionOf(i);
            var line = text.LineIndexOfPosition(position);
            yield return new[]
            {
                i.ToString(inv),
                ((int)c).ToString("X4", inv),
                char.IsControl(c) || char.IsWhiteSpace(c) ? string.Empty : c.ToString(),
                box.HasBox ? box.Left.ToString("F2", inv) : string.Empty,
                box.HasBox ? box.Top.ToString("F2", inv) : string.Empty,
                box.HasBox ? box.Right.ToString("F2", inv) : string.Empty,
                box.HasBox ? box.Bottom.ToString("F2", inv) : string.Empty,
                m.HasAngle ? m.Angle.ToString("F1", inv) : string.Empty,
                m.HasFontSize ? m.FontSize.ToString("F1", inv) : string.Empty,
                m.IsGenerated ? "1" : "0",
                text.Classes[i].ToString(),
                text.StreamIndexOfPosition(position).ToString(inv),
                position.ToString(inv),
                line.ToString(inv),
            };
        }
    }

    private static string EscapeCsv(string value) =>
        value.AsSpan().IndexOfAny(CsvSpecial) >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
}
