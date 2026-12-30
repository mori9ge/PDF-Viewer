using System.Text;
using PdfViewer.Core.Archive;
using PdfViewer.Core.Security;

namespace PdfViewer.Tests;

/// <summary>The formats inside a PDF that the conversion to PDF/A reads and writes: names of glyphs, character maps, profiles, pictures.</summary>
public sealed class ArchiveFormatTests
{
    [Fact]
    public void Encodings_have_the_right_names_at_the_right_codes()
    {
        Assert.Equal(391, GlyphNames.Standard.Length);
        Assert.Equal(("zcaron", "exclamsmall", "Semibold"), (GlyphNames.Standard[228], GlyphNames.Standard[229], GlyphNames.Standard[390]));
        Assert.Equal(149, GlyphNames.StandardEncoding.Count(n => n is not null));
        Assert.Equal(("quoteright", "quoteleft", "germandbls", "fi"), (GlyphNames.StandardEncoding[39], GlyphNames.StandardEncoding[96], GlyphNames.StandardEncoding[251], GlyphNames.StandardEncoding[174]));
        Assert.Equal(("quotesingle", "grave", "Euro", "adieresis", "hyphen", "space"), (GlyphNames.WinAnsiEncoding[39], GlyphNames.WinAnsiEncoding[96], GlyphNames.WinAnsiEncoding[128], GlyphNames.WinAnsiEncoding[228], GlyphNames.WinAnsiEncoding[173], GlyphNames.WinAnsiEncoding[160]));
        Assert.Equal(("Adieresis", "germandbls", "currency", "caron"), (GlyphNames.MacRomanEncoding[128], GlyphNames.MacRomanEncoding[167], GlyphNames.MacRomanEncoding[219], GlyphNames.MacRomanEncoding[255]));
        Assert.All(GlyphNames.WinAnsiEncoding.Skip(32), Assert.NotNull);
        Assert.All(GlyphNames.MacRomanEncoding.Skip(128), Assert.NotNull);
        Assert.Equal(("alpha", "similar", "Euro", "bracerightbt"), (GlyphNames.OfSymbolFont("Symbol")![97], GlyphNames.OfSymbolFont("Symbol")![126], GlyphNames.OfSymbolFont("Symbol")![160], GlyphNames.OfSymbolFont("Symbol")![254]));
        var dingbats = GlyphNames.OfSymbolFont("ZapfDingbats")!;
        Assert.Equal(("a20", "a100", "a96", "a101", "a182", "a191"), (dingbats[52], dingbats[126], dingbats[141], dingbats[161], dingbats[239], dingbats[254]));
        Assert.Equal((0xE4, 0x2022, 0x1F600), (GlyphNames.Character("adieresis"), GlyphNames.Character("uni2022"), GlyphNames.Character("u1F600")));
        Assert.Null(GlyphNames.Character("g123"));
    }

    [Fact]
    public void Embedded_character_maps_are_read()
    {
        var document = new ArchiveDocument();
        var map = document.Add("<< /Type /CMap >>", "/WMode 1 def 2 begincodespacerange <00> <7F> <8000> <FFFF> endcodespacerange 1 begincidrange <20> <7E> 1 endcidrange 2 begincidchar <8001> 500 <8002> 700 endcidchar");
        var read = CharacterMap.Of(document.Graph, ArchiveDocument.Value(map))!;
        var cids = new HashSet<int>();
        read.Read(new byte[] { 0x20, 0x21, 0x80, 0x01, 0x80, 0x02, 0x10, 0x80 }, cids);
        Assert.Equal(new[] { 0, 1, 2, 500, 700 }, cids.Order());
        Assert.Equal((1, 700L), (read.WritingMode, read.LargestCid));
        Assert.Null(CharacterMap.Of(document.Graph, new PdfName("/90ms-RKSJ-H")));
    }

    [Fact]
    public void Profiles_are_what_they_say()
    {
        var srgb = IccProfile.CreateSrgb();
        Assert.Equal((3, 3), (IccProfile.Components(srgb), IccProfile.Components(srgb, forOutput: true)));
        var cmyk = IccProfile.CreateCmyk(new byte[3 * IccProfile.CmykColors]);
        Assert.Equal((4, 0), (IccProfile.Components(cmyk), IccProfile.Components(cmyk, forOutput: true))); // describes colors, but no output device
        Assert.Equal(srgb, IccProfile.CreateSrgb());
        Assert.Equal(0, IccProfile.Components(srgb.AsSpan(0, srgb.Length - 1)));
        srgb[8] = 5;
        Assert.Equal(0, IccProfile.Components(srgb));
        Assert.Throws<ArgumentException>(() => IccProfile.CreateCmyk(new byte[3]));
    }

    [Theory]
    [InlineData(3, 7, 1, 16, false, true)]
    [InlineData(1, 15, 1, 17, false, true)]
    [InlineData(2, 7, 1, 16, false, false)] // two channels
    [InlineData(3, 7, 1, 19, false, false)] // CIEJab
    [InlineData(3, 7, 5, 16, false, false)] // unknown method
    [InlineData(3, 7, 5, 16, true, true)] // the color space of the PDF counts
    [InlineData(3, 255, 1, 16, false, false)] // different depths
    public void Jpeg_2000_headers(int channels, int depth, int method, int space, bool hasColorSpace, bool expected)
    {
        static byte[] Box(string type, params byte[] content) => new byte[] { 0, 0, 0, (byte)(content.Length + 8) }.Concat(Encoding.ASCII.GetBytes(type)).Concat(content).ToArray();
        var header = Box("ihdr", 0, 0, 0, 1, 0, 0, 0, 1, 0, (byte)channels, (byte)depth, 7, 0, 0).Concat(Box("colr", (byte)method, 0, 0, 0, 0, 0, (byte)space)).ToArray();
        var file = Box("jP  ", 13, 10, 0x87, 10).Concat(Box("jp2h", depth == 255 ? header.Concat(Box("bpcc", 7, 7, 8)).ToArray() : header)).ToArray();
        Assert.Equal(expected, Jpeg2000.IsAllowed(file, hasColorSpace));
        Assert.False(Jpeg2000.IsAllowed(file.AsSpan(0, 20), hasColorSpace));
    }

    [Fact]
    public void Names_have_one_spelling()
    {
        Assert.Equal("/JavaScript", PdfGraph.Normalize("/#4AavaScri#70t"));
        Assert.Equal("/A#20B#23#2F", PdfGraph.Normalize("/A#20B#23#2f"));
        Assert.Equal("Arial Bold", ArchiveConverter.DisplayName("ABCDEF+Arial,Bold"));
        Assert.Equal("Schräg", ArchiveConverter.DisplayName("Schr\u00C3\u00A4g"));
    }
}
