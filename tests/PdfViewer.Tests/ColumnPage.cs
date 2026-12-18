using PdfViewer.Core;

namespace PdfViewer.Tests;

/// <summary>
/// A synthetic page like a table in a textbook (decision 102): a heading over the whole width, five narrow columns of
/// running text (18 characters, 24 pt gutters, two paragraphs each) and a footer across the columns. Characters are
/// 6 × 12 pt (font size 10), so greedy wrapping at 18 characters gives full lines as in real wrapped text.
/// </summary>
internal static class ColumnPage
{
    public const int Width = 18;
    public const double Gutter = 24;
    public const double Top = 100;
    public const double Pitch = 14;
    public const string Heading = "Uebersicht ueber die Formen der Beteiligung an einer Straftat";
    public const string Footer = "Hinweis: Alle Beispiele in dieser Tabelle sind frei erfunden.";

    public static readonly string[][] Paragraphs =
    {
        new[] { "A hat den Tatbestand selbst verwirklicht und ist deshalb unmittelbarer Taeter.", "Haeufig wird hierfuer auch der Begriff des Alleintaeters verwendet." },
        new[] { "Die Schwester verabreicht dem Patienten die Spritze, die ihn wie geplant toetet.", "A hat die Spritze nicht selbst gesetzt und ist mittelbarer Taeter." },
        new[] { "T und U planen gemeinsam, O festzuhalten und ihm die Tasche wegzunehmen.", "Gemeinschaftlich haben sie den Raub begangen und sind Mittaeter." },
        new[] { "M beauftragt den K gegen Geld, die Ehefrau des M zu toeten. K fuehrt die Tat aus.", "M hat die Tat nicht selbst begangen und ist Anstifter." },
        new[] { "D will einen Diebstahl begehen, findet aber seinen Dietrich nicht. F leiht ihm seinen.", "F hat die Tat nur gefoerdert und ist deshalb Gehilfe." },
    };

    public static double ColumnLeft(int column) => 50 + (column * ((Width * SyntheticPageBuilder.CharWidth(10)) + Gutter));

    public static double ColumnRight(int column) => ColumnLeft(column) + (Width * SyntheticPageBuilder.CharWidth(10));

    /// <summary>The copied text of the whole page: heading, the columns one after the other, footer.</summary>
    public static string ExpectedText =>
        string.Join(Environment.NewLine, new[] { Heading }.Concat(Paragraphs.SelectMany(p => p)).Append(Footer));

    /// <summary>The page; <paramref name="baselineShift"/> moves column c down by c × shift (columns of a scan).</summary>
    public static SyntheticPageBuilder Build(double baselineShift = 0)
    {
        var b = new SyntheticPageBuilder();
        b.Line(Heading, 50, 60);
        var bottom = 0.0;
        for (var c = 0; c < Paragraphs.Length; c++)
        {
            var y = Top + (c * baselineShift);
            foreach (var paragraph in Paragraphs[c])
            {
                foreach (var line in Wrap(paragraph, Width))
                {
                    b.Line(line, ColumnLeft(c), y);
                    y += Pitch;
                }

                y += Pitch; // blank line between paragraphs
            }

            bottom = Math.Max(bottom, y);
        }

        b.Line(Footer, 50, bottom + 20);
        return b;
    }

    /// <summary>Lines of column <paramref name="column"/> (top to bottom) as laid out by <see cref="Build"/>.</summary>
    public static List<string> ColumnLines(int column) => Paragraphs[column].SelectMany(p => Wrap(p, Width)).ToList();

    /// <summary>Greedy wrapping at word boundaries.</summary>
    public static List<string> Wrap(string paragraph, int width)
    {
        var lines = new List<string>();
        var current = string.Empty;
        foreach (var word in paragraph.Split(' '))
        {
            if (current.Length > 0 && current.Length + 1 + word.Length > width)
            {
                lines.Add(current);
                current = word;
            }
            else
            {
                current = current.Length == 0 ? word : current + " " + word;
            }
        }

        lines.Add(current);
        return lines;
    }

    /// <summary>Center of character <paramref name="index"/> of line <paramref name="line"/> of a column (top layout, no shift).</summary>
    public static PointD CharCenter(int column, int line, int index)
    {
        var lines = Paragraphs[column].Select(p => Wrap(p, Width)).ToList();
        var y = Top;
        var remaining = line;
        foreach (var paragraph in lines)
        {
            if (remaining < paragraph.Count)
            {
                y += remaining * Pitch;
                break;
            }

            y += (paragraph.Count + 1) * Pitch;
            remaining -= paragraph.Count;
        }

        var w = SyntheticPageBuilder.CharWidth(10);
        return new PointD(ColumnLeft(column) + ((index + 0.5) * w), y + (SyntheticPageBuilder.CharHeight(10) / 2));
    }
}
