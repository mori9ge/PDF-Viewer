using System.Globalization;
using System.IO;
using System.Text;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Builds the link test file (J4.8): plain ASCII PDF 1.7 with a classic cross-reference table. The same file is written by
/// <c>samples/New-SamplePdfs.ps1</c> as <c>links.pdf</c> (same objects, same order, same bytes).
/// <list type="bullet">
/// <item>Page 1: /Link annotations with URI actions on http, https (scheme in capitals), javascript: and file:, an
/// internal link (/Dest to page 2), a launch action, and two URLs written only as text (https://… and www.…).</item>
/// <item>Page 2: the jump target and a GoTo action back to page 1.</item>
/// <item>Page 3: /Rotate 90 and a CropBox that does not start at 0,0, with one https link.</item>
/// </list>
/// </summary>
internal static class LinkPdf
{
    public const string HttpUri = "http://example.com/http-link";
    public const string HttpsUri = "HTTPS://Example.com/Secure?x=1&y=2";
    public const string JavaScriptUri = "javascript:alert(1)";
    public const string FileUri = "file:///C:/Windows/System32/calc.exe";
    public const string TextUrl = "https://example.org/text-link";
    public const string TextWwwUrl = "www.example.net/start";
    public const string RotatedUri = "https://example.com/rotated";
    public const string LaunchFile = "calc.exe";

    /// <summary>Annotation rectangles of page 1 in PDF user space (x1 y1 x2 y2): http, https, javascript, file, internal, launch.</summary>
    public static readonly double[][] Page1Rects =
    {
        new double[] { 72, 735, 300, 752 },
        new double[] { 72, 705, 300, 722 },
        new double[] { 72, 675, 300, 692 },
        new double[] { 72, 645, 300, 662 },
        new double[] { 72, 555, 300, 572 },
        new double[] { 72, 525, 300, 542 },
    };

    /// <summary>The link of page 3 in PDF user space (page displayed rotated by 90 degrees, CropBox 20 20 575 822).</summary>
    public static readonly double[] Page3Rect = { 72, 700, 300, 720 };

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
        var page1 = Add("PAGE1");
        var page2 = Add("PAGE2");
        var page3 = Add("PAGE3");
        var res = $"<< /Font << /F1 {helv} 0 R >> >>";

        string Link(double[] r, string target) =>
            $"<< /Type /Annot /Subtype /Link /Rect [{N(r[0])} {N(r[1])} {N(r[2])} {N(r[3])}] /Border [0 0 0] {target} >>";

        var annots1 = new[]
        {
            Add(Link(Page1Rects[0], $"/A << /S /URI /URI ({HttpUri}) >>")),
            Add(Link(Page1Rects[1], $"/A << /S /URI /URI ({HttpsUri}) >>")),
            Add(Link(Page1Rects[2], "/A << /S /URI /URI (javascript:alert\\(1\\)) >>")),
            Add(Link(Page1Rects[3], $"/A << /S /URI /URI ({FileUri}) >>")),
            Add(Link(Page1Rects[4], $"/Dest [{page2} 0 R /XYZ 72 600 0]")),
            Add(Link(Page1Rects[5], $"/A << /S /Launch /F ({LaunchFile}) >>")),
        };
        var annots2 = new[] { Add(Link(new double[] { 72, 555, 300, 572 }, $"/A << /S /GoTo /D [{page1} 0 R /XYZ 0 800 0] >>")) };
        var annots3 = new[] { Add(Link(Page3Rect, $"/A << /S /URI /URI ({RotatedUri}) >>")) };

        var text1 = new StringBuilder("BT /F1 16 Tf 72 790 Td (Links \\(Testdatei\\)) Tj ET\n");
        foreach (var (y, label) in new[]
        {
            (740, "1. HTTP-Link"),
            (710, "2. HTTPS-Link"),
            (680, "3. Skript-Link (wird nie geoeffnet)"),
            (650, "4. Datei-Link (wird nie geoeffnet)"),
            (620, $"5. Text: {TextUrl}"),
            (590, $"6. Text ohne Schema: {TextWwwUrl}"),
            (560, "7. Interner Link zu Seite 2"),
            (530, "8. Programmstart (wird nie geoeffnet)"),
        })
        {
            text1.Append(CultureInfo.InvariantCulture, $"BT /F1 12 Tf 72 {y} Td ({label}) Tj ET\n");
        }

        var content1 = Stream(text1.ToString().TrimEnd('\n'));
        var content2 = Stream("BT /F1 16 Tf 72 600 Td (Seite 2: Sprungziel) Tj ET\nBT /F1 12 Tf 72 560 Td (Zurueck zu Seite 1) Tj ET");
        var content3 = Stream("BT /F1 16 Tf 72 760 Td (Gedrehte Seite mit CropBox) Tj ET\nBT /F1 12 Tf 72 705 Td (Link auf der gedrehten Seite) Tj ET");

        string Refs(int[] ids) => string.Join(" ", ids.Select(i => $"{i} 0 R"));
        objects[pages - 1] = $"<< /Type /Pages /Kids [{page1} 0 R {page2} 0 R {page3} 0 R] /Count 3 >>";
        objects[page1 - 1] = $"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 595 842] /Resources {res} /Contents {content1} 0 R /Annots [{Refs(annots1)}] >>";
        objects[page2 - 1] = $"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 595 842] /Resources {res} /Contents {content2} 0 R /Annots [{Refs(annots2)}] >>";
        objects[page3 - 1] = $"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 595 842] /CropBox [20 20 575 822] /Rotate 90 /Resources {res} /Contents {content3} 0 R /Annots [{Refs(annots3)}] >>";
        var catalog = Add($"<< /Type /Catalog /Pages {pages} 0 R >>");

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

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
