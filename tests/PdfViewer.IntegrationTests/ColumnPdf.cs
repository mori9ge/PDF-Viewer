using System.Text;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// The page of <c>samples/columns.pdf</c> (decision 102, same content as <c>New-SamplePdfs.ps1</c>): heading and intro
/// over the whole width, a table of five narrow columns of running text (Courier 8 pt, 18 characters per line, so every
/// wrapped line is full) with rules in the gutters, and a footer.
/// </summary>
internal static class ColumnPdf
{
    public const int Width = 18;
    public const double CharWidth = 4.8;
    public const double Left = 40;
    public const string Heading = "Formen der Beteiligung an einer Straftat";
    public const string Intro = "Die Tabelle stellt die Formen der Beteiligung nebeneinander. Jede Spalte enthaelt ein Beispiel und seine Loesung; gelesen wird Spalte fuer Spalte von oben nach unten.";
    public const string Footer = "Hinweis: Alle Beispiele in dieser Tabelle sind frei erfunden und dienen nur dem Test.";

    public static readonly string[] Heads = { "Alleintaeter", "Mittelbarer Taeter", "Mittaeter", "Anstifter", "Gehilfe" };

    public static readonly string[][] Paragraphs =
    {
        new[] { "A hat den Tatbestand selbst verwirklicht und ist deshalb unmittelbarer Taeter.", "Haeufig wird hierfuer auch der Begriff des Alleintaeters verwendet." },
        new[] { "Die Schwester verabreicht dem Patienten die Spritze, die ihn wie geplant toetet.", "A hat die Spritze nicht selbst gesetzt und ist mittelbarer Taeter." },
        new[] { "T und U planen gemeinsam, O festzuhalten und ihm die Tasche wegzunehmen.", "Gemeinschaftlich haben sie den Raub begangen und sind Mittaeter." },
        new[] { "M beauftragt den K gegen Geld, die Ehefrau des M zu toeten. K fuehrt die Tat aus.", "M hat die Tat nicht selbst begangen und ist Anstifter." },
        new[] { "D will einen Diebstahl begehen, findet aber seinen Dietrich nicht. F leiht ihm seinen.", "F hat die Tat nur gefoerdert und ist deshalb Gehilfe." },
    };

    /// <summary>Distance between the left edges of two columns.</summary>
    public static double Step => (Width * CharWidth) + ((515 - (5 * Width * CharWidth)) / 4);

    public static double ColumnLeft(int column) => Left + (column * Step);

    public static double ColumnRight(int column) => ColumnLeft(column) + (Width * CharWidth);

    /// <summary>The copied text of the page: heading, intro, per column its head and paragraphs, footer.</summary>
    public static string ExpectedText => string.Join(
        Environment.NewLine,
        new[] { Heading, Intro }
            .Concat(Enumerable.Range(0, Heads.Length).SelectMany(c => Paragraphs[c].Prepend(Heads[c])))
            .Append(Footer));

    public static byte[] Create()
    {
        var w = new TestPdfWriter();
        var helvetica = w.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        var courier = w.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>");
        var bold = w.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
        var pages = w.Reserve();
        var content = w.Stream(Content());
        var page = w.Add($"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 {helvetica} 0 R /F2 {courier} 0 R /F3 {bold} 0 R >> >> /Contents {content} 0 R >>");
        w.Set(pages, $"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>");
        var catalog = w.Add($"<< /Type /Catalog /Pages {pages} 0 R >>");
        return w.Build(catalog);
    }

    /// <summary>Greedy wrapping at word boundaries (as Split-Wrap in the sample script).</summary>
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

    private static string Content()
    {
        static string N(double v) => TestPdfWriter.N(v);
        var c = new StringBuilder();
        c.Append("BT /F3 12 Tf 40 800 Td (").Append(Heading).Append(") Tj ET\n");
        c.Append("BT /F1 10 Tf 14 TL 40 778 Td (Die Tabelle stellt die Formen der Beteiligung nebeneinander. Jede Spalte enthaelt) Tj T*\n");
        c.Append("(ein Beispiel und seine Loesung; gelesen wird Spalte fuer Spalte von oben nach unten.) Tj ET\n");
        var colWidth = Width * CharWidth;
        c.Append("0.5 w 0 G 34 742 527 -152 re S 34 722 m 561 722 l S\n");
        for (var col = 1; col < 5; col++)
        {
            var x = Left + (col * Step) - ((Step - colWidth) / 2);
            c.Append(N(x)).Append(" 742 m ").Append(N(x)).Append(" 590 l S\n");
        }

        for (var col = 0; col < 5; col++)
        {
            var x = ColumnLeft(col);
            c.Append("BT /F2 8 Tf 10 TL ").Append(N(x)).Append(" 729 Td (").Append(Heads[col]).Append(") Tj ET\n");
            c.Append("BT /F2 8 Tf 10 TL ").Append(N(x)).Append(" 708 Td\n");
            foreach (var paragraph in Paragraphs[col])
            {
                foreach (var line in Wrap(paragraph, Width))
                {
                    c.Append('(').Append(line).Append(") Tj T*\n");
                }

                c.Append("T*\n");
            }

            c.Append("ET\n");
        }

        c.Append("BT /F1 9 Tf 40 572 Td (").Append(Footer).Append(") Tj ET\n");
        return c.ToString();
    }
}
