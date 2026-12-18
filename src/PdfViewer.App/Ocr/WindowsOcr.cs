using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using PdfViewer.Core;
using PdfViewer.Core.Text;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using OcrWord = PdfViewer.Core.Text.OcrWord;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Ocr;

/// <summary>
/// Text recognition with the OCR engine built into Windows (Windows.Media.Ocr): part of the operating system, no
/// additional component or license. Uses the first available language of the user profile, else German, else any
/// installed OCR language. Unavailable (no OCR language installed) means: no OCR, the PDF's text layer stays as is.
/// </summary>
internal static class WindowsOcr
{
    private static readonly Lazy<OcrEngine?> Engine = new(Create, LazyThreadSafetyMode.ExecutionAndPublication);

    // One recognition at a time: the engine is shared by all documents and windows.
    private static readonly object Gate = new();

    public static bool IsAvailable => Engine.Value is not null;

    /// <summary>Language the engine reads (e.g. "de-DE"); null without an engine.</summary>
    public static string? LanguageTag => Engine.Value?.RecognizerLanguage.LanguageTag;

    /// <summary>Largest width or height of an image the engine accepts, in pixels.</summary>
    public static int MaxImageDimension => (int)OcrEngine.MaxImageDimension;

    /// <summary>
    /// Recognizes the words of a BGRA image (<paramref name="width"/> × <paramref name="height"/>, stride width × 4).
    /// Boxes are returned in points: pixel coordinates divided by <paramref name="pixelsPerPoint"/>.
    /// </summary>
    public static List<OcrWord> Recognize(byte[] bgra, int width, int height, double pixelsPerPoint, CancellationToken cancellationToken)
    {
        var words = new List<OcrWord>();
        if (Engine.Value is not { } engine)
        {
            return words;
        }

        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(bgra.AsBuffer(0, width * height * 4), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied);
        OcrResult result;
        lock (Gate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result = engine.RecognizeAsync(bitmap).AsTask(cancellationToken).GetAwaiter().GetResult();
        }

        for (var li = 0; li < result.Lines.Count; li++)
        {
            foreach (var word in result.Lines[li].Words)
            {
                var r = word.BoundingRect;
                var box = new RectD(r.X / pixelsPerPoint, r.Y / pixelsPerPoint, r.Width / pixelsPerPoint, r.Height / pixelsPerPoint);
                words.Add(new OcrWord(word.Text, box, li));
            }
        }

        return words;
    }

    private static OcrEngine? Create()
    {
        try
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages()
                ?? OcrEngine.TryCreateFromLanguage(new Language("de-DE"))
                ?? OcrEngine.AvailableRecognizerLanguages.Select(OcrEngine.TryCreateFromLanguage).FirstOrDefault(e => e is not null);
            AppLog.Info(LogCategory.General, engine is null ? "ocr: no OCR language installed" : $"ocr: engine language {engine.RecognizerLanguage.LanguageTag}");
            return engine;
        }
        catch (Exception ex)
        {
            AppLog.Warning(LogCategory.Exception, $"ocr: engine not available: {ex.Message}");
            return null;
        }
    }
}
