using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using PdfViewer.Core;
using PdfViewer.Core.Text;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using OcrWord = PdfViewer.Core.Text.OcrWord;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Measures what Windows OCR makes of the section sign (decision 158): a page with "§ 1", "§§ 3 ff.", "§ 433 Abs. 1 BGB"
/// and the look-alikes "SS 2026" and "S. 12", in every installed OCR language, several fonts, resolutions and
/// preprocessings, and how many signs are right after the correction (<see cref="SectionSignCorrector"/>, decision 159). Runs only on request and writes a table to the file named by the environment variable:
/// <c>$env:PDFVIEWER_OCR_MEASURE = "$env:TEMP\ocr.txt"; dotnet test --filter SectionSignOcrMeasurement</c>.
/// </summary>
public class SectionSignOcrMeasurement
{
    private const string Variable = "PDFVIEWER_OCR_MEASURE";

    /// <summary>Lines of the test image; the word after each section sign finds the place in the result.</summary>
    private static readonly string[] Lines =
    {
        "Nach § 1 Satz 2 gilt das nicht.",
        "Die §§ 3 ff. sind anzuwenden.",
        "Der Anspruch aus § 433 Abs. 1 BGB besteht.",
        "Vorlesung im SS 2026 und WS 2025.",
        "Siehe dazu S. 12 im Skript.",
        "Vgl. §§ 280, 281 BGB und § 8 StVO.",
        "Nach § 242 StGB und §§ 929 ff. BGB.",
    };

    private static readonly string[] Fonts = { "Times New Roman", "Georgia", "Cambria", "Arial", "Verdana", "Calibri", "Segoe UI", "Courier New" };

    private static readonly string[] Unchanged = { "SS 2026", "S. 12" };

    [OnRequestFact(Variable, "Messung, was die OCR von Windows aus „§“ macht (Entscheidung 158)")]
    public void Measure()
    {
        var jobs = (from language in OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag)
                    from font in Fonts
                    from setup in new[] { (150, "-"), (200, "-"), (300, "-"), (400, "-"), (300, "Schwelle"), (300, "Weichzeichner") }
                    select (language, font, dpi: setup.Item1, filter: setup.Item2)).ToList();
        var rows = new ConcurrentDictionary<int, string>();
        Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            var (language, font, dpi, filter) = jobs[i];
            rows[i] = Row(language, font, dpi, filter);
        });

        var report = new StringBuilder("Sprache\tSchrift\tdpi\tFilter\tms\t§ gelesen als\tSS 2026 / S. 12 unverändert\tnach der Korrektur richtig\tfalsch ersetzt\n");
        foreach (var row in rows.OrderBy(r => r.Key))
        {
            report.AppendLine(row.Value);
        }

        File.WriteAllText(Environment.GetEnvironmentVariable(Variable)!, report.ToString());
        Assert.Equal(jobs.Count, rows.Count);
    }

    private static string Row(string language, string font, int dpi, string filter)
    {
        var engine = OcrEngine.TryCreateFromLanguage(new global::Windows.Globalization.Language(language));
        var (pixels, width, height) = Render(font, dpi, filter);
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied);
        var sw = Stopwatch.StartNew();
        var result = engine.RecognizeAsync(bitmap).AsTask().GetAwaiter().GetResult();
        var ms = sw.ElapsedMilliseconds;
        var text = result.Lines.OrderBy(l => l.Words[0].BoundingRect.Y).Select(l => string.Join(' ', l.Words.Select(w => w.Text))).ToList();
        var corrected = Corrected(result, pixels, width, height);

        // Expected text around each sign: the word before it (or nothing) and the number after it.
        var readings = new List<string>();
        var right = 0;
        foreach (var line in Lines)
        {
            var words = line.Split(' ');
            for (var k = 1; k < words.Length - 1; k++)
            {
                if (words[k].Contains('§', StringComparison.Ordinal))
                {
                    readings.Add(words[k] + "=" + ReadingBetween(text, words[k - 1], words[k + 1]));
                    right += corrected.Exists(l => l.Contains($"{words[k]} {words[k + 1]}", StringComparison.Ordinal)) ? 1 : 0;
                }
            }
        }

        var all = string.Join('\n', text);
        var kept = string.Join(", ", Unchanged.Select(u => all.Contains(u, StringComparison.Ordinal) ? "ja" : "nein"));
        var wrong = corrected.Count(l => l.Contains("§ 2026", StringComparison.Ordinal) || l.Contains("§ 12", StringComparison.Ordinal));
        return string.Create(CultureInfo.InvariantCulture, $"{language}\t{font}\t{dpi}\t{filter}\t{ms}\t{string.Join(' ', readings)}\t{kept}\t{right}/{readings.Count}\t{wrong}");
    }

    /// <summary>The lines after the correction the app applies to OCR words.</summary>
    private static List<string> Corrected(OcrResult result, byte[] pixels, int width, int height)
    {
        var words = new List<OcrWord>();
        for (var i = 0; i < result.Lines.Count; i++)
        {
            words.AddRange(result.Lines[i].Words.Select(w => new OcrWord(w.Text, new RectD(w.BoundingRect.X, w.BoundingRect.Y, w.BoundingRect.Width, w.BoundingRect.Height), i)));
        }

        words.AddRange(UnreadSignFinder.Find(words, pixels, width, height, 1));
        return SectionSignCorrector.Correct(words).GroupBy(w => w.Line).Select(l => string.Join(' ', l.OrderBy(w => w.Box.Left).Select(w => w.Text))).ToList();
    }

    /// <summary>What the OCR read between two words of a line ("" = nothing, "?" = the words were not found).</summary>
    private static string ReadingBetween(List<string> lines, string before, string after)
    {
        foreach (var line in lines)
        {
            var words = line.Split(' ');
            for (var i = 0; i < words.Length; i++)
            {
                if (!string.Equals(words[i], before, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                for (var k = i + 1; k <= Math.Min(i + 2, words.Length - 1); k++)
                {
                    if (words[k] == after || (after == "1" && words[k] == "I"))
                    {
                        return k == i + 1 ? "(fehlt)" : words[i + 1];
                    }
                }
            }
        }

        return "?";
    }

    private static (byte[] Pixels, int Width, int Height) Render(string font, int dpi, string filter)
    {
        var scale = dpi / 72f;
        var width = (int)(300 * scale);
        var height = (int)(((Lines.Length * 22) + 30) * scale);
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bitmap))
        using (var f = new Font(font, 11 * scale, GraphicsUnit.Pixel))
        {
            g.Clear(Color.White);
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            for (var i = 0; i < Lines.Length; i++)
            {
                g.DrawString(Lines[i], f, Brushes.Black, 20 * scale, (15 + (i * 22)) * scale);
            }
        }

        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        var pixels = new byte[width * height * 4];
        Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        bitmap.UnlockBits(data);
        return (filter switch { "Schwelle" => Threshold(pixels), "Weichzeichner" => Blur(pixels, width, height), _ => pixels }, width, height);
    }

    private static byte[] Threshold(byte[] pixels)
    {
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = i % 4 == 3 || pixels[i] >= 150 ? (byte)255 : (byte)0;
        }

        return pixels;
    }

    /// <summary>3 × 3 mean of the (gray) image.</summary>
    private static byte[] Blur(byte[] pixels, int width, int height)
    {
        var result = (byte[])pixels.Clone();
        for (var y = 1; y < height - 1; y++)
        {
            for (var x = 1; x < width - 1; x++)
            {
                var sum = 0;
                for (var k = 0; k < 9; k++)
                {
                    sum += pixels[(((y + (k / 3) - 1) * width) + x + (k % 3) - 1) * 4];
                }

                result.AsSpan(((y * width) + x) * 4, 3).Fill((byte)(sum / 9));
            }
        }

        return result;
    }
}
