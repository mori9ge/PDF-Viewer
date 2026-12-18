using System.Collections.Frozen;

namespace PdfViewer.Core.Text;

/// <summary>Variants of the Base-14 font Helvetica used for text boxes.</summary>
public enum TextBoxFont
{
    Helvetica,
    HelveticaBold,
    HelveticaOblique,
    HelveticaBoldOblique,
}

/// <summary>
/// Advance widths of the Base-14 fonts Helvetica and Helvetica-Bold for the 218 characters of the WinAnsi encoding, in
/// 1/1000 em (decision 44). Read once from PDFium's standard fonts (identical to Adobe's AFM values); the oblique
/// variants have the widths of the upright ones. These characters are what text boxes support: other characters are
/// rejected on input. Line metrics are shared by the layout, the editor, the display and the appearance stream.
/// </summary>
public static class StandardFontMetrics
{
    /// <summary>Ascender of PDFium's Helvetica in 1/1000 em (glyph tops never reach above).</summary>
    public const double Ascent = 905;

    /// <summary>Descender in 1/1000 em (negative).</summary>
    public const double Descent = -211;

    /// <summary>The supported characters in WinAnsi order (printable ASCII, the 0x80-0x9F block, Latin-1).</summary>
    public const string Characters =
        " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~" +
        "€‚ƒ„…†‡ˆ‰Š‹ŒŽ‘’“”•–—˜™š›œžŸ" +
        " ¡¢£¤¥¦§¨©ª«¬­®¯°±²³´µ¶·¸¹º»¼½¾¿" +
        "ÀÁÂÃÄÅÆÇÈÉÊËÌÍÎÏÐÑÒÓÔÕÖ×ØÙÚÛÜÝÞß" +
        "àáâãäåæçèéêëìíîïðñòóôõö÷øùúûüýþÿ";

    private static readonly short[] RegularWidths =
    {
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556,
        278, 278, 584, 584, 584, 556, 1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, 667, 778, 722, 667,
        611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556, 333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833,
        556, 556, 556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584,
        556, 222, 556, 333, 1000, 556, 556, 333, 1000, 667, 333, 1000, 611, 222, 222, 333, 333, 350, 556, 1000, 333, 1000, 500, 333, 944, 500, 667,
        278, 333, 556, 556, 556, 556, 260, 556, 333, 737, 370, 556, 584, 278, 737, 552, 400, 549, 333, 333, 333, 576, 537, 333, 333, 333, 365, 556, 834, 834, 834, 611,
        667, 667, 667, 667, 667, 667, 1000, 722, 667, 667, 667, 667, 278, 278, 278, 278, 722, 722, 778, 778, 778, 778, 778, 584, 778, 722, 722, 722, 722, 667, 667, 611,
        556, 556, 556, 556, 556, 556, 889, 500, 556, 556, 556, 556, 278, 278, 278, 278, 556, 556, 556, 556, 556, 556, 556, 549, 611, 556, 556, 556, 556, 500, 556, 500,
    };

    private static readonly short[] BoldWidths =
    {
        278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556,
        333, 333, 584, 584, 584, 611, 975, 722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778, 667, 778, 722, 667,
        611, 722, 667, 944, 667, 667, 611, 333, 278, 333, 584, 556, 333, 556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889,
        611, 611, 611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500, 389, 280, 389, 584,
        556, 278, 556, 500, 1000, 556, 556, 333, 1000, 667, 333, 1000, 611, 278, 278, 500, 500, 350, 556, 1000, 333, 1000, 556, 333, 944, 500, 667,
        278, 333, 556, 556, 556, 556, 280, 556, 333, 737, 370, 556, 584, 278, 737, 552, 400, 549, 333, 333, 333, 576, 556, 333, 333, 333, 365, 556, 834, 834, 834, 611,
        722, 722, 722, 722, 722, 722, 1000, 722, 667, 667, 667, 667, 278, 278, 278, 278, 722, 722, 778, 778, 778, 778, 778, 584, 778, 722, 722, 722, 722, 667, 667, 611,
        556, 556, 556, 556, 556, 556, 889, 556, 556, 556, 556, 556, 278, 278, 278, 278, 611, 611, 611, 611, 611, 611, 611, 549, 611, 611, 611, 611, 611, 556, 611, 556,
    };

    private static readonly FrozenDictionary<char, int> Index = Characters.Select((c, i) => (c, i)).ToFrozenDictionary(x => x.c, x => x.i);

    /// <summary>The character can be written with the Base-14 font (WinAnsi). Line breaks are handled by the layout.</summary>
    public static bool IsSupported(char c) => Index.ContainsKey(c);

    /// <summary>The characters of <paramref name="text"/> that are not supported (no line breaks), distinct, in order.</summary>
    public static IReadOnlyList<char> Unsupported(string text) =>
        text.Where(c => c is not ('\n' or '\r') && !IsSupported(c)).Distinct().ToList();

    /// <summary>Advance width in 1/1000 em (0 for unsupported characters).</summary>
    public static int Width(char c, TextBoxFont font) =>
        Index.TryGetValue(c, out var i) ? (IsBold(font) ? BoldWidths[i] : RegularWidths[i]) : 0;

    public static bool IsBold(TextBoxFont font) => font is TextBoxFont.HelveticaBold or TextBoxFont.HelveticaBoldOblique;

    public static bool IsItalic(TextBoxFont font) => font is TextBoxFont.HelveticaOblique or TextBoxFont.HelveticaBoldOblique;

    public static TextBoxFont FontOf(bool bold, bool italic) => (bold, italic) switch
    {
        (true, true) => TextBoxFont.HelveticaBoldOblique,
        (true, false) => TextBoxFont.HelveticaBold,
        (false, true) => TextBoxFont.HelveticaOblique,
        _ => TextBoxFont.Helvetica,
    };

    /// <summary>PostScript name of the Base-14 font.</summary>
    public static string BaseFontName(TextBoxFont font) => font switch
    {
        TextBoxFont.HelveticaBold => "Helvetica-Bold",
        TextBoxFont.HelveticaOblique => "Helvetica-Oblique",
        TextBoxFont.HelveticaBoldOblique => "Helvetica-BoldOblique",
        _ => "Helvetica",
    };

    /// <summary>Resource name in /DA (the usual AcroForm names).</summary>
    public static string ResourceName(TextBoxFont font) => font switch
    {
        TextBoxFont.HelveticaBold => "HeBo",
        TextBoxFont.HelveticaOblique => "HeOb",
        TextBoxFont.HelveticaBoldOblique => "HeBO",
        _ => "Helv",
    };

    /// <summary>The font of a /DA resource or base font name (unknown names: Helvetica).</summary>
    public static TextBoxFont FromName(string name) => name switch
    {
        "HeBo" => TextBoxFont.HelveticaBold,
        "HeOb" => TextBoxFont.HelveticaOblique,
        "HeBO" or "HeBI" => TextBoxFont.HelveticaBoldOblique,
        _ => FontOf(name.Contains("Bold", StringComparison.OrdinalIgnoreCase) || name.Contains("Bd", StringComparison.Ordinal),
            name.Contains("Oblique", StringComparison.OrdinalIgnoreCase) || name.Contains("Italic", StringComparison.OrdinalIgnoreCase)),
    };
}
