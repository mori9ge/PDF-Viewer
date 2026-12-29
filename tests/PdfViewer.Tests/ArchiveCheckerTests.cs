using System.Text;
using PdfViewer.Core.Archive;
using PdfViewer.Core.Security;

namespace PdfViewer.Tests;

/// <summary>Decision 192: the check finds what the conversion would never write. Each case damages one thing in a valid file.</summary>
public sealed class ArchiveCheckerTests
{
    private static byte[] Valid()
    {
        var document = new ArchiveDocument();
        document.Page("0 g 0 0 9 9 re f", more: "/Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] /A << /S /URI /URI (https://example.com) >> >>]");
        return document.Convert().File;
    }

    private static ArchiveIssue[] Check(Action<PdfGraph, PdfDict, PdfDict> change)
    {
        var graph = PdfGraph.Read(Valid(), CancellationToken.None);
        var catalog = graph.Dict(graph.Trailer["/Root"])!;
        change(graph, catalog, graph.Dict(graph.Array(graph.Dict(catalog["/Pages"])!["/Kids"])!.Items[0])!);
        using var target = new MemoryStream();
        graph.Write(target, new byte[16], CancellationToken.None);
        return ArchiveChecker.CheckFile(target.ToArray(), null, CancellationToken.None).Select(f => f.Issue).ToArray();
    }

    [Fact]
    public void The_valid_file_has_no_violation() => Assert.Empty(Check((_, _, _) => { }));

    [Theory]
    [InlineData("/OpenAction", "<< /S /JavaScript /JS (x) >>")]
    [InlineData("/AA", "<< >>")]
    [InlineData("/AcroForm", "<< /Fields [] >>")]
    [InlineData("/Names", "<< /EmbeddedFiles << /Names [] >> >>")]
    [InlineData("/Requirements", "[]")]
    [InlineData("/X", "<< /S /Launch /F (a) >>")]
    [InlineData("/X", "<< /Type /Filespec /F (a) /EF << >> >>")]
    [InlineData("/OCProperties", "<< /OCGs [] /D << /AS [] /Name (a) >> >>")]
    [InlineData("/OCProperties", "<< /OCGs [] /D << >> >>")]
    public void Forbidden_things_in_the_catalog(string key, string value) =>
        Assert.Contains(ArchiveIssue.ForbiddenContent, Check((_, catalog, _) => catalog.Set(key, ArchiveDocument.Value(value))));

    [Theory]
    [InlineData("<pdfaid:part>2", "<pdfaid:part>1")]
    [InlineData("<pdfaid:part>2", "<pdfaid:part>3")]
    [InlineData("conformance>B<", "conformance>A<")]
    [InlineData("dc:format", "dc:other")]
    public void A_wrong_mark(string text, string other) => Assert.Contains(ArchiveIssue.Marking, Check((graph, catalog, _) =>
    {
        var stream = graph.Stream(catalog["/Metadata"])!;
        graph.Replace(stream.Number, stream.Value, Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(stream.Stream!).Replace(text, other, StringComparison.Ordinal)));
    }));

    [Fact]
    public void A_missing_mark_or_profile()
    {
        Assert.Contains(ArchiveIssue.Marking, Check((_, catalog, _) => catalog.Remove("/Metadata")));
        Assert.Contains(ArchiveIssue.OutputProfile, Check((_, catalog, _) => catalog.Remove("/OutputIntents")));
        Assert.Contains(ArchiveIssue.OutputProfile, Check((graph, catalog, _) =>
        {
            var intent = graph.Dict(graph.Array(catalog["/OutputIntents"])!.Items[0])!;
            intent.Set("/DestOutputProfile", graph.AddStream(ArchiveDocument.Dict("<< /N 4 >>"), IccProfile.CreateCmyk(new byte[3 * IccProfile.CmykColors])));
        }));
    }

    [Theory]
    [InlineData("<< /Subtype /Link /Rect [0 0 9 9] >>")]
    [InlineData("<< /Subtype /Link /Rect [0 0 9 9] /F 6 >>")]
    [InlineData("<< /Subtype /Square /Rect [0 0 9 9] /F 4 >>")]
    [InlineData("<< /Subtype /Square /Rect [0 0 9 9] /F 4 /AP << /N << >> >> >>")]
    [InlineData("<< /Subtype /Movie /Rect [0 0 0 0] /F 4 >>")]
    [InlineData("<< /Subtype /Widget /Rect [0 0 0 0] /F 4 >>")]
    public void Annotations_against_the_rules(string annotation) =>
        Assert.Contains(ArchiveIssue.AnnotationRules, Check((_, _, page) => page.Set("/Annots", ArchiveDocument.Value($"[{annotation}]"))));

    [Theory]
    [InlineData("0 0 0 1 k", "", ArchiveIssue.ColorSpace)]
    [InlineData("BT /F 9 Tf (A) Tj ET", "/Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >>", ArchiveIssue.FontNotEmbedded)]
    [InlineData("/G gs", "/ExtGState << /G << /TR /Identity >> >>", ArchiveIssue.ForbiddenContent)]
    [InlineData("/G gs", "/ExtGState << /G << /BM /Neu >> >>", ArchiveIssue.Transparency)]
    [InlineData("(zu lang", "", ArchiveIssue.ContentDamaged)]
    [InlineData("q q q q q q q q q q q q q q q q q q q q q q q q q q q q q", "", ArchiveIssue.ContentLimits)]
    public void Contents_against_the_rules(string content, string resources, ArchiveIssue expected) => Assert.Contains(expected, Check((graph, _, page) =>
    {
        page.Set("/Contents", graph.Add(ArchiveDocument.Dict("<< >>"), Encoding.Latin1.GetBytes(content)));
        page.Set("/Resources", ArchiveDocument.Value($"<< {resources} >>"));
    }));

    [Theory]
    [InlineData("<< /Filter /LZWDecode >>", ArchiveIssue.Structure)]
    [InlineData("<< /F (daneben.bin) >>", ArchiveIssue.Structure)]
    [InlineData("<< /Type /Metadata /Subtype /XML >>", ArchiveIssue.ForbiddenContent)]
    [InlineData("<< /Subtype /Image /BitsPerComponent 3 >>", ArchiveIssue.Picture)]
    [InlineData("<< /Subtype /Image /Interpolate true >>", ArchiveIssue.Picture)]
    [InlineData("<< /Subtype /Image /Filter /JPXDecode >>", ArchiveIssue.Jpeg2000)]
    [InlineData("<< /Subtype /PS >>", ArchiveIssue.ForbiddenContent)]
    public void Streams_against_the_rules(string dictionary, ArchiveIssue expected) =>
        Assert.Contains(expected, Check((graph, catalog, _) => catalog.Set("/X", graph.Add(ArchiveDocument.Value(dictionary), new byte[] { 1 }))));

    [Fact]
    public void Limits_of_values()
    {
        Assert.Contains(ArchiveIssue.ContentLimits, Check((_, catalog, _) => catalog.Set("/X", new PdfString(new byte[32768]))));
        Assert.Contains(ArchiveIssue.ContentLimits, Check((_, catalog, _) => catalog.Set("/X", new PdfName("/" + new string('a', 128)))));
        Assert.Contains(ArchiveIssue.ContentLimits, Check((_, catalog, _) => catalog.Set("/X", new PdfRaw("2147483648"))));
        Assert.Empty(Check((_, catalog, _) => catalog.Set("/X", ArchiveDocument.Value("[2147483647 -0.5 1.5 /a (b) true null]"))));
    }

    [Fact]
    public void First_and_last_bytes()
    {
        var valid = Valid();
        ArchiveIssue[] Of(byte[] file) => ArchiveChecker.CheckFile(file, null, CancellationToken.None).Select(f => f.Issue).ToArray();
        var noComment = valid.ToArray();
        noComment[10] = (byte)'a';
        Assert.Equal(new[] { ArchiveIssue.FileFormat }, Of(noComment));
        Assert.Equal(new[] { ArchiveIssue.FileFormat }, Of(valid.Append((byte)'x').ToArray()));
        Assert.Equal(new[] { ArchiveIssue.FileFormat }, Of(valid[..^20]));
        Assert.Equal(new[] { ArchiveIssue.FileFormat }, Of(Array.Empty<byte>()));

        // Encrypted: refused by the reader.
        using var encrypted = new MemoryStream();
        using var encryption = Aes256Encryption.Create("geheim");
        PdfEncryptor.Encrypt(valid, encrypted, encryption);
        Assert.Equal(new[] { ArchiveIssue.FileFormat }, Of(encrypted.ToArray()));
    }
}
