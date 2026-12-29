using System.Globalization;

namespace PdfViewer.Core.Archive;

/// <summary>
/// Glyph names, their characters and the simple encodings (ISO 32000-1, Annex D; the standard strings of the Compact Font Format,
/// Adobe Technical Note 5176, Appendix A). Names beyond the Latin ones are only known in the form "uniXXXX".
/// </summary>
internal static class GlyphNames
{
    public const string NotDef = ".notdef";

    /// <summary>The standard strings of the Compact Font Format by their numbers (0-390).</summary>
    public static readonly string[] Standard = (
        ".notdef space exclam quotedbl numbersign dollar percent ampersand quoteright parenleft parenright asterisk plus comma hyphen period slash " +
        "zero one two three four five six seven eight nine colon semicolon less equal greater question at " +
        "A B C D E F G H I J K L M N O P Q R S T U V W X Y Z bracketleft backslash bracketright asciicircum underscore quoteleft " +
        "a b c d e f g h i j k l m n o p q r s t u v w x y z braceleft bar braceright asciitilde " +
        "exclamdown cent sterling fraction yen florin section currency quotesingle quotedblleft guillemotleft guilsinglleft guilsinglright fi fl " +
        "endash dagger daggerdbl periodcentered paragraph bullet quotesinglbase quotedblbase quotedblright guillemotright ellipsis perthousand " +
        "questiondown grave acute circumflex tilde macron breve dotaccent dieresis ring cedilla hungarumlaut ogonek caron emdash " +
        "AE ordfeminine Lslash Oslash OE ordmasculine ae dotlessi lslash oslash oe germandbls " +
        "onesuperior logicalnot mu trademark Eth onehalf plusminus Thorn onequarter divide brokenbar degree thorn threequarters twosuperior " +
        "registered minus eth multiply threesuperior copyright " +
        "Aacute Acircumflex Adieresis Agrave Aring Atilde Ccedilla Eacute Ecircumflex Edieresis Egrave Iacute Icircumflex Idieresis Igrave Ntilde " +
        "Oacute Ocircumflex Odieresis Ograve Otilde Scaron Uacute Ucircumflex Udieresis Ugrave Yacute Ydieresis Zcaron " +
        "aacute acircumflex adieresis agrave aring atilde ccedilla eacute ecircumflex edieresis egrave iacute icircumflex idieresis igrave ntilde " +
        "oacute ocircumflex odieresis ograve otilde scaron uacute ucircumflex udieresis ugrave yacute ydieresis zcaron " +
        "exclamsmall Hungarumlautsmall dollaroldstyle dollarsuperior ampersandsmall Acutesmall parenleftsuperior parenrightsuperior twodotenleader " +
        "onedotenleader zerooldstyle oneoldstyle twooldstyle threeoldstyle fouroldstyle fiveoldstyle sixoldstyle sevenoldstyle eightoldstyle " +
        "nineoldstyle commasuperior threequartersemdash periodsuperior questionsmall asuperior bsuperior centsuperior dsuperior esuperior isuperior " +
        "lsuperior msuperior nsuperior osuperior rsuperior ssuperior tsuperior ff ffi ffl parenleftinferior parenrightinferior Circumflexsmall " +
        "hyphensuperior Gravesmall Asmall Bsmall Csmall Dsmall Esmall Fsmall Gsmall Hsmall Ismall Jsmall Ksmall Lsmall Msmall Nsmall Osmall Psmall " +
        "Qsmall Rsmall Ssmall Tsmall Usmall Vsmall Wsmall Xsmall Ysmall Zsmall colonmonetary onefitted rupiah Tildesmall exclamdownsmall centoldstyle " +
        "Lslashsmall Scaronsmall Zcaronsmall Dieresissmall Brevesmall Caronsmall Dotaccentsmall Macronsmall figuredash hypheninferior Ogoneksmall " +
        "Ringsmall Cedillasmall questiondownsmall oneeighth threeeighths fiveeighths seveneighths onethird twothirds zerosuperior foursuperior " +
        "fivesuperior sixsuperior sevensuperior eightsuperior ninesuperior zeroinferior oneinferior twoinferior threeinferior fourinferior " +
        "fiveinferior sixinferior seveninferior eightinferior nineinferior centinferior dollarinferior periodinferior commainferior Agravesmall " +
        "Aacutesmall Acircumflexsmall Atildesmall Adieresissmall Aringsmall AEsmall Ccedillasmall Egravesmall Eacutesmall Ecircumflexsmall " +
        "Edieresissmall Igravesmall Iacutesmall Icircumflexsmall Idieresissmall Ethsmall Ntildesmall Ogravesmall Oacutesmall Ocircumflexsmall " +
        "Otildesmall Odieresissmall OEsmall Oslashsmall Ugravesmall Uacutesmall Ucircumflexsmall Udieresissmall Yacutesmall Thornsmall " +
        "Ydieresissmall 001.000 001.001 001.002 001.003 Black Bold Book Light Medium Regular Roman Semibold").Split(' ');

    /// <summary>The characters of <see cref="Standard"/> 1 to 228.</summary>
    private const string StandardCharacters =
        " !\"#$%&\u2019()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_\u2018abcdefghijklmnopqrstuvwxyz{|}~" +
        "\u00A1\u00A2\u00A3\u2044\u00A5\u0192\u00A7\u00A4'\u201C\u00AB\u2039\u203A\uFB01\uFB02\u2013\u2020\u2021\u00B7\u00B6\u2022\u201A\u201E\u201D\u00BB\u2026\u2030" +
        "\u00BF`\u00B4\u02C6\u02DC\u00AF\u02D8\u02D9\u00A8\u02DA\u00B8\u02DD\u02DB\u02C7\u2014\u00C6\u00AA\u0141\u00D8\u0152\u00BA\u00E6\u0131\u0142\u00F8\u0153\u00DF" +
        "\u00B9\u00AC\u00B5\u2122\u00D0\u00BD\u00B1\u00DE\u00BC\u00F7\u00A6\u00B0\u00FE\u00BE\u00B2\u00AE\u2212\u00F0\u00D7\u00B3\u00A9" +
        "\u00C1\u00C2\u00C4\u00C0\u00C5\u00C3\u00C7\u00C9\u00CA\u00CB\u00C8\u00CD\u00CE\u00CF\u00CC\u00D1\u00D3\u00D4\u00D6\u00D2\u00D5\u0160\u00DA\u00DB\u00DC\u00D9\u00DD\u0178\u017D" +
        "\u00E1\u00E2\u00E4\u00E0\u00E5\u00E3\u00E7\u00E9\u00EA\u00EB\u00E8\u00ED\u00EE\u00EF\u00EC\u00F1\u00F3\u00F4\u00F6\u00F2\u00F5\u0161\u00FA\u00FB\u00FC\u00F9\u00FD\u00FF\u017E";

    /// <summary>More names of the Mac encoding and of Central European and Greek text.</summary>
    private const string More =
        "Euro=20AC notequal=2260 infinity=221E lessequal=2264 greaterequal=2265 partialdiff=2202 summation=2211 product=220F pi=03C0 integral=222B Omega=2126 " +
        "radical=221A approxequal=2248 Delta=2206 lozenge=25CA apple=F8FF nbspace=00A0 sfthyphen=00AD ff=FB00 ffi=FB03 ffl=FB04 figuredash=2012 " +
        "Amacron=0100 amacron=0101 Abreve=0102 abreve=0103 Aogonek=0104 aogonek=0105 Cacute=0106 cacute=0107 Ccaron=010C ccaron=010D Dcaron=010E dcaron=010F " +
        "Dcroat=0110 dcroat=0111 Emacron=0112 emacron=0113 Edotaccent=0116 edotaccent=0117 Eogonek=0118 eogonek=0119 Ecaron=011A ecaron=011B Gbreve=011E gbreve=011F " +
        "Imacron=012A imacron=012B Iogonek=012E iogonek=012F Idotaccent=0130 Lacute=0139 lacute=013A Lcaron=013D lcaron=013E Nacute=0143 nacute=0144 Ncaron=0147 ncaron=0148 " +
        "Omacron=014C omacron=014D Ohungarumlaut=0150 ohungarumlaut=0151 Racute=0154 racute=0155 Rcaron=0158 rcaron=0159 Sacute=015A sacute=015B Scedilla=015E scedilla=015F " +
        "Tcaron=0164 tcaron=0165 Umacron=016A umacron=016B Uring=016E uring=016F Uhungarumlaut=0170 uhungarumlaut=0171 Uogonek=0172 uogonek=0173 Zacute=0179 zacute=017A " +
        "Zdotaccent=017B zdotaccent=017C Alpha=0391 Beta=0392 Gamma=0393 Epsilon=0395 Zeta=0396 Eta=0397 Theta=0398 Iota=0399 Kappa=039A Lambda=039B Mu=039C Nu=039D Xi=039E " +
        "Omicron=039F Pi=03A0 Rho=03A1 Sigma=03A3 Tau=03A4 Upsilon=03A5 Phi=03A6 Chi=03A7 Psi=03A8 alpha=03B1 beta=03B2 gamma=03B3 delta=03B4 epsilon=03B5 zeta=03B6 eta=03B7 " +
        "theta=03B8 iota=03B9 kappa=03BA lambda=03BB nu=03BD xi=03BE omicron=03BF rho=03C1 sigma1=03C2 sigma=03C3 tau=03C4 upsilon=03C5 phi=03C6 chi=03C7 psi=03C8 omega=03C9";

    private static readonly Dictionary<string, char> Characters = CreateCharacters();

    private static readonly Dictionary<char, string> Names = CreateNames();

    /// <summary>Codes 0x80 to 0x9F of WinAnsiEncoding; the others are Latin-1. Unused codes show a bullet (Annex D.2, note 3).</summary>
    private const string WinAnsiUpper =
        "\u20AC\u2022\u201A\u0192\u201E\u2026\u2020\u2021\u02C6\u2030\u0160\u2039\u0152\u2022\u017D\u2022\u2022\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u02DC\u2122\u0161\u203A\u0153\u2022\u017E\u0178";

    /// <summary>Codes 0x80 to 0xFF of the Mac encoding (0xDB: the currency sign, as in PDF).</summary>
    private const string MacUpper =
        "\u00C4\u00C5\u00C7\u00C9\u00D1\u00D6\u00DC\u00E1\u00E0\u00E2\u00E4\u00E3\u00E5\u00E7\u00E9\u00E8\u00EA\u00EB\u00ED\u00EC\u00EE\u00EF\u00F1\u00F3\u00F2\u00F4\u00F6\u00F5\u00FA\u00F9\u00FB\u00FC" +
        "\u2020\u00B0\u00A2\u00A3\u00A7\u2022\u00B6\u00DF\u00AE\u00A9\u2122\u00B4\u00A8\u2260\u00C6\u00D8\u221E\u00B1\u2264\u2265\u00A5\u00B5\u2202\u2211\u220F\u03C0\u222B\u00AA\u00BA\u2126\u00E6\u00F8" +
        "\u00BF\u00A1\u00AC\u221A\u0192\u2248\u2206\u00AB\u00BB\u2026 \u00C0\u00C3\u00D5\u0152\u0153\u2013\u2014\u201C\u201D\u2018\u2019\u00F7\u25CA\u00FF\u0178\u2044\u00A4\u2039\u203A\uFB01\uFB02" +
        "\u2021\u00B7\u201A\u201E\u2030\u00C2\u00CA\u00C1\u00CB\u00C8\u00CD\u00CE\u00CF\u00CC\u00D3\u00D4\uF8FF\u00D2\u00DA\u00DB\u00D9\u0131\u02C6\u02DC\u00AF\u02D8\u02D9\u02DA\u00B8\u02DD\u02DB\u02C7";

    public static readonly string?[] StandardEncoding = CreateStandardEncoding();

    public static readonly string?[] WinAnsiEncoding = CreateEncoding(code => code switch
    {
        < 32 => null,
        127 => '\u2022',
        >= 0x80 and < 0xA0 => WinAnsiUpper[code - 0x80],
        0xA0 => ' ',
        0xAD => '-',
        _ => (char)code,
    });

    public static readonly string?[] MacRomanEncoding = CreateEncoding(code => code switch
    {
        < 32 or 127 => null,
        >= 0x80 => MacUpper[code - 0x80],
        _ => (char)code,
    });

    /// <summary>The encoding with this PDF name, or null for none or one that is not known here.</summary>
    public static string?[]? Encoding(string? name) => name switch
    {
        "/WinAnsiEncoding" => WinAnsiEncoding,
        "/MacRomanEncoding" => MacRomanEncoding,
        "/StandardEncoding" => StandardEncoding,
        _ => null,
    };

    /// <summary>The encodings the fonts Symbol and ZapfDingbats bring along (Annex D.5 and D.6), or null for any other name.</summary>
    public static string?[]? OfSymbolFont(string fontName) => fontName switch
    {
        "Symbol" => SymbolEncoding,
        "ZapfDingbats" => DingbatsEncoding,
        _ => null,
    };

    private static readonly string?[] SymbolEncoding = FromList(
        (32, "space exclam universal numbersign existential percent ampersand suchthat parenleft parenright asteriskmath plus comma minus period slash " +
             "zero one two three four five six seven eight nine colon semicolon less equal greater question congruent " +
             "Alpha Beta Chi Delta Epsilon Phi Gamma Eta Iota theta1 Kappa Lambda Mu Nu Omicron Pi Theta Rho Sigma Tau Upsilon sigma1 Omega Xi Psi Zeta " +
             "bracketleft therefore bracketright perpendicular underscore radicalex " +
             "alpha beta chi delta epsilon phi gamma eta iota phi1 kappa lambda mu nu omicron pi theta rho sigma tau upsilon omega1 omega xi psi zeta braceleft bar braceright similar"),
        (160, "Euro Upsilon1 minute lessequal fraction infinity florin club diamond heart spade arrowboth arrowleft arrowup arrowright arrowdown " +
              "degree plusminus second greaterequal multiply proportional partialdiff bullet divide notequal equivalence approxequal ellipsis arrowvertex arrowhorizex carriagereturn " +
              "aleph Ifraktur Rfraktur weierstrass circlemultiply circleplus emptyset intersection union propersuperset reflexsuperset notsubset propersubset reflexsubset element notelement " +
              "angle gradient registerserif copyrightserif trademarkserif product radical dotmath logicalnot logicaland logicalor arrowdblboth arrowdblleft arrowdblup arrowdblright arrowdbldown " +
              "lozenge angleleft registersans copyrightsans trademarksans summation parenlefttp parenleftex parenleftbt bracketlefttp bracketleftex bracketleftbt bracelefttp braceleftmid braceleftbt braceex"),
        (241, "angleright integral integraltp integralex integralbt parenrighttp parenrightex parenrightbt bracketrighttp bracketrightex bracketrightbt bracerighttp bracerightmid bracerightbt"));

    private static readonly string?[] DingbatsEncoding = FromList(
        (32, "space a1 a2 a202 a3 a4 a5 a119 a118 a117 a11 a12 a13 a14 a15 a16 a105 a17 a18 a19 a20 a21 a22 a23 a24 a25 a26 a27 a28 a6 a7 a8 a9 a10 a29 a30 a31 a32 a33 a34 a35 a36 a37 a38 a39 a40 " +
             "a41 a42 a43 a44 a45 a46 a47 a48 a49 a50 a51 a52 a53 a54 a55 a56 a57 a58 a59 a60 a61 a62 a63 a64 a65 a66 a67 a68 a69 a70 a71 a72 a73 a74 a203 a75 a204 a76 a77 a78 a79 a81 a82 a83 a84 a97 a98 a99 a100"),
        (128, "a89 a90 a93 a94 a91 a92 a205 a85 a206 a86 a87 a88 a95 a96"),
        (161, "a101 a102 a103 a104 a106 a107 a108 a112 a111 a110 a109 a120 a121 a122 a123 a124 a125 a126 a127 a128 a129 a130 a131 a132 a133 a134 a135 a136 a137 a138 a139 a140 a141 a142 a143 a144 a145 a146 " +
              "a147 a148 a149 a150 a151 a152 a153 a154 a155 a156 a157 a158 a159 a160 a161 a163 a164 a196 a165 a192 a166 a167 a168 a169 a170 a171 a172 a173 a162 a174 a175 a176 a177 a178 a179 a193 a180 a199 a181 a200 a182"),
        (241, "a201 a183 a184 a197 a185 a194 a198 a186 a195 a187 a188 a189 a190 a191"));

    private static string?[] FromList(params (int First, string Names)[] parts)
    {
        var result = new string?[256];
        foreach (var (first, names) in parts)
        {
            var code = first;
            foreach (var name in names.Split(' '))
            {
                result[code++] = name;
            }
        }

        return result;
    }

    /// <summary>The character of a glyph name, or null if it is not known.</summary>
    public static int? Character(string name)
    {
        if (Characters.TryGetValue(name, out var c))
        {
            return c;
        }

        var hex = name.StartsWith("uni", StringComparison.Ordinal) && name.Length == 7 ? name.AsSpan(3)
            : name.StartsWith('u') && name.Length is >= 5 and <= 7 ? name.AsSpan(1) : default;
        return !hex.IsEmpty && int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code) && code is > 0 and <= 0x10FFFF and not (>= 0xD800 and < 0xE000) ? code : null;
    }

    public static string? NameOf(char character) => Names.GetValueOrDefault(character);

    /// <summary>The code of a character in the Mac encoding, or -1.</summary>
    public static int MacCode(int character) => character is >= 32 and < 127 ? character : character is > 127 and <= char.MaxValue && MacUpper.IndexOf((char)character) is >= 0 and var i ? i + 0x80 : -1;

    private static Dictionary<string, char> CreateCharacters()
    {
        var result = new Dictionary<string, char>(StringComparer.Ordinal);
        for (var i = 0; i < StandardCharacters.Length; i++)
        {
            result.Add(Standard[i + 1], StandardCharacters[i]);
        }

        foreach (var entry in More.Split(' '))
        {
            var separator = entry.IndexOf('=', StringComparison.Ordinal);
            result.Add(entry[..separator], (char)int.Parse(entry.AsSpan(separator + 1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
        }

        return result;
    }

    private static Dictionary<char, string> CreateNames()
    {
        var result = new Dictionary<char, string>();
        foreach (var (name, character) in Characters)
        {
            result.TryAdd(character, name);
        }

        return result;
    }

    private static string?[] CreateEncoding(Func<int, char?> characterOf)
    {
        var result = new string?[256];
        for (var code = 0; code < 256; code++)
        {
            result[code] = characterOf(code) is { } c ? Names.GetValueOrDefault(c) : null;
        }

        return result;
    }

    private static string?[] CreateStandardEncoding()
    {
        // The codes are used in the order of the standard strings, with gaps.
        var result = new string?[256];
        var next = 1;
        foreach (var (first, last) in new[]
        {
            (32, 126), (161, 175), (177, 180), (182, 189), (191, 191), (193, 200), (202, 203), (205, 208), (225, 225), (227, 227), (232, 235), (241, 241), (245, 245), (248, 251),
        })
        {
            for (var code = first; code <= last; code++)
            {
                result[code] = Standard[next++];
            }
        }

        return result;
    }
}
