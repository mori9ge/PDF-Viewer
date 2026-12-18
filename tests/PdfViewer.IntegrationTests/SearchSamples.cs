using System.Globalization;
using System.IO;
using System.Text;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Files for the search tests (phase J3): the generated samples (<c>samples/New-SamplePdfs.ps1</c>, not checked in) where
/// they exist, otherwise a small textbook-like PDF written here (two columns, headings, footnotes, hyphenation, umlauts,
/// a diagonal watermark on every fifth page), so the tests run on every machine.
/// </summary>
internal static class SearchSamples
{
    private static readonly Lazy<string> GeneratedFile = new(Write);

    private static readonly string[] Words =
    {
        "die", "der", "und", "mit", "nach", "Prüfung", "Größe", "Maßstab", "Übung", "Lösung", "gemäß",
        "Äquivalenz", "Verwaltungsrecht", "Rechtsprechung", "Voraussetzungen", "Entscheidung", "Tatbestand", "Rechtsfolge",
        "Auslegung", "Haftung", "Kosten", "Nutzen", "Markt", "Theorie", "Praxis", "Beispiel", "Ergebnis", "Straße",
    };

    /// <summary>samples/<paramref name="name"/> if it was generated on this machine, else null.</summary>
    public static string? TryFind(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "samples", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>The PDF written here (60 pages), created once per test run in the temp folder.</summary>
    public static string Generated() => GeneratedFile.Value;

    private static string Write()
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "PAGES",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>",
        };
        var kids = new List<string>();
        for (var n = 1; n <= 60; n++)
        {
            var pageObject = objects.Count + 1;
            kids.Add($"{pageObject} 0 R");
            var content = Page(n);
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R /F3 4 0 R >> >> /Contents {pageObject + 1} 0 R >>");
            objects.Add($"<< /Length {content.Length} >>\nstream\n{content}\nendstream");
        }

        objects[1] = $"<< /Type /Pages /Kids [{string.Join(' ', kids)}] /Count {kids.Count} >>";
        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(sb.Length);
            sb.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = sb.Length;
        sb.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{o:D10} 00000 n \n");
        }

        sb.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        var path = Path.Combine(Path.GetTempPath(), $"PdfViewer-search-{Environment.ProcessId}.pdf");
        File.WriteAllBytes(path, Encoding.Latin1.GetBytes(sb.ToString()));
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // still open somewhere: the temp folder is cleaned by the system
            }
        };

        return path;
    }

    private static string Page(int n)
    {
        var rnd = new Random(n);
        var c = new StringBuilder();
        c.Append(CultureInfo.InvariantCulture, $"BT /F3 14 Tf 1 0 0 1 60 790 Tm ({Escape($"Kapitel {n} - Prüfung und Lösung")}) Tj ET\n");
        for (var col = 0; col < 2; col++)
        {
            var x = 60 + (col * 250);
            for (var line = 0; line < 40; line++)
            {
                var sbLine = new StringBuilder();
                while (sbLine.Length < 38)
                {
                    sbLine.Append(Words[rnd.Next(Words.Length)]).Append(' ');
                }

                var text = sbLine.ToString().TrimEnd();
                if (line % 7 == 6)
                {
                    text += " Silben-";
                }

                c.Append(CultureInfo.InvariantCulture, $"BT /F1 9 Tf 1 0 0 1 {x} {760 - (line * 15)} Tm ({Escape(text)}) Tj ET\n");
                if (n % 5 == 0 && col == 0 && line == 20)
                {
                    c.Append("BT /F1 90 Tf 0.8 g 0.7071 0.7071 -0.7071 0.7071 120 200 Tm (ENTWURF) Tj ET 0 g\n");
                }
            }
        }

        c.Append(CultureInfo.InvariantCulture, $"BT /F1 7 Tf 1 0 0 1 60 40 Tm ({Escape($"1 Vgl. Müller, Grundsätze, S. {n}.")}) Tj ET\n");
        return c.ToString();
    }

    /// <summary>A PDF string literal in WinAnsi (Latin-1 for these letters); written with Latin-1, one byte per character.</summary>
    private static string Escape(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal);
}
