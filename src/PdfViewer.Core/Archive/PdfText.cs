using System.Text;
using PdfViewer.Core.Security;

namespace PdfViewer.Core.Archive;

/// <summary>Text strings of a PDF (ISO 32000-1, 7.9.2.2).</summary>
internal static class PdfText
{
    /// <summary>PDFDocEncoding from 0x80 to 0xA0; the rest is Latin-1.</summary>
    private const string Special =
        "\u2022\u2020\u2021\u2026\u2014\u2013\u0192\u2044\u2039\u203A\u2212\u2030\u201E\u201C\u201D\u2018\u2019\u201A\u2122\uFB01\uFB02\u0141\u0152\u0160\u0178\u017D\u0131\u0142\u0153\u0161\u017E\uFFFD\u20AC";

    public static string TextOf(PdfString value) => value.Bytes switch
    {
        [0xFE, 0xFF, .. var rest] => Encoding.BigEndianUnicode.GetString(rest),
        [0xFF, 0xFE, .. var rest] => Encoding.Unicode.GetString(rest),
        [0xEF, 0xBB, 0xBF, .. var rest] => Encoding.UTF8.GetString(rest),
        var bytes => string.Concat(bytes.Select(b => b is >= 0x80 and <= 0xA0 ? Special[b - 0x80] : (char)b)),
    };

    public static PdfString ToPdf(string text) =>
        text.All(char.IsAscii) ? new PdfString(Encoding.ASCII.GetBytes(text)) : new PdfString(new byte[] { 0xFE, 0xFF }.Concat(Encoding.BigEndianUnicode.GetBytes(text)).ToArray());
}
