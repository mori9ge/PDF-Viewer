using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.Core.Limits;
using PdfViewer.Pdfium;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Phase P (decisions 107–110): oversized files through the real window. Every refused path (drop onto the
/// thumbnails, paste of image data, insert of a TIFF with too many pages, opening a PDF with a huge or large MediaBox)
/// must leave tabs, pages and the undo history as they were; the question and the warnings are recorded instead of
/// shown (<see cref="MainWindow.AskOversized"/>, <see cref="MainWindow.ShowWarning"/>). The files are made here, small on
/// disk: a 12.000 × 12.000 pixel 1-bit PNG, a TIFF with 501 pages, one-page PDFs with a MediaBox of 10⁹ and
/// 20.000 × 30.000 pt.
/// </summary>
internal sealed partial class UiTest
{
    private async Task LimitsScenarioAsync()
    {
        var dir = Path.Combine(_outDir, "limits");
        Directory.CreateDirectory(dir);
        var hugePng = WriteBlackPng(Path.Combine(dir, "riesig.png"), 12_000, 12_000);
        var manyPages = WriteSmallTiff(Path.Combine(dir, "viele-seiten.tif"), ResourceLimits.MaxImageFrames + 1);
        var hugeBox = WritePagePdf(Path.Combine(dir, "riesige-mediabox.pdf"), 1e9, 1e9);
        var largeBox = WritePagePdf(Path.Combine(dir, "plan-20x30-tausend-pt.pdf"), 20_000, 30_000);
        var smallPng = WriteTestImage(Path.Combine(dir, "klein.png"), new PngBitmapEncoder());

        var questions = new List<string>();
        var warnings = new List<string>();
        var answer = false;
        var (ask, warn) = (_window.AskOversized, _window.ShowWarning);
        _window.AskOversized = (file, verdict) =>
        {
            questions.Add($"{file}: {verdict.Reason}");
            return answer;
        };
        _window.ShowWarning = (title, text) => warnings.Add($"{title}: {text.Replace(Environment.NewLine, " ", StringComparison.Ordinal)}");
        try
        {
            await _window.OpenFileForTestAsync(_firstPdf!);
            await WaitIdleAsync();
            var model = Session.Model;
            var (pages, tabs, canUndo, live) = (model.Count, _window.TabCountForTest, model.CanUndo, PdfiumDocument.LiveCount);
            string State() => $"pages {Session.Model.Count} (before {pages}), tabs {_window.TabCountForTest} (before {tabs}), undo {Session.Model.CanUndo} (before {canUndo})";

            // An image beyond 100 megapixels, dropped onto the thumbnails: rejected on its header, nothing inserted.
            warnings.Clear();
            await SimulateDropAsync("thumbnails, 144 megapixel PNG", Thumbnails, new[] { hugePng }, waitForChange: false);
            await WaitForAsync(() => warnings.Count > 0);
            Log($"P limits drop huge png: warnings {warnings.Count} \"{warnings.FirstOrDefault()}\", questions {questions.Count}, {State()}");

            // The same image as clipboard data ("PNG" format): copied only, checked in the background.
            warnings.Clear();
            var data = new DataObject();
            data.SetData("PNG", new MemoryStream(File.ReadAllBytes(hugePng)));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var paste = _window.PasteImageAsync(data);
            var uiMs = sw.Elapsed.TotalMilliseconds; // until the first await: the part on the UI thread
            await paste;
            Log(string.Create(CultureInfo.InvariantCulture, $"P limits paste huge png: on the UI thread {uiMs:F0} ms, warnings {warnings.Count} \"{warnings.FirstOrDefault()}\", {State()}"));

            // A TIFF with 501 pages inserted from a file: rejected on its page count.
            warnings.Clear();
            await _window.InsertFilesAsync(new[] { manyPages }, Session.Model.Count);
            Log($"P limits insert tiff 501 pages: warnings {warnings.Count} \"{warnings.FirstOrDefault()}\", {State()}");

            // A PDF with a MediaBox of 10^9 pt opened as a tab: rejected with the reason, no tab remains.
            _window.LastOpenError = null;
            await _window.OpenFilesHereAsync(new[] { hugeBox });
            Log($"P limits open huge mediabox: error \"{_window.LastOpenError}\", questions {questions.Count}, {State()}");

            // 20.000 × 30.000 pt: asked; "Nein" opens nothing, "Ja" opens it as a tab.
            questions.Clear();
            await _window.OpenFilesHereAsync(new[] { largeBox });
            Log($"P limits open large mediabox, answer no: questions {questions.Count} \"{questions.FirstOrDefault()}\", status \"{_window.StatusForTest}\", {State()}");
            answer = true;
            await _window.OpenFilesHereAsync(new[] { largeBox });
            await WaitIdleAsync();
            Log($"P limits open large mediabox, answer yes: questions {questions.Count}, tabs {_window.TabCountForTest}, active \"{Path.GetFileName(Session.FilePath)}\", pages {Session.Model.Count}");
            CaptureWindow("P-limits-large-mediabox");
            _window.HandleTabShortcut(System.Windows.Input.Key.W, System.Windows.Input.ModifierKeys.Control);
            await WaitIdleAsync();

            // Ordinary files still open and insert without a question.
            questions.Clear();
            warnings.Clear();
            await _window.InsertFilesAsync(new[] { smallPng }, Session.Model.Count);
            Log($"P limits insert small png: questions {questions.Count}, warnings {warnings.Count}, pages {pages} -> {Session.Model.Count}, undo {Session.Model.CanUndo}");
            Session.Model.Undo();
            Log($"P limits after undo: {State()}");

            // Every document of the scenario is closed with its tab (the refused ones were never kept).
            _window.DiscardAllTabsForTest();
            await WaitForAsync(() => PdfiumDocument.LiveCount <= live - 1);
            Log($"P limits documents open after closing all tabs: {PdfiumDocument.LiveCount} (at the start {live} with one tab)");
            await _window.OpenFileForTestAsync(_firstPdf!);

            // The question as the user sees it.
            await CaptureDialogAsync(ConfirmDialog.CreateForTest("Große Datei öffnen?",
                $"„plan.pdf“\n\n{ResourceLimits.CheckPageSize(20_000, 30_000).Reason}\n\nTrotzdem öffnen?"), dir, "P-limits-question");
        }
        finally
        {
            (_window.AskOversized, _window.ShowWarning) = (ask, warn);
        }
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }
    }

    /// <summary>A black 1-bit PNG (WPF encoder; the pixels are width × height / 8 bytes, the file a few hundred KB).</summary>
    private static string WriteBlackPng(string path, int width, int height)
    {
        var stride = (width + 7) / 8;
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.BlackWhite, null, new byte[stride * height], stride);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
        return path;
    }

    /// <summary>A TIFF with <paramref name="frames"/> black 16 × 16 pages.</summary>
    private static string WriteSmallTiff(string path, int frames)
    {
        var page = BitmapFrame.Create(BitmapSource.Create(16, 16, 96, 96, PixelFormats.BlackWhite, null, new byte[32], 2));
        var encoder = new TiffBitmapEncoder { Compression = TiffCompressOption.Ccitt4 };
        for (var i = 0; i < frames; i++)
        {
            encoder.Frames.Add(page);
        }

        using var file = File.Create(path);
        encoder.Save(file);
        return path;
    }

    /// <summary>A one-page PDF with the given MediaBox in points and one line of text (ASCII, classic xref table).</summary>
    private static string WritePagePdf(string path, double width, double height)
    {
        var box = string.Create(CultureInfo.InvariantCulture, $"[0 0 {width:0.######} {height:0.######}]");
        const string Text = "BT /F1 24 Tf 72 72 Td (Oversized page) Tj ET";
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox {box} /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            string.Create(CultureInfo.InvariantCulture, $"<< /Length {Text.Length} >>\nstream\n{Text}\nendstream"),
        };
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = pdf.Length;
        pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            pdf.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        pdf.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        File.WriteAllText(path, pdf.ToString(), Encoding.ASCII);
        return path;
    }
}
