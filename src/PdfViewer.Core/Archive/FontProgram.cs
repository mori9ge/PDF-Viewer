namespace PdfViewer.Core.Archive;

/// <summary>An embedded font file as far as PDF/A asks about it: which glyphs there are, how they are named and how wide they are.</summary>
internal abstract class FontProgram
{
    public abstract int GlyphCount { get; }

    /// <summary>The advance width in thousandths of the font size, or null if it cannot be read.</summary>
    public abstract double? Width(int glyph);

    /// <summary>The glyph with this name, or -1.</summary>
    public abstract int Glyph(string name);

    /// <summary>The names of the codes in the encoding the font brings along; null: it has none, or one that is not known here.</summary>
    public virtual string?[]? BuiltInEncoding => null;

    /// <summary>The glyph of a character identifier; -1: not there. Fonts without identifiers use the number of the glyph (ISO 32000-1, 9.7.4.2).</summary>
    public virtual int GlyphOfCid(int cid) => cid < GlyphCount ? cid : -1;
}

/// <summary>Reads big-endian numbers of font files; outside of the data everything is an <see cref="InvalidDataException"/>.</summary>
internal readonly struct FontData(byte[] data, int start, int length)
{
    public FontData(byte[] data)
        : this(data, 0, data.Length)
    {
    }

    public int Length => length;

    public byte U8(int at) => at >= 0 && at < length ? data[start + at] : throw new InvalidDataException();

    public int U16(int at) => (U8(at) << 8) | U8(at + 1);

    public int S16(int at) => (short)U16(at);

    public long U32(int at) => ((long)U16(at) << 16) | (uint)U16(at + 2);

    public FontData Slice(long at, long count) => at >= 0 && count >= 0 && at + count <= length ? new FontData(data, start + (int)at, (int)count) : throw new InvalidDataException();

    public ReadOnlySpan<byte> Span => data.AsSpan(start, length);
}
