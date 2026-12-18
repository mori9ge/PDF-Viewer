using System.Globalization;
using System.IO;
using System.Text;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// The table-of-contents test file (L5): plain ASCII PDF 1.7 with a classic cross-reference table, six pages and an
/// outline with three levels. <c>samples/New-SamplePdfs.ps1</c> writes the same file as <c>toc.pdf</c> (same objects, same
/// order, same bytes).
/// <list type="bullet">
/// <item>"Kapitel 1: Einleitung" (page 1) with "1.1 Grundlagen" (page 2) → "1.1.1 Details unten auf Seite 2" (page 2, y 300)
/// and "1.2 Übersicht" (title UTF-16BE, page 3, /Fit).</item>
/// <item>"Kapitel 2: GoTo-Aktion" (a GoTo action instead of /Dest, page 4, y 500) with "2.1 Ungültiges Ziel" (the
/// destination is the font, not a page) and "2.2 Ohne Ziel" (neither /Dest nor /A).</item>
/// <item>"Kapitel 3: Übersicht in PDFDocEncoding" (octal escape \374 = ü, page 6, /XYZ null null null).</item>
/// </list>
/// </summary>
internal static class TocPdf
{
    public static readonly string[] Titles =
    {
        "Kapitel 1: Einleitung", "1.1 Grundlagen", "1.1.1 Details unten auf Seite 2", "1.2 Übersicht",
        "Kapitel 2: GoTo-Aktion", "2.1 Ungültiges Ziel", "2.2 Ohne Ziel", "Kapitel 3: Übersicht in PDFDocEncoding",
    };

    public static byte[] Create()
    {
        var objects = new List<string>();
        int Add(string dict)
        {
            objects.Add(dict);
            return objects.Count;
        }

        int Stream(string content) => Add($"<< /Length {content.Length} >>\nstream\n{content}\nendstream");

        var helv = Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        var pages = Add("PAGES");
        var page = new int[6];
        for (var i = 0; i < 6; i++)
        {
            page[i] = Add("PAGE");
        }

        var contents = new int[6];
        for (var i = 0; i < 6; i++)
        {
            var text = $"BT /F1 20 Tf 72 780 Td (Seite {i + 1}) Tj ET\nBT /F1 12 Tf 72 750 Td (Inhaltsverzeichnis-Test, Seite {i + 1} von 6) Tj ET";
            if (i == 1)
            {
                text += "\nBT /F1 12 Tf 72 300 Td (Details unten auf Seite 2) Tj ET";
            }

            if (i == 3)
            {
                text += "\nBT /F1 12 Tf 72 500 Td (Ziel der GoTo-Aktion) Tj ET";
            }

            contents[i] = Stream(text);
        }

        for (var i = 0; i < 6; i++)
        {
            objects[page[i] - 1] = $"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 {helv} 0 R >> >> /Contents {contents[i]} 0 R >>";
        }

        objects[pages - 1] = $"<< /Type /Pages /Kids [{string.Join(" ", page.Select(p => $"{p} 0 R"))}] /Count 6 >>";

        // Outline: root, then items 1..8 (numbers known in advance: root + 1 .. root + 8).
        var root = objects.Count + 1;
        int I(int n) => root + n;
        Add($"<< /Type /Outlines /First {I(1)} 0 R /Last {I(8)} 0 R /Count 8 >>");
        Add($"<< /Title (Kapitel 1: Einleitung) /Parent {root} 0 R /Next {I(5)} 0 R /First {I(2)} 0 R /Last {I(4)} 0 R /Count 3 /Dest [{page[0]} 0 R /XYZ 0 842 0] >>");
        Add($"<< /Title (1.1 Grundlagen) /Parent {I(1)} 0 R /Next {I(4)} 0 R /First {I(3)} 0 R /Last {I(3)} 0 R /Count 1 /Dest [{page[1]} 0 R /XYZ 0 842 0] >>");
        Add($"<< /Title (1.1.1 Details unten auf Seite 2) /Parent {I(2)} 0 R /Dest [{page[1]} 0 R /XYZ 72 300 0] >>");
        Add($"<< /Title <FEFF0031002E0032002000DC00620065007200730069006300680074> /Parent {I(1)} 0 R /Prev {I(2)} 0 R /Dest [{page[2]} 0 R /Fit] >>");
        Add($"<< /Title (Kapitel 2: GoTo-Aktion) /Parent {root} 0 R /Prev {I(1)} 0 R /Next {I(8)} 0 R /First {I(6)} 0 R /Last {I(7)} 0 R /Count 2 /A << /S /GoTo /D [{page[3]} 0 R /XYZ 72 500 0] >> >>");
        Add($"<< /Title (2.1 Ung\\374ltiges Ziel) /Parent {I(5)} 0 R /Next {I(7)} 0 R /Dest [{helv} 0 R /Fit] >>");
        Add($"<< /Title (2.2 Ohne Ziel) /Parent {I(5)} 0 R /Prev {I(6)} 0 R >>");
        Add($"<< /Title (Kapitel 3: \\334bersicht in PDFDocEncoding) /Parent {root} 0 R /Prev {I(5)} 0 R /Dest [{page[5]} 0 R /XYZ null null null] >>");
        var catalog = Add($"<< /Type /Catalog /Pages {pages} 0 R /Outlines {root} 0 R /PageMode /UseOutlines >>");

        var pdf = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(pdf.Length); // ASCII only: characters == bytes
            pdf.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = pdf.Length;
        pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            pdf.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        }

        pdf.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root {catalog} 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    /// <summary>Writes the file (diagnostics: compare with the output of New-SamplePdfs.ps1).</summary>
    public static void Write(string path) => File.WriteAllBytes(path, Create());
}
