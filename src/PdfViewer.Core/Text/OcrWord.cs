namespace PdfViewer.Core.Text;

/// <summary>A word recognized by OCR on the upright page image (see <see cref="OcrTextMerger"/>).</summary>
/// <param name="Text">Recognized characters (no spaces).</param>
/// <param name="Box">
/// Box in page points on the <b>upright</b> page: the displayed page turned so that its main text reads left to right,
/// origin top-left, Y down (see <see cref="OcrTextMerger.UprightRotation"/>).
/// </param>
/// <param name="Line">Index of the OCR line the word belongs to; words of one line share their vertical extent.</param>
public readonly record struct OcrWord(string Text, RectD Box, int Line);
