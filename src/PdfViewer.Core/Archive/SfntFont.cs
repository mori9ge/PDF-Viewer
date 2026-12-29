using System.Buffers.Binary;
using System.Text;

namespace PdfViewer.Core.Archive;

/// <summary>
/// A TrueType or OpenType font file (ISO/IEC 14496-22). Besides reading it, <see cref="Rebuild"/> writes it again with other advance
/// widths, another character map and only the outlines in use: that is how a font gets what PDF/A asks for without changing the look.
/// </summary>
internal sealed class SfntFont : FontProgram
{
    private readonly byte[] _file;
    private readonly Dictionary<string, FontData> _tables = new(StringComparer.Ordinal);
    private readonly int _advances;
    private readonly int _unitsPerEm;
    private readonly Lazy<Dictionary<string, int>> _names;

    /// <exception cref="InvalidDataException">The file is damaged or of another kind.</exception>
    public SfntFont(byte[] file)
    {
        _file = file;
        var data = new FontData(file);
        var version = data.U32(0);
        if (version is not (0x00010000 or 0x74727565 or 0x4F54544F))
        {
            throw new InvalidDataException();
        }

        for (int i = 0, count = data.U16(4); i < count; i++)
        {
            var entry = 12 + (16 * i);
            var tag = Encoding.Latin1.GetString(data.Slice(entry, 4).Span);
            var (offset, length) = (data.U32(entry + 8), data.U32(entry + 12));
            _tables[tag] = data.Slice(offset, Math.Min(length, Math.Max(0, data.Length - offset)));
        }

        _unitsPerEm = Math.Max(1, Table("head").U16(18));
        GlyphCount = Table("maxp").U16(4);
        _advances = Math.Min(Table("hhea").U16(34), Table("hmtx").Length / 4);
        if (_advances == 0)
        {
            throw new InvalidDataException();
        }

        if (_tables.TryGetValue("CFF ", out var cff))
        {
            Cff = new CffFont(cff.Span.ToArray());
        }
        else if (!_tables.ContainsKey("glyf") || !_tables.ContainsKey("loca"))
        {
            throw new InvalidDataException();
        }

        if (_tables.TryGetValue("cmap", out var cmap))
        {
            ReadCharacterMaps(cmap);
        }

        _names = new Lazy<Dictionary<string, int>>(ReadNames);
    }

    public override int GlyphCount { get; }

    /// <summary>The outlines of an OpenType font in the Compact Font Format.</summary>
    public CffFont? Cff { get; }

    /// <summary>The character maps by platform and encoding.</summary>
    public Dictionary<(int Platform, int Encoding), Dictionary<int, int>> CharacterMaps { get; } = new();

    /// <summary>How many there are, also of kinds that are not read here.</summary>
    public int CharacterMapCount { get; private set; }

    /// <summary>The embedding rights (OS/2, fsType): false if the maker of the font forbids embedding or allows only bitmaps.</summary>
    public bool MayBeEmbedded => !_tables.TryGetValue("OS/2", out var os2) || os2.Length < 10 || (os2.U16(8) & 0x0202) == 0;

    private bool MayBeSubset => !_tables.TryGetValue("OS/2", out var os2) || os2.Length < 10 || (os2.U16(8) & 0x0100) == 0;

    private FontData Table(string tag) => _tables.TryGetValue(tag, out var table) ? table : throw new InvalidDataException();

    public override double? Width(int glyph) => glyph >= 0 && glyph < GlyphCount ? Table("hmtx").U16(4 * Math.Min(glyph, _advances - 1)) * 1000.0 / _unitsPerEm : null;

    public override int Glyph(string name) => Cff?.Glyph(name) ?? _names.Value.GetValueOrDefault(name, -1);

    public override int GlyphOfCid(int cid) => Cff?.GlyphOfCid(cid) ?? base.GlyphOfCid(cid);

    /// <summary>Values of the font descriptor, in thousandths of the font size.</summary>
    public (double[] Box, double Ascent, double Descent, double ItalicAngle, double CapHeight) Describe()
    {
        var (head, hhea) = (Table("head"), Table("hhea"));
        double Scaled(int value) => Math.Round(value * 1000.0 / _unitsPerEm);
        var italic = _tables.TryGetValue("post", out var post) && post.Length >= 8 ? (int)post.U32(4) / 65536.0 : 0;
        var cap = _tables.TryGetValue("OS/2", out var os2) && os2.Length >= 90 && os2.U16(0) >= 2 ? os2.S16(88) : hhea.S16(4);
        return (new[] { Scaled(head.S16(36)), Scaled(head.S16(38)), Scaled(head.S16(40)), Scaled(head.S16(42)) }, Scaled(hhea.S16(4)), Scaled(hhea.S16(6)), italic, Scaled(cap));
    }

    // ---------------------------------------------------------------- character maps and names

    private void ReadCharacterMaps(FontData cmap)
    {
        CharacterMapCount = cmap.U16(2);
        for (var i = 0; i < CharacterMapCount; i++)
        {
            var entry = 4 + (8 * i);
            var offset = cmap.U32(entry + 4);
            var map = new Dictionary<int, int>();
            try
            {
                ReadCharacterMap(cmap.Slice(offset, cmap.Length - offset), map);
            }
            catch (InvalidDataException)
            {
                // damaged: what was read before counts
            }

            CharacterMaps[(cmap.U16(entry), cmap.U16(entry + 2))] = map;
        }
    }

    private static void ReadCharacterMap(FontData table, Dictionary<int, int> map)
    {
        void Add(int code, int glyph)
        {
            if (glyph != 0)
            {
                map[code] = glyph;
            }
        }

        switch (table.U16(0))
        {
            case 0:
                for (var code = 0; code < 256; code++)
                {
                    Add(code, table.U8(6 + code));
                }

                break;
            case 4:
                var segments = table.U16(6) / 2;
                for (var s = 0; s < segments; s++)
                {
                    var end = table.U16(14 + (2 * s));
                    var start = table.U16(16 + (2 * segments) + (2 * s));
                    var delta = table.U16(16 + (4 * segments) + (2 * s));
                    var rangeAt = 16 + (6 * segments) + (2 * s);
                    var range = table.U16(rangeAt);
                    for (var code = start; code <= end && code != 0xFFFF; code++)
                    {
                        if (range == 0)
                        {
                            Add(code, (code + delta) & 0xFFFF);
                            continue;
                        }

                        var at = rangeAt + range + (2 * (code - start));
                        if (at + 1 < table.Length && table.U16(at) is not 0 and var glyph)
                        {
                            Add(code, (glyph + delta) & 0xFFFF);
                        }
                    }
                }

                break;
            case 6:
                for (int i = 0, first = table.U16(6), count = table.U16(8); i < count; i++)
                {
                    Add(first + i, table.U16(10 + (2 * i)));
                }

                break;
            case 12:
                for (int g = 0, groups = (int)Math.Min(table.U32(12), table.Length / 12); g < groups; g++)
                {
                    var (start, end, first) = (table.U32(16 + (12 * g)), table.U32(20 + (12 * g)), table.U32(24 + (12 * g)));
                    for (var code = start; code <= end && code <= 0x10FFFF && first + code - start <= 0xFFFF; code++)
                    {
                        Add((int)code, (int)(first + code - start));
                    }
                }

                break;
        }
    }

    private Dictionary<string, int> ReadNames()
    {
        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        try
        {
            if (!_tables.TryGetValue("post", out var post) || post.U32(0) is not (0x00020000 or 0x00010000))
            {
                return names;
            }

            if (post.U32(0) == 0x00010000)
            {
                return names; // the Macintosh order; such fonts are found through their character map
            }

            var count = post.U16(32);
            var texts = new List<string>();
            for (var at = 34 + (2 * count); at < post.Length;)
            {
                var length = post.U8(at);
                texts.Add(Encoding.Latin1.GetString(post.Slice(at + 1, length).Span));
                at += length + 1;
            }

            for (var glyph = 0; glyph < count; glyph++)
            {
                if (post.U16(34 + (2 * glyph)) - 258 is >= 0 and var index && index < texts.Count)
                {
                    names.TryAdd(texts[index], glyph);
                }
            }
        }
        catch (InvalidDataException)
        {
            // damaged: the names read before count
        }

        return names;
    }

    // ---------------------------------------------------------------- writing

    /// <summary>Tables a viewer needs to draw the glyphs; the others hold layout rules, bitmaps and signatures.</summary>
    private static readonly string[] Kept = { "head", "hhea", "maxp", "OS/2", "hmtx", "cmap", "fpgm", "prep", "cvt ", "loca", "glyf", "CFF ", "post", "name", "vhea", "vmtx", "VORG" };

    /// <summary>The font file with changes.</summary>
    /// <param name="advances">New advance widths in font units; null or a missing glyph: as before.</param>
    /// <param name="symbolMap">Codes 0-255 and their glyphs, written as the only character map (3, 0); null: the maps stay.</param>
    /// <param name="outlines">The glyphs in use (those they are made of are added); the others lose their outline. Null: all stay.</param>
    public byte[] Rebuild(IReadOnlyDictionary<int, int>? advances, IReadOnlyDictionary<int, int>? symbolMap, IReadOnlySet<int>? outlines)
    {
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (tag, table) in _tables)
        {
            if (Kept.Contains(tag))
            {
                tables.Add(tag, table.Span.ToArray());
            }
        }

        if (advances is { Count: > 0 })
        {
            ReplaceAdvances(tables, advances);
        }

        if (symbolMap is not null)
        {
            tables["cmap"] = SymbolMap(symbolMap);
        }

        if (outlines is not null && Cff is null && MayBeSubset)
        {
            RemoveOutlines(tables, outlines);
        }

        return Assemble(tables);
    }

    /// <summary>The advance in font units for a width in thousandths.</summary>
    public int ToUnits(double width) => (int)Math.Clamp(Math.Round(width * _unitsPerEm / 1000), 0, ushort.MaxValue);

    private void ReplaceAdvances(SortedDictionary<string, byte[]> tables, IReadOnlyDictionary<int, int> advances)
    {
        var hmtx = Table("hmtx");
        var result = new byte[4 * GlyphCount];
        for (var glyph = 0; glyph < GlyphCount; glyph++)
        {
            var advance = advances.TryGetValue(glyph, out var changed) ? changed : hmtx.U16(4 * Math.Min(glyph, _advances - 1));
            var bearingAt = glyph < _advances ? (4 * glyph) + 2 : (4 * _advances) + (2 * (glyph - _advances));
            var bearing = bearingAt + 1 < hmtx.Length ? hmtx.U16(bearingAt) : 0;
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(4 * glyph), (ushort)advance);
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan((4 * glyph) + 2), (ushort)bearing);
        }

        tables["hmtx"] = result;
        BinaryPrimitives.WriteUInt16BigEndian(tables["hhea"].AsSpan(34), (ushort)GlyphCount);
    }

    /// <summary>One table for symbol fonts: format 4, codes 0xF000 to 0xF0FF.</summary>
    private static byte[] SymbolMap(IReadOnlyDictionary<int, int> map)
    {
        const int Segments = 2;
        var length = 16 + (8 * Segments) + 512;
        var result = new byte[12 + length];
        var position = 0;
        void Put(int value)
        {
            BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(position), (ushort)value);
            position += 2;
        }

        foreach (var value in new[] { 0, 1, 3, 0, 0, 12, 4, length, 0, 2 * Segments, 4, 1, 0, 0xF0FF, 0xFFFF, 0, 0xF000, 0xFFFF, 0, 1, 4, 0 })
        {
            Put(value);
        }

        for (var code = 0; code < 256; code++)
        {
            Put(map.TryGetValue(code, out var glyph) ? glyph : 0);
        }

        return result;
    }

    private void RemoveOutlines(SortedDictionary<string, byte[]> tables, IReadOnlySet<int> used)
    {
        var isLong = Table("head").U16(50) != 0;
        var (loca, glyf) = (Table("loca"), Table("glyf"));
        long Offset(int glyph) => isLong ? loca.U32(4 * glyph) : 2L * loca.U16(2 * glyph);
        FontData Outline(int glyph)
        {
            var (from, to) = (Offset(glyph), Offset(glyph + 1));
            return to > from && from < glyf.Length ? glyf.Slice(from, Math.Min(to, glyf.Length) - from) : glyf.Slice(0, 0);
        }

        // Composite glyphs name the ones they are made of.
        var keep = new HashSet<int> { 0 };
        var open = new Stack<int>(used.Where(g => g > 0 && g < GlyphCount));
        while (open.TryPop(out var glyph))
        {
            if (!keep.Add(glyph))
            {
                continue;
            }

            var outline = Outline(glyph);
            if (outline.Length < 10 || outline.S16(0) >= 0)
            {
                continue;
            }

            for (int at = 10, flags = 0x20; (flags & 0x20) != 0;)
            {
                flags = outline.U16(at);
                if (outline.U16(at + 2) is var part && part < GlyphCount)
                {
                    open.Push(part);
                }

                at += 4 + ((flags & 1) != 0 ? 4 : 2) + ((flags & 8) != 0 ? 2 : (flags & 0x40) != 0 ? 4 : (flags & 0x80) != 0 ? 8 : 0);
            }
        }

        using var outlines = new MemoryStream();
        var offsets = new byte[4 * (GlyphCount + 1)];
        for (var glyph = 0; glyph < GlyphCount; glyph++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(offsets.AsSpan(4 * glyph), (uint)outlines.Length);
            if (keep.Contains(glyph))
            {
                outlines.Write(Outline(glyph).Span);
                while (outlines.Length % 4 != 0)
                {
                    outlines.WriteByte(0);
                }
            }
        }

        BinaryPrimitives.WriteUInt32BigEndian(offsets.AsSpan(4 * GlyphCount), (uint)outlines.Length);
        tables["glyf"] = outlines.ToArray();
        tables["loca"] = offsets;
        BinaryPrimitives.WriteUInt16BigEndian(tables["head"].AsSpan(50), 1);
    }

    private byte[] Assemble(SortedDictionary<string, byte[]> tables)
    {
        var count = tables.Count;
        var log = (int)Math.Log2(count);
        var size = 12 + (16 * count) + tables.Values.Sum(t => (t.Length + 3) / 4 * 4);
        var result = new byte[size];
        _file.AsSpan(0, 4).CopyTo(result);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(4), (ushort)count);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(6), (ushort)(16 << log));
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(8), (ushort)log);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(10), (ushort)((16 * count) - (16 << log)));
        BinaryPrimitives.WriteUInt32BigEndian(tables["head"].AsSpan(8), 0);
        var (entry, offset, headAt) = (12, 12 + (16 * count), 0);
        foreach (var (tag, data) in tables)
        {
            if (tag == "head")
            {
                headAt = offset;
            }

            data.CopyTo(result.AsSpan(offset));
            Encoding.Latin1.GetBytes(tag, result.AsSpan(entry));
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(entry + 4), Checksum(result.AsSpan(offset, (data.Length + 3) / 4 * 4)));
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(entry + 8), (uint)offset);
            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(entry + 12), (uint)data.Length);
            entry += 16;
            offset += (data.Length + 3) / 4 * 4;
        }

        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(headAt + 8), unchecked(0xB1B0AFBA - Checksum(result)));
        return result;
    }

    private static uint Checksum(ReadOnlySpan<byte> data)
    {
        uint sum = 0;
        for (var i = 0; i + 3 < data.Length; i += 4)
        {
            sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(data[i..]));
        }

        return sum;
    }
}
