using PdfViewer.Core.Security;

namespace PdfViewer.Core.Archive;

/// <summary>What keeps a font from fulfilling PDF/A.</summary>
internal enum FontProblem
{
    None,

    /// <summary>The font file is not in the document.</summary>
    NotEmbedded,

    /// <summary>The embedded font file cannot be read.</summary>
    Damaged,

    /// <summary>A character on a page has no glyph in the embedded font, or shows the one for missing characters.</summary>
    GlyphMissing,

    /// <summary>The widths of the document and of the font file differ.</summary>
    Widths,

    /// <summary>The entries of the font contradict each other or are missing.</summary>
    Entries,

    /// <summary>The program has no means to judge this kind of font (predefined East Asian character maps, expert encodings).</summary>
    NotCheckable,
}

/// <summary>The character codes a document shows with one font.</summary>
internal sealed class FontUse
{
    /// <summary>Codes (simple fonts) or character identifiers (composite fonts) that are drawn.</summary>
    public HashSet<int> Visible { get; } = new();

    /// <summary>Those only written invisibly (text layer of a scan).</summary>
    public HashSet<int> Invisible { get; } = new();
}

/// <summary>
/// A font of the document as PDF/A looks at it (ISO 19005-2, 6.2.11): which glyph a character gets, and whether glyph, widths and
/// entries fit together. The mapping follows ISO 32000-1, 9.6.6 and 9.7; for the many TrueType fonts whose entries contradict each other it
/// follows PDFium, so that a repaired font looks like it did in this program.
/// </summary>
internal sealed class ArchiveFont
{
    /// <summary>Largest allowed difference between the two widths, in thousandths of the font size.</summary>
    public const double WidthTolerance = 1;

    private readonly PdfGraph _graph;
    private readonly string?[]? _baseEncoding;
    private readonly Dictionary<int, string> _differences = new();
    private readonly Dictionary<int, double> _cidWidths = new();
    private readonly double _defaultWidth = 1000;
    private readonly byte[]? _cidToGid;

    public ArchiveFont(PdfGraph graph, PdfDict font)
    {
        _graph = graph;
        Font = font;
        Subtype = graph.Name(font["/Subtype"]) ?? string.Empty;
        IsComposite = Subtype == "/Type0";
        Carrier = IsComposite && graph.Array(font["/DescendantFonts"]) is { Items.Count: > 0 } descendants ? graph.Dict(descendants.Items[0]) ?? font : font;
        Descriptor = graph.Dict(Carrier["/FontDescriptor"]);
        Name = PdfGraph.Decode(graph.Name(font["/BaseFont"]) ?? string.Empty);
        IsSymbolic = ((graph.Integer(Descriptor?["/Flags"]) ?? 0) & 4) != 0;
        LoadProgram();
        if (IsComposite)
        {
            Map = CharacterMap.Of(graph, font["/Encoding"]);
            _defaultWidth = graph.Number(Carrier["/DW"]) ?? 1000;
            ReadCidWidths(graph.Array(Carrier["/W"]));
            _cidToGid = graph.Stream(Carrier["/CIDToGIDMap"]) is { } map ? StreamCodec.Decode(graph, map) : null;
        }
        else
        {
            EncodingName = graph.Name(font["/Encoding"]);
            var encoding = graph.Dict(font["/Encoding"]);
            HasEncoding = EncodingName is not null || encoding is not null;
            EncodingName ??= graph.Name(encoding?["/BaseEncoding"]);
            _baseEncoding = GlyphNames.Encoding(EncodingName);
            ReadDifferences(graph.Array(encoding?["/Differences"]));
        }
    }

    public PdfDict Font { get; }

    public string Subtype { get; }

    public bool IsComposite { get; }

    /// <summary>The dictionary with descriptor and widths: the font itself, or the one below a composite font.</summary>
    public PdfDict Carrier { get; }

    public PdfDict? Descriptor { get; }

    /// <summary>The name in the document (characters stand for one byte each).</summary>
    public string Name { get; }

    public bool IsType3 => Subtype == "/Type3";

    public bool IsSymbolic { get; }

    public bool HasEncoding { get; }

    public string? EncodingName { get; }

    public IReadOnlyDictionary<int, string> Differences => _differences;

    public CharacterMap? Map { get; }

    /// <summary>The embedded font, null if there is none or it is damaged.</summary>
    public FontProgram? Program { get; private set; }

    /// <summary>The key of the descriptor that holds the font file, or null.</summary>
    public string? FileKey { get; private set; }

    /// <summary>One of the 14 fonts every viewer has: it may lack widths and descriptor (ISO 32000-1, 9.6.2.2).</summary>
    public bool IsStandard14 => !IsComposite && Subtype == "/Type1" && Standard14.Contains(Name);

    private static readonly HashSet<string> Standard14 = new(StringComparer.Ordinal)
    {
        "Helvetica", "Helvetica-Bold", "Helvetica-Oblique", "Helvetica-BoldOblique", "Times-Roman", "Times-Bold", "Times-Italic", "Times-BoldItalic",
        "Courier", "Courier-Bold", "Courier-Oblique", "Courier-BoldOblique", "Symbol", "ZapfDingbats",
    };

    // ---------------------------------------------------------------- reading

    private void LoadProgram()
    {
        foreach (var key in new[] { "/FontFile", "/FontFile2", "/FontFile3" })
        {
            if (Descriptor?[key] is not { } value || _graph.Resolve(value) is null)
            {
                continue;
            }

            FileKey = key;
            if (_graph.Stream(value) is { } stream && StreamCodec.Decode(_graph, stream) is { } data)
            {
                Program = Parse(data);
            }

            return;
        }
    }

    /// <summary>The font in these bytes, whatever kind it is; null if it is damaged.</summary>
    public static FontProgram? Parse(byte[] data)
    {
        try
        {
            return data.Length < 4 ? null
                : data[0] == 0x80 || (data[0] == '%' && data[1] == '!') ? new Type1Font(data)
                : data[0] == 1 && data[1] == 0 && data[2] is >= 4 and < 32 ? new CffFont(data)
                : new SfntFont(data);
        }
        catch (Exception ex) when (ex is InvalidDataException or OverflowException or ArgumentException or FormatException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    private void ReadDifferences(PdfArray? differences)
    {
        var code = 0;
        foreach (var item in differences?.Items ?? new List<PdfValue>())
        {
            if (_graph.Name(item) is { } name)
            {
                if (code is >= 0 and < 256)
                {
                    _differences[code] = PdfGraph.Decode(name);
                }

                code++;
            }
            else
            {
                code = _graph.Integer(item) ?? code;
            }
        }
    }

    private void ReadCidWidths(PdfArray? widths)
    {
        var items = widths?.Items ?? new List<PdfValue>();
        for (var i = 0; i + 1 < items.Count;)
        {
            if (_graph.Integer(items[i]) is not { } first || first < 0)
            {
                return;
            }

            if (_graph.Array(items[i + 1]) is { } list)
            {
                for (var k = 0; k < list.Items.Count; k++)
                {
                    if (_graph.Number(list.Items[k]) is { } width)
                    {
                        _cidWidths[first + k] = width;
                    }
                }

                i += 2;
            }
            else if (i + 2 < items.Count && _graph.Integer(items[i + 1]) is { } last && _graph.Number(items[i + 2]) is { } same)
            {
                for (var cid = first; cid <= Math.Min(last, 0xFFFF); cid++)
                {
                    _cidWidths[cid] = same;
                }

                i += 3;
            }
            else
            {
                return;
            }
        }
    }

    /// <summary>Notes the characters of a string.</summary>
    public void Read(ReadOnlySpan<byte> text, HashSet<int> codes)
    {
        if (!IsComposite)
        {
            foreach (var b in text)
            {
                codes.Add(b);
            }
        }
        else
        {
            Map?.Read(text, codes);
        }
    }

    // ---------------------------------------------------------------- glyphs and widths

    /// <summary>The name of a code: differences, stated encoding, encoding of the font, standard encoding.</summary>
    public string? GlyphName(int code) =>
        _differences.TryGetValue(code, out var name) ? name
        : _baseEncoding is not null ? _baseEncoding[code]
        : Program is not null && Program is not SfntFont { Cff: null } && BuiltIn is { } own ? own[code]
        : GlyphNames.StandardEncoding[code];

    private string?[]? BuiltIn => Program is SfntFont { Cff: { } cff } ? cff.BuiltInEncoding : Program?.BuiltInEncoding;

    /// <summary>The glyph of a code or character identifier in the embedded font: 0 is the one for missing characters, -1 none, null not known.</summary>
    public int? Glyph(int code)
    {
        if (Program is null || code < 0)
        {
            return code < 0 ? -1 : null;
        }

        if (IsComposite)
        {
            if (_cidToGid is not null)
            {
                return (2 * code) + 1 < _cidToGid.Length ? (_cidToGid[2 * code] << 8) | _cidToGid[(2 * code) + 1] : -1;
            }

            return Program.GlyphOfCid(code);
        }

        if (Program is SfntFont { Cff: null } sfnt)
        {
            return TrueTypeGlyph(sfnt, code);
        }

        if (_baseEncoding is null && !_differences.ContainsKey(code) && BuiltIn is null)
        {
            return null; // an encoding that is not known here
        }

        return GlyphName(code) is not { } name ? 0 : Program.Glyph(name);
    }

    private int TrueTypeGlyph(SfntFont font, int code)
    {
        var maps = font.CharacterMaps;
        if ((_baseEncoding is not null && _differences.Count == 0) || !IsSymbolic)
        {
            var name = _differences.TryGetValue(code, out var other) ? other : (_baseEncoding ?? GlyphNames.StandardEncoding)[code];
            var unicode = maps.GetValueOrDefault((3, 1));
            var mac = maps.GetValueOrDefault((1, 0));
            var symbol = maps.GetValueOrDefault((3, 0));
            if (name is null)
            {
                return (unicode ?? symbol ?? mac)?.GetValueOrDefault(code) ?? 0;
            }

            var glyph = 0;
            var character = GlyphNames.Character(name);
            if (unicode is not null)
            {
                glyph = character is { } c ? unicode.GetValueOrDefault(c) : 0;
            }
            else if (symbol is not null && (IsSymbolic || mac is null))
            {
                glyph = SymbolGlyph(symbol, code);
            }
            else if (mac is not null)
            {
                glyph = character is { } c && GlyphNames.MacCode(c) is >= 0 and var macCode ? mac.GetValueOrDefault(macCode) : 0;
            }

            return glyph != 0 ? glyph : Math.Max(0, font.Glyph(name));
        }

        foreach (var map in new[] { maps.GetValueOrDefault((3, 0)), maps.GetValueOrDefault((1, 0)) })
        {
            if (map is { Count: > 0 })
            {
                return SymbolGlyph(map, code);
            }
        }

        var any = maps.GetValueOrDefault((3, 1)) ?? maps.Values.FirstOrDefault();
        return any is null ? code : GlyphName(code) is { } n && GlyphNames.Character(n) is { } u ? any.GetValueOrDefault(u) : 0;
    }

    private static int SymbolGlyph(Dictionary<int, int> map, int code)
    {
        foreach (var page in new[] { 0, 0xF000, 0xF100, 0xF200 })
        {
            if (map.TryGetValue(page + code, out var glyph))
            {
                return glyph;
            }
        }

        return 0;
    }

    /// <summary>The width the document states, in thousandths of the font size.</summary>
    public double? Width(int code)
    {
        if (IsComposite)
        {
            return _cidWidths.GetValueOrDefault(code, _defaultWidth);
        }

        var first = _graph.Integer(Font["/FirstChar"]);
        if (_graph.Array(Font["/Widths"]) is not { } widths || first is null)
        {
            return null;
        }

        return code >= first && code - first < widths.Items.Count ? _graph.Number(widths.Items[code - first.Value]) : _graph.Number(Descriptor?["/MissingWidth"]) ?? 0;
    }

    /// <summary>The character a code stands for, or null.</summary>
    public int? Character(int code)
    {
        if (GlyphName(code) is { } name && GlyphNames.Character(name) is { } character)
        {
            return character;
        }

        if (Program is SfntFont font && font.CharacterMaps.TryGetValue((3, 1), out var map) && Glyph(code) is > 0 and var glyph)
        {
            foreach (var (candidate, target) in map)
            {
                if (target == glyph)
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    // ---------------------------------------------------------------- judgement

    /// <summary>The first thing about the font that PDF/A does not allow, given what the document shows with it.</summary>
    public FontProblem Judge(FontUse use)
    {
        if (IsType3)
        {
            return JudgeType3(use);
        }

        if (JudgeEntries() is not FontProblem.None and var entries)
        {
            return entries;
        }

        if (Program is null)
        {
            // Text that is never drawn needs no font file, but nothing can be said about a damaged one.
            return FileKey is not null ? FontProblem.Damaged : use.Visible.Count > 0 ? FontProblem.NotEmbedded : IsComposite && Map is null ? FontProblem.NotCheckable : FontProblem.None;
        }

        if (IsComposite && Map is null)
        {
            return FontProblem.NotCheckable;
        }

        foreach (var code in use.Visible.Concat(use.Invisible))
        {
            switch (Glyph(code))
            {
                case null:
                    return FontProblem.NotCheckable;
                case <= 0:
                    return FontProblem.GlyphMissing;
                case var glyph when glyph >= Program.GlyphCount:
                    return FontProblem.GlyphMissing;
            }
        }

        foreach (var code in use.Visible)
        {
            if (Program.Width(Glyph(code)!.Value) is not { } actual || Width(code) is not { } stated)
            {
                return FontProblem.NotCheckable;
            }

            if (Math.Abs(actual - stated) > WidthTolerance)
            {
                return FontProblem.Widths;
            }
        }

        return FontProblem.None;
    }

    private FontProblem JudgeEntries()
    {
        var kind = _graph.Name(Carrier["/Subtype"]);
        if (_graph.Name(Font["/Type"]) != "/Font" || Name.Length == 0
            || kind is not ("/Type1" or "/MMType1" or "/TrueType" or "/CIDFontType0" or "/CIDFontType2") || IsComposite != kind.StartsWith("/CID", StringComparison.Ordinal))
        {
            return FontProblem.Entries;
        }

        if (!IsComposite && !IsStandard14
            && (_graph.Integer(Font["/FirstChar"]) is not { } first || _graph.Integer(Font["/LastChar"]) is not { } last || _graph.Array(Font["/Widths"]) is not { } widths || widths.Items.Count != last - first + 1))
        {
            return FontProblem.Entries;
        }

        if (Program is null)
        {
            return FontProblem.None;
        }

        // The key and the subtype of the font file say what is in it (ISO 32000-1, table 126).
        var fileKind = FileKey == "/FontFile3" ? _graph.Name((_graph.Stream(Descriptor!["/FontFile3"])?.Value as PdfDict)?["/Subtype"]) : null;
        var fits = Program switch
        {
            Type1Font => FileKey == "/FontFile" && kind is "/Type1" or "/MMType1",
            CffFont cff => FileKey == "/FontFile3" && fileKind == (IsComposite ? "/CIDFontType0C" : "/Type1C") && kind is not ("/TrueType" or "/CIDFontType2") && (IsComposite || !cff.IsCid),
            SfntFont { Cff: not null } => FileKey == "/FontFile3" && fileKind == "/OpenType" && kind is not ("/TrueType" or "/CIDFontType2"),
            SfntFont => (FileKey == "/FontFile2" || fileKind == "/OpenType") && kind is "/TrueType" or "/CIDFontType2",
            _ => false,
        };
        if (!fits)
        {
            return FontProblem.Entries;
        }

        // A list of the glyphs in a subset must be complete; it is optional, and nobody needs it (6.2.11.4.2).
        if (Descriptor!["/CharSet"] is not null || Descriptor["/CIDSet"] is not null)
        {
            return FontProblem.Entries;
        }

        if (kind == "/CIDFontType2" && _graph.Name(Carrier["/CIDToGIDMap"]) != "/Identity" && _cidToGid is null)
        {
            return FontProblem.Entries;
        }

        if (kind == "/TrueType" && !TrueTypeEntriesFit((SfntFont)Program))
        {
            return FontProblem.Entries;
        }

        return IsComposite && Map is not null && Map != CharacterMap.Identity ? JudgeMap() : FontProblem.None;
    }

    /// <summary>ISO 19005-2, 6.2.11.6.</summary>
    private bool TrueTypeEntriesFit(SfntFont font)
    {
        if (IsSymbolic)
        {
            return !HasEncoding && (font.CharacterMapCount == 1 || font.CharacterMaps.ContainsKey((3, 0)));
        }

        return EncodingName is "/WinAnsiEncoding" or "/MacRomanEncoding"
            && font.CharacterMapCount > (font.CharacterMaps.ContainsKey((3, 0)) ? 1 : 0)
            && (_differences.Count == 0 || (font.CharacterMaps.ContainsKey((3, 1)) && _differences.Values.All(n => GlyphNames.Character(n) is not null)));
    }

    /// <summary>An embedded map must belong to the same collection of characters as the font, and state its own writing direction (6.2.11.3).</summary>
    private FontProblem JudgeMap()
    {
        var map = (PdfDict)_graph.Stream(Font["/Encoding"])!.Value;
        var (a, b) = (_graph.Dict(map["/CIDSystemInfo"]), _graph.Dict(Carrier["/CIDSystemInfo"]));
        bool Same(string key) => _graph.Resolve(a?[key]) is PdfString x && _graph.Resolve(b?[key]) is PdfString y && x.Bytes.AsSpan().SequenceEqual(y.Bytes);
        return Same("/Registry") && Same("/Ordering") && (_graph.Integer(b!["/Supplement"]) ?? 0) <= (_graph.Integer(a!["/Supplement"]) ?? 0)
            && (_graph.Integer(map["/WMode"]) ?? 0) == Map!.WritingMode && Map.LargestCid <= 0xFFFF
            ? FontProblem.None
            : FontProblem.Entries;
    }

    private FontProblem JudgeType3(FontUse use)
    {
        if (_graph.Name(Font["/Type"]) != "/Font" || _graph.Dict(Font["/CharProcs"]) is not { } glyphs
            || _graph.Integer(Font["/FirstChar"]) is not { } first || _graph.Integer(Font["/LastChar"]) is not { } last || _graph.Array(Font["/Widths"]) is not { } widths || widths.Items.Count != last - first + 1)
        {
            return FontProblem.Entries;
        }

        foreach (var code in use.Visible.Concat(use.Invisible))
        {
            if (!_differences.TryGetValue(code, out var name) && (name = _baseEncoding?[code]) is null)
            {
                return FontProblem.GlyphMissing;
            }

            if (_graph.Stream(glyphs[PdfGraph.Encode(name)]) is not { } glyph)
            {
                return FontProblem.GlyphMissing;
            }

            if (StreamCodec.Decode(_graph, glyph) is not { } content)
            {
                return FontProblem.Damaged;
            }

            // "wx wy d0" or "wx wy llx lly urx ury d1" comes first.
            var advance = new ContentTokenizer(content).Next();
            if (advance.Kind != ContentTokenKind.Number || Math.Abs(advance.Number - (Width(code) ?? 0)) > WidthTolerance)
            {
                return FontProblem.Widths;
            }
        }

        return FontProblem.None;
    }
}
