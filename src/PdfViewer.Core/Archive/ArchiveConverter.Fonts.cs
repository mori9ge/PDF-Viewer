using System.Globalization;
using System.Text;
using PdfViewer.Core.Security;

namespace PdfViewer.Core.Archive;

/// <summary>Fonts (ISO 19005-2, 6.2.11): missing ones are embedded, contradictions resolved where the look is certain to stay.</summary>
public sealed partial class ArchiveConverter
{
    private void FixFonts(ContentScanner scan)
    {
        foreach (var (font, use) in scan.Fonts)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (font.Descriptor is { } descriptor)
            {
                descriptor.Remove("/CharSet"); // lists of the glyphs in a subset: optional, often wrong, used by nobody
                descriptor.Remove("/CIDSet");
                if (_graph.Name(descriptor["/FontName"]) is { } fontName)
                {
                    descriptor.Set("/FontName", new PdfName(ToUtf8(fontName)));
                }
            }

            foreach (var dict in new[] { font.Font, font.Carrier })
            {
                dict.Set("/Type", new PdfName("/Font"));
                if (_graph.Name(dict["/BaseFont"]) is { } name)
                {
                    dict.Set("/BaseFont", new PdfName(ToUtf8(name)));
                }
            }

            FixFileKind(font);
            var problem = font.Judge(use);
            if (problem == FontProblem.None)
            {
                continue;
            }

            var isEmbedded = font.Program is not null;
            var repaired = isEmbedded ? font.Program is SfntFont { Cff: null } sfnt && Repair(font, sfnt, use) : problem == FontProblem.NotEmbedded && Embed(font, use);
            if (repaired)
            {
                problem = new ArchiveFont(_graph, font.Font).Judge(use);
            }

            var shown = DisplayName(font.Name);
            _findings.Add(
                problem switch
                {
                    FontProblem.None => isEmbedded ? ArchiveIssue.FontsRepaired : ArchiveIssue.FontsEmbedded,
                    FontProblem.NotEmbedded => ArchiveIssue.FontNotEmbedded,
                    FontProblem.Damaged => ArchiveIssue.FontDamaged,
                    FontProblem.GlyphMissing => ArchiveIssue.GlyphsMissing,
                    FontProblem.Widths => ArchiveIssue.FontWidths,
                    FontProblem.NotCheckable => ArchiveIssue.FontNotCheckable,
                    _ => ArchiveIssue.FontEntries,
                },
                shown);
        }
    }

    /// <summary>"ABCDEF+Arial,Bold" is "Arial Bold" for the user.</summary>
    internal static string DisplayName(string name)
    {
        if (name.Length > 7 && name[6] == '+' && name.AsSpan(0, 6).IndexOfAnyExceptInRange('A', 'Z') < 0)
        {
            name = name[7..];
        }

        try
        {
            name = Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(name));
        }
        catch (ArgumentException)
        {
            // stays as it is
        }

        return new string(name.Where(c => !char.IsControl(c) && c != '\uFFFD').Take(60).ToArray()).Replace(',', ' ');
    }

    /// <summary>The kind of the font file stated as it is.</summary>
    private void FixFileKind(ArchiveFont font)
    {
        if (font.Descriptor is null || font.Program is null)
        {
            return;
        }

        if (font.FileKey == "/FontFile3" && _graph.Stream(font.Descriptor["/FontFile3"])?.Value is PdfDict file)
        {
            file.Set("/Subtype", new PdfName(font.Program is SfntFont ? "/OpenType" : font.IsComposite ? "/CIDFontType0C" : "/Type1C"));
        }

        if (_graph.Name(font.Carrier["/Subtype"]) == "/CIDFontType2" && _graph.Resolve(font.Carrier["/CIDToGIDMap"]) is null)
        {
            font.Carrier.Set("/CIDToGIDMap", new PdfName("/Identity")); // what it means without the entry
        }
    }

    // ---------------------------------------------------------------- repairing TrueType fonts

    /// <summary>
    /// Writes the font file again: with the widths of the document, and for a simple font with one character map that leads every
    /// code to the glyph it shows now. The document then needs no encoding any more, which most contradictions come from.
    /// </summary>
    private bool Repair(ArchiveFont font, SfntFont program, FontUse use)
    {
        var glyphs = new Dictionary<int, int>();
        foreach (var code in use.Visible.Concat(use.Invisible))
        {
            var glyph = font.Glyph(code) ?? 0;
            if (glyph <= 0 || glyph >= program.GlyphCount)
            {
                return false;
            }

            glyphs[code] = glyph;
        }

        var advances = new Dictionary<int, int>();
        foreach (var code in use.Visible)
        {
            if (font.Width(code) is not { } stated || program.Width(glyphs[code]) is not { } actual)
            {
                return false;
            }

            var advance = Math.Abs(stated - actual) > ArchiveFont.WidthTolerance ? program.ToUnits(stated) : program.ToUnits(actual);
            if (!advances.TryAdd(glyphs[code], advance) && Math.Abs(advances[glyphs[code]] - advance) > program.ToUnits(ArchiveFont.WidthTolerance))
            {
                return false; // two codes show the same glyph with different widths
            }
        }

        WriteFont(font, program, advances, glyphs, null);
        return true;
    }

    private void WriteFont(ArchiveFont font, SfntFont program, Dictionary<int, int> advances, Dictionary<int, int> glyphs, HashSet<int>? outlines)
    {
        var data = program.Rebuild(advances, font.IsComposite ? null : glyphs, outlines);
        var isFile3 = font.FileKey == "/FontFile3";
        var file = PdfGraph.NewDict((isFile3 ? "/Subtype" : "/Length1", isFile3 ? new PdfName("/OpenType") : PdfGraph.Raw(data.Length)));

        // Copies: another font of the document may use the same descriptor in its own way.
        var descriptor = new PdfDict((font.Descriptor ?? NewDescriptor(font.Name, program)).Entries.ToList());
        descriptor.Set(font.FileKey ?? "/FontFile2", _graph.AddStream(file, data));
        font.Carrier.Set("/FontDescriptor", _graph.Add(descriptor));
        if (font.IsComposite)
        {
            return;
        }

        var characters = glyphs.Keys.ToDictionary(c => c, font.Character);
        font.Font.Remove("/Encoding");
        descriptor.Set("/Flags", PdfGraph.Raw(((_graph.Integer(descriptor["/Flags"]) ?? 0) & ~32) | 4));
        if (_graph.Stream(font.Font["/ToUnicode"]) is null)
        {
            font.Font.Set("/ToUnicode", _graph.AddStream(PdfGraph.NewDict(), ToUnicode(characters)));
        }
    }

    private static PdfDict NewDescriptor(string name, SfntFont program)
    {
        var (box, ascent, descent, italic, cap) = program.Describe();
        return PdfGraph.NewDict(
            ("/Type", new PdfName("/FontDescriptor")),
            ("/FontName", new PdfName(PdfGraph.Encode(name))),
            ("/Flags", PdfGraph.Raw(4)),
            ("/FontBBox", new PdfArray(box.Select(v => (PdfValue)PdfGraph.Raw(v)).ToList())),
            ("/ItalicAngle", PdfGraph.Raw(italic)),
            ("/Ascent", PdfGraph.Raw(ascent)),
            ("/Descent", PdfGraph.Raw(descent)),
            ("/CapHeight", PdfGraph.Raw(cap)),
            ("/StemV", PdfGraph.Raw(80)));
    }

    /// <summary>Which character each code stands for, so that text can still be selected and searched.</summary>
    private static byte[] ToUnicode(Dictionary<int, int?> characters)
    {
        var known = characters.Where(c => c.Value is > 0 and <= 0xFFFF).OrderBy(c => c.Key).ToList();
        var sb = new StringBuilder(
            "/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n" +
            "/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<00> <FF>\nendcodespacerange\n");
        foreach (var part in known.Chunk(100))
        {
            sb.Append(CultureInfo.InvariantCulture, $"{part.Length} beginbfchar\n");
            foreach (var (code, character) in part)
            {
                sb.Append(CultureInfo.InvariantCulture, $"<{code:X2}> <{character:X4}>\n");
            }

            sb.Append("endbfchar\n");
        }

        sb.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    // ---------------------------------------------------------------- embedding

    /// <summary>Embeds the font PDFium draws this one with, if its characters have the widths of the document.</summary>
    private bool Embed(ArchiveFont font, FontUse use)
    {
        if (font.IsComposite || _helper.FindFont(Sample(font, use)) is not { } data || ArchiveFont.Parse(data) is not { } program)
        {
            return false;
        }

        if (program is SfntFont { MayBeEmbedded: false } or SfntFont { Cff: not null } or CffFont { IsCid: true })
        {
            return false;
        }

        PdfDict? encoding = null;

        // The font as it would be with this file: tells which glyph a code gets.
        var trial = new PdfDict(font.Font.Entries.ToList());
        var descriptor = new PdfDict((font.Descriptor ?? new PdfDict(new())).Entries.ToList());
        var key = program is SfntFont ? "/FontFile2" : program is CffFont ? "/FontFile3" : "/FontFile";
        var file = program is CffFont ? PdfGraph.NewDict(("/Subtype", new PdfName("/Type1C"))) : PdfGraph.NewDict();
        descriptor.Set(key, _graph.AddStream(file, data));
        if (GlyphNames.OfSymbolFont(font.Name) is { } names)
        {
            // PDFium's fonts for these two do not bring their encoding along: it is written down.
            var differences = new PdfArray(new());
            foreach (var code in use.Visible.Concat(use.Invisible).Order())
            {
                differences.Items.Add(PdfGraph.Raw(code));
                differences.Items.Add(new PdfName(PdfGraph.Encode(font.Differences.GetValueOrDefault(code) ?? names[code] ?? GlyphNames.NotDef)));
            }

            encoding = PdfGraph.NewDict(("/Type", new PdfName("/Encoding")), ("/Differences", differences));
            trial.Set("/Encoding", encoding);
        }

        trial.Set("/FontDescriptor", descriptor);
        var mapped = new ArchiveFont(_graph, trial);
        var glyphs = new Dictionary<int, int>();
        foreach (var code in use.Visible.Concat(use.Invisible))
        {
            var glyph = mapped.Glyph(code) ?? 0;
            if (glyph <= 0 || program.Width(glyph) is not { } actual)
            {
                return false;
            }

            if (font.Width(code) is { } stated && Math.Abs(stated - actual) > ArchiveFont.WidthTolerance)
            {
                return false; // another font than the document was made with
            }

            glyphs[code] = glyph;
        }

        if (font.Width(use.Visible.First()) is null)
        {
            // One of the 14 standard fonts, which may lack the widths.
            font.Font.Set("/FirstChar", PdfGraph.Raw(0));
            font.Font.Set("/LastChar", PdfGraph.Raw(255));
            font.Font.Set("/Widths", new PdfArray(Enumerable.Range(0, 256).Select(c => (PdfValue)PdfGraph.Raw(glyphs.TryGetValue(c, out var g) ? Math.Round(program.Width(g)!.Value, 3) : 0)).ToList()));
        }

        if (encoding is not null)
        {
            font.Font.Set("/Encoding", encoding);
        }

        // The tag in front of the name says that the font holds only a part of the glyphs.
        var name = $"{Tag(glyphs.Values)}+{font.Name}";
        font.Font.Set("/BaseFont", new PdfName(PdfGraph.Encode(name)));
        if (program is SfntFont sfnt)
        {
            font.Font.Set("/Subtype", new PdfName("/TrueType"));
            var based = new ArchiveFont(_graph, trial);
            var described = NewDescriptor(name, sfnt);
            described.Entries.AddRange((font.Descriptor?.Entries ?? new()).Where(e => described[e.Key] is null && !e.Key.StartsWith("/FontFile", StringComparison.Ordinal)));
            font.Font.Set("/FontDescriptor", described);
            EmbedTrueType(font.Font, described, sfnt, glyphs, glyphs.Keys.ToDictionary(c => c, based.Character));
        }
        else
        {
            descriptor.Set("/Type", new PdfName("/FontDescriptor"));
            descriptor.Set("/FontName", new PdfName(PdfGraph.Encode(name)));
            foreach (var (entry, value) in new[] { ("/Flags", 4), ("/ItalicAngle", 0), ("/Ascent", 800), ("/Descent", -200), ("/CapHeight", 700), ("/StemV", 80) })
            {
                if (descriptor[entry] is null)
                {
                    descriptor.Set(entry, PdfGraph.Raw(value));
                }
            }

            if (descriptor["/FontBBox"] is null)
            {
                descriptor.Set("/FontBBox", PdfGraph.NewArray(PdfGraph.Raw(-200), PdfGraph.Raw(-300), PdfGraph.Raw(1200), PdfGraph.Raw(1000)));
            }

            font.Font.Set("/Subtype", new PdfName("/Type1"));
            font.Font.Set("/FontDescriptor", _graph.Add(descriptor));
        }

        return true;
    }

    private void EmbedTrueType(PdfDict font, PdfDict descriptor, SfntFont program, Dictionary<int, int> glyphs, Dictionary<int, int?> characters)
    {
        var data = program.Rebuild(null, glyphs, glyphs.Values.ToHashSet());
        descriptor.Set("/FontFile2", _graph.AddStream(PdfGraph.NewDict(("/Length1", PdfGraph.Raw(data.Length))), data));
        font.Set("/FontDescriptor", _graph.Add(descriptor));
        font.Remove("/Encoding");
        if (_graph.Stream(font["/ToUnicode"]) is null)
        {
            font.Set("/ToUnicode", _graph.AddStream(PdfGraph.NewDict(), ToUnicode(characters)));
        }
    }

    private static string Tag(IEnumerable<int> glyphs)
    {
        var hash = 17u;
        foreach (var glyph in glyphs.Order())
        {
            hash = unchecked((hash * 31) + (uint)glyph);
        }

        var letters = new char[6];
        for (var i = 0; i < letters.Length; i++)
        {
            letters[i] = (char)('A' + (hash % 26));
            hash /= 26;
        }

        return new string(letters);
    }

    /// <summary>A document with one page that shows one character in this font: PDFium looks for its substitute as in the real one.</summary>
    private byte[] Sample(ArchiveFont font, FontUse use)
    {
        var graph = new PdfGraph();
        var copied = new Dictionary<int, PdfRef>();
        PdfValue Copy(PdfValue value, int depth) => value switch
        {
            PdfRef r when copied.TryGetValue(r.Number, out var known) => known,
            PdfRef r when depth < 8 && _graph.Find(r) is { } o => copied[r.Number] = graph.Add(Copy(o.Value, depth + 1), o.Stream),
            PdfRef => new PdfRaw("null"),
            PdfArray a => new PdfArray(a.Items.ConvertAll(i => Copy(i, depth + 1))),
            PdfDict d => new PdfDict(d.Entries.Where(e => e.Key != "/ToUnicode").Select(e => new KeyValuePair<string, PdfValue>(e.Key, Copy(e.Value, depth + 1))).ToList()),
            _ => value,
        };

        var code = use.Visible.Where(c => c != ' ').DefaultIfEmpty(' ').First();
        var resources = PdfGraph.NewDict(("/Font", PdfGraph.NewDict(("/F", graph.Add(Copy(font.Font, 0))))));
        return OnePage(graph, resources, string.Create(CultureInfo.InvariantCulture, $"BT /F 12 Tf 10 10 Td <{code:X2}> Tj ET"), 100);
    }

    private byte[] OnePage(PdfDict resources, string content, int side) => OnePage(new PdfGraph(), resources, content, side);

    private byte[] OnePage(PdfGraph graph, PdfDict resources, string content, int side)
    {
        var stream = graph.AddStream(PdfGraph.NewDict(), Encoding.ASCII.GetBytes(content));
        var pages = PdfGraph.NewDict(("/Type", new PdfName("/Pages")), ("/Count", PdfGraph.Raw(1)));
        var pagesRef = graph.Add(pages);
        pages.Set("/Kids", PdfGraph.NewArray(graph.Add(PdfGraph.NewDict(
            ("/Type", new PdfName("/Page")),
            ("/Parent", pagesRef),
            ("/MediaBox", PdfGraph.NewArray(PdfGraph.Raw(0), PdfGraph.Raw(0), PdfGraph.Raw(side), PdfGraph.Raw(side))),
            ("/Resources", resources),
            ("/Contents", stream)))));
        graph.Trailer.Set("/Root", graph.Add(PdfGraph.NewDict(("/Type", new PdfName("/Catalog")), ("/Pages", pagesRef))));
        using var target = new MemoryStream();
        graph.Write(target, new byte[16], _cancellationToken);
        return target.ToArray();
    }
}
