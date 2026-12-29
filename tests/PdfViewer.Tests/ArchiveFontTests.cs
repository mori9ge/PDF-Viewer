using System.Buffers.Binary;
using System.Text;
using PdfViewer.Core.Archive;
using PdfViewer.Core.Security;

namespace PdfViewer.Tests;

/// <summary>Decisions 189, 190: embedding and repairing fonts, with a small TrueType font made here (glyph 1 = A, 2 = B, 3 is made of 1).</summary>
public sealed class ArchiveFontTests
{
    /// <param name="rights">fsType of the table OS/2.</param>
    private static byte[] Font(int rights = 0, bool symbol = false)
    {
        static byte[] Words(params int[] values)
        {
            var result = new byte[2 * values.Length];
            for (var i = 0; i < values.Length; i++)
            {
                BinaryPrimitives.WriteInt16BigEndian(result.AsSpan(2 * i), unchecked((short)values[i]));
            }

            return result;
        }

        var head = new byte[54];
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(18), 1000);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(12), 0x5F0F3CF5);
        var hhea = new byte[36];
        BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(4), 800);
        BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(6), -200);
        BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(34), 2); // the width of glyph 1 counts for 2 and 3 as well
        var maxp = new byte[32];
        maxp[1] = 1;
        BinaryPrimitives.WriteInt16BigEndian(maxp.AsSpan(4), 4);
        var simple = Words(1, 0, 0, 500, 700, 2, 0, 0x0101, 0x0100, 0, 500, 0, 0, 0, 700); // one triangle
        var composite = Words(-1, 0, 0, 500, 700, 0x0002, 1, 0);
        var (one, two) = (simple.Length / 2, composite.Length / 2);
        var first = symbol ? 0xF041 : 0x41;
        var cmap = Words(0, 1, 3, symbol ? 0 : 1, 0, 12, 4, 32, 0, 4, 4, 1, 0, first + 2, 0xFFFF, 0, first, 0xFFFF, 1 - first, 1, 0, 0);
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["OS/2"] = Words(4, 500, 400, 5, rights).Concat(new byte[86]).ToArray(),
            ["cmap"] = cmap,
            ["glyf"] = simple.Concat(simple).Concat(composite).ToArray(),
            ["head"] = head,
            ["hhea"] = hhea,
            ["hmtx"] = Words(250, 0, 600, 0, 10, 20),
            ["loca"] = Words(0, 0, one, 2 * one, (2 * one) + two),
            ["maxp"] = maxp,
        };
        using var file = new MemoryStream();
        file.Write(new byte[] { 0, 1, 0, 0, 0, (byte)tables.Count, 0, 0, 0, 0, 0, 0 });
        var offset = 12 + (16 * tables.Count);
        foreach (var (tag, data) in tables)
        {
            var entry = new byte[16];
            Encoding.ASCII.GetBytes(tag, entry);
            BinaryPrimitives.WriteInt32BigEndian(entry.AsSpan(8), offset);
            BinaryPrimitives.WriteInt32BigEndian(entry.AsSpan(12), data.Length);
            file.Write(entry);
            offset += (data.Length + 3) / 4 * 4;
        }

        foreach (var data in tables.Values)
        {
            file.Write(data);
            file.Write(new byte[((data.Length + 3) / 4 * 4) - data.Length]);
        }

        return file.ToArray();
    }

    private static (IReadOnlyList<ArchiveFinding> Findings, byte[] File) Convert(string font, string text, byte[]? substitute = null, byte[]? embedded = null)
    {
        var document = new ArchiveDocument();
        if (embedded is not null)
        {
            var file = document.Graph.Add(ArchiveDocument.Dict("<< >>"), embedded);
            font = font.Replace("FILE", $"{file.Number} 0 R", StringComparison.Ordinal);
        }

        document.Page($"BT /F 10 Tf {text} Tj ET", $"/Font << /F {document.Add(font)} >>");
        return document.Convert(new ArchiveDocument.Helper { Font = substitute });
    }

    /// <summary>The only font of a valid file.</summary>
    private static ArchiveFont Read(byte[] file)
    {
        Assert.Empty(ArchiveChecker.CheckFile(file, null, CancellationToken.None));
        var graph = PdfGraph.Read(file, CancellationToken.None);
        return new ArchiveFont(graph, graph.Objects.Select(o => o.Value).OfType<PdfDict>().First(d => graph.Name(d["/Type"]) == "/Font" && d["/DescendantFonts"] is null && d["/BaseFont"] is not null && d["/FirstChar"] is not null
            || d["/DescendantFonts"] is not null));
    }

    private const string Missing = "<< /Type /Font /Subtype /TrueType /BaseFont /Test /Encoding /WinAnsiEncoding /FirstChar 65 /LastChar 67 /Widths [600 600 600] >>";

    [Fact]
    public void The_test_font_is_understood()
    {
        var font = Assert.IsType<SfntFont>(ArchiveFont.Parse(Font()));
        Assert.Equal((4, 250.0, 600.0, 600.0), (font.GlyphCount, font.Width(0), font.Width(1), font.Width(3)));
        Assert.Equal(new[] { 1, 2, 3 }, new[] { 0x41, 0x42, 0x43 }.Select(c => font.CharacterMaps[(3, 1)][c]));
        Assert.Null(font.Width(4));
        Assert.Null(ArchiveFont.Parse(Font()[..100]));
        Assert.Null(ArchiveFont.Parse(new byte[] { 1, 2, 3, 4, 5 }));
    }

    [Fact]
    public void A_missing_font_is_embedded_with_the_glyphs_in_use()
    {
        var (findings, file) = Convert(Missing, "(C)", Font());
        Assert.Equal(new ArchiveFinding(ArchiveIssue.FontsEmbedded, 1, "Test"), Assert.Single(findings));
        var font = Read(file);
        Assert.Matches("^[A-Z]{6}\\+Test$", font.Name);
        Assert.Equal((3, 600.0), (font.Glyph('C')!.Value, font.Width('C')!.Value));
        Assert.Equal(0, font.Glyph('B'));

        // Glyph 3 is made of glyph 1, so that outline stays; glyph 2 is not used and is empty.
        var program = Assert.IsType<SfntFont>(font.Program);
        var kept = program.Rebuild(null, null, new HashSet<int> { 1, 2, 3 });
        Assert.Equal(program.Rebuild(null, null, new HashSet<int> { 3 }).Length, kept.Length);
        Assert.Contains("<43> <0043>", Encoding.ASCII.GetString(StreamCodec.Decode(PdfGraph.Read(file, CancellationToken.None), ToUnicode(file))!), StringComparison.Ordinal);
    }

    private static PdfObject ToUnicode(byte[] file)
    {
        var graph = PdfGraph.Read(file, CancellationToken.None);
        return graph.Objects.Select(o => graph.Stream((o.Value as PdfDict)?["/ToUnicode"])).OfType<PdfObject>().Single();
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(4, true)] // preview and print
    [InlineData(8, true)] // editable
    [InlineData(2, false)] // the maker forbids it
    [InlineData(0x200, false)] // bitmaps only
    public void The_rights_of_the_font_are_respected(int rights, bool allowed) =>
        Assert.Equal(allowed ? ArchiveIssue.FontsEmbedded : ArchiveIssue.FontNotEmbedded, Assert.Single(Convert(Missing, "(A)", Font(rights)).Findings).Issue);

    [Fact]
    public void Another_font_is_no_substitute()
    {
        Assert.Equal(ArchiveIssue.FontNotEmbedded, Convert(Missing.Replace("600 600 600", "555 600 600", StringComparison.Ordinal), "(A)", Font()).Findings.Single().Issue);
        Assert.Equal(ArchiveIssue.FontsEmbedded, Convert(Missing.Replace("600 600 600", "601 555 600", StringComparison.Ordinal), "(A)", Font()).Findings.Single().Issue); // rounded, and B is not used
        Assert.Equal(ArchiveIssue.FontNotEmbedded, Convert(Missing.Replace("/LastChar 67 /Widths [600 600 600]", "/LastChar 68 /Widths [600 600 600 600]", StringComparison.Ordinal), "(D)", Font()).Findings.Single().Issue); // it has no D
    }

    [Theory]
    [InlineData("/Flags 4", "/Encoding /WinAnsiEncoding", "600 600 600")] // a symbol font has no encoding
    [InlineData("/Flags 32", "", "600 600 600")] // a text font needs one
    [InlineData("/Flags 32", "/Encoding /WinAnsiEncoding", "640 600 600")] // other widths
    [InlineData("/Flags 32", "/Encoding << /Differences [65 /g17] >>", "600 600 600", ArchiveIssue.FontEntries)] // a name nobody knows
    [InlineData("/Flags 32", "/Encoding /WinAnsiEncoding", "600 600", ArchiveIssue.FontEntries)] // a width is missing
    public void Contradictions_in_an_embedded_font_are_resolved_or_refused(string flags, string encoding, string widths, ArchiveIssue expected = ArchiveIssue.FontsRepaired)
    {
        var font = $"<< /Type /Font /Subtype /TrueType /BaseFont /Test {encoding} /FirstChar 65 /LastChar 67 /Widths [{widths}] /FontDescriptor << /Type /FontDescriptor /FontName /Test {flags} /FontFile2 FILE /CIDSet FILE >> >>";
        var (findings, file) = Convert(font, "(AB)", embedded: Font());
        Assert.Equal(expected, Assert.Single(findings).Issue);
        if (expected == ArchiveIssue.FontsRepaired)
        {
            var repaired = Read(file);
            Assert.Equal(new int?[] { 1, 2 }, new[] { repaired.Glyph('A'), repaired.Glyph('B') });
            Assert.Equal(repaired.Width('A'), repaired.Program!.Width(1));
            Assert.Equal(600, repaired.Program.Width(2));
        }
    }

    [Fact]
    public void A_correct_font_stays_as_it_is()
    {
        const string Correct = "<< /Type /Font /Subtype /TrueType /BaseFont /Test /Encoding /WinAnsiEncoding /FirstChar 65 /LastChar 67 /Widths [600 600 600] /FontDescriptor << /Type /FontDescriptor /FontName /Test /Flags 32 /FontFile2 FILE >> >>";
        var (findings, file) = Convert(Correct, "(ABC)", embedded: Font());
        Assert.Empty(findings);
        Read(file);
        Assert.True(file.AsSpan().IndexOf(Font()) > 0);
        Assert.Equal(ArchiveIssue.GlyphsMissing, Convert(Correct.Replace("/LastChar 67 /Widths [600 600 600]", "/LastChar 68 /Widths [600 600 600 0]", StringComparison.Ordinal), "(D)", embedded: Font()).Findings.Single().Issue);
        Assert.Equal(ArchiveIssue.FontDamaged, Convert(Correct, "(A)", embedded: Font()[..90]).Findings.Single().Issue);
    }

    [Theory]
    [InlineData("<00010002>", "/W [1 [600 600]]", null)]
    [InlineData("<00010002>", "/W [1 2 640]", ArchiveIssue.FontsRepaired)]
    [InlineData("<00010009>", "/DW 600", ArchiveIssue.GlyphsMissing)]
    [InlineData("<0000>", "/DW 250", ArchiveIssue.GlyphsMissing)] // the sign for missing characters
    public void Composite_fonts(string text, string widths, ArchiveIssue? expected)
    {
        var font = $"<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-H /DescendantFonts [<< /Type /Font /Subtype /CIDFontType2 /BaseFont /Test /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> {widths} /FontDescriptor << /Type /FontDescriptor /FontName /Test /Flags 4 /FontFile2 FILE >> >>] >>";
        var (findings, file) = Convert(font, text, embedded: Font());
        Assert.Equal(expected, findings.SingleOrDefault()?.Issue);
        if (expected is null or ArchiveIssue.FontsRepaired)
        {
            var read = Read(file);
            Assert.Equal(read.Width(1), read.Program!.Width(read.Glyph(1)!.Value));
        }
    }

    [Fact]
    public void Fonts_drawn_by_the_document_itself()
    {
        var document = new ArchiveDocument();
        var glyph = document.Add("<< >>", "500 0 d0 0 0 500 700 re f");
        string Type3(int width) => $"/Font << /F << /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /FontMatrix [0.001 0 0 0.001 0 0] /CharProcs << /a {glyph} >> /Encoding << /Differences [97 /a] >> /FirstChar 97 /LastChar 97 /Widths [{width}] >> >>";
        document.Page("BT /F 9 Tf (a) Tj ET", Type3(500));
        Assert.Empty(document.Convert().Findings);
        document.Page("BT /F 9 Tf (a) Tj ET", Type3(700));
        Assert.Equal(ArchiveIssue.FontWidths, document.Convert().Findings.Single().Issue);
    }

    /// <summary>A symbol map (3, 0): codes lie at 0xF000.</summary>
    [Fact]
    public void Symbol_fonts_are_embedded_too()
    {
        var (findings, file) = Convert(Missing.Replace("/Encoding /WinAnsiEncoding", "/FontDescriptor << /Type /FontDescriptor /FontName /Test /Flags 4 >>", StringComparison.Ordinal), "(B)", Font(symbol: true));
        Assert.Equal(ArchiveIssue.FontsEmbedded, Assert.Single(findings).Issue);
        Assert.Equal(2, Read(file).Glyph('B'));
    }
}
