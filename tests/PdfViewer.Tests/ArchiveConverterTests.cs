using System.Text;
using PdfViewer.Core;
using PdfViewer.Core.Archive;
using PdfViewer.Core.Security;

namespace PdfViewer.Tests;

/// <summary>Decision 190: what is converted, removed and refused, on documents made of a few objects.</summary>
public sealed class ArchiveConverterTests
{
    private static readonly byte[] SamplePixels = { 0, 0, 0, 255, 255, 255, 255, 255, 10, 20, 30, 255, 200, 200, 200, 255 };

    private static ArchiveIssue[] Issues(IReadOnlyList<ArchiveFinding> findings) => findings.Select(f => f.Issue).ToArray();

    private static PdfGraph Read(byte[] file)
    {
        Assert.Empty(ArchiveChecker.CheckFile(file, null, CancellationToken.None));
        return PdfGraph.Read(file, CancellationToken.None);
    }

    private static PdfDict Catalog(PdfGraph graph) => graph.Dict(graph.Trailer["/Root"])!;

    private static PdfDict Page(PdfGraph graph, int index = 0) => graph.Dict(graph.Array(graph.Dict(Catalog(graph)["/Pages"])!["/Kids"])!.Items[index])!;

    private static string All(byte[] file) => Encoding.Latin1.GetString(file);

    [Fact]
    public void A_plain_document_only_gets_mark_profile_and_metadata()
    {
        var document = new ArchiveDocument();
        document.Page("1 0 0 rg 10 10 100 100 re f");
        document.Graph.Trailer.Set("/Info", ArchiveDocument.Dict("<< /Title <FEFF00DC0062006500720073006900630068007400260031> /Author (A \\(B\\)) /CreationDate (D:20260102030405+01'00') >>"));
        var (findings, file) = document.Convert();
        Assert.Empty(findings);

        var graph = Read(file);
        var xmp = Encoding.UTF8.GetString(graph.Stream(Catalog(graph)["/Metadata"])!.Stream!);
        Assert.Contains("<pdfaid:part>2</pdfaid:part>", xmp, StringComparison.Ordinal);
        Assert.Contains("<pdfaid:conformance>B</pdfaid:conformance>", xmp, StringComparison.Ordinal);
        Assert.Contains("Übersicht&amp;1", xmp, StringComparison.Ordinal);
        Assert.Contains("A (B)", xmp, StringComparison.Ordinal);
        Assert.Contains("<xmp:CreateDate>2026-01-02T02:04:05+00:00</xmp:CreateDate>", xmp, StringComparison.Ordinal);
        Assert.Contains("<xmp:ModifyDate>2026-12-29T10:00:00+00:00</xmp:ModifyDate>", xmp, StringComparison.Ordinal);
        Assert.StartsWith("%PDF-1.7\n%", All(file), StringComparison.Ordinal);
        Assert.EndsWith("%%EOF\n", All(file), StringComparison.Ordinal);
        Assert.Equal("1 0 0 rg 10 10 100 100 re f", Encoding.Latin1.GetString(graph.Stream(Page(graph)["/Contents"])!.Stream!)); // byte for byte
    }

    [Fact]
    public void Scripts_and_forbidden_actions_go_and_allowed_ones_stay()
    {
        var document = new ArchiveDocument();
        var goTo = document.Add("<< /S /GoTo /D [0 /Fit] >>");
        document.Page("n", more: $"/AA << /O << /S /JavaScript /JS (x) >> >> /Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] /A << /S /Launch /F (a.exe) /Next {goTo} >> >> << /Type /Annot /Subtype /Link /Rect [0 0 9 9] /A << /S /URI /URI (https://example.com) >> >> << /Type /Annot /Subtype /Link /Rect [0 0 9 9] /A << /S /Named /N /Print >> >>]");
        document.Catalog.Set("/OpenAction", ArchiveDocument.Value("<< /S /Java#53cript /JS (boese) >>")); // a spelling that hides the name
        document.Catalog.Set("/Names", ArchiveDocument.Value("<< /JavaScript << /Names [(a) << /S /JavaScript /JS (boese) >>] >> /Dests << /Names [(z) [0 /Fit]] >> >>"));
        var (findings, file) = document.Convert();
        Assert.Equal(new[] { ArchiveIssue.Scripts, ArchiveIssue.Actions }, Issues(findings));

        var graph = Read(file);
        Assert.DoesNotContain("626F657365", All(file), StringComparison.Ordinal); // "boese"
        Assert.Null(Catalog(graph)["/OpenAction"]);
        Assert.NotNull(graph.Dict(Catalog(graph)["/Names"])!["/Dests"]);
        var links = graph.Array(Page(graph)["/Annots"])!.Items.ConvertAll(a => graph.Name(graph.Dict(graph.Dict(a)!["/A"])?["/S"]));
        Assert.Equal(new[] { "/GoTo", "/URI", null }, links);
    }

    [Fact]
    public void Attachments_go_with_their_annotations()
    {
        var document = new ArchiveDocument();
        var file = document.Add("<< /Type /EmbeddedFile >>", "geheime Beilage");
        var spec = document.Add($"<< /Type /Filespec /F (a.txt) /UF (a.txt) /EF << /F {file} >> >>");
        document.Page("n", more: $"/Annots [<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 9 9] /FS {spec} >>]");
        document.Catalog.Set("/Names", ArchiveDocument.Value($"<< /EmbeddedFiles << /Kids [<< /Names [(a) {spec} (b) {spec}] >>] >> >>"));
        document.Catalog.Set("/AF", ArchiveDocument.Value($"[{spec}]"));
        var (findings, result) = document.Convert();
        Assert.Equal(new ArchiveFinding(ArchiveIssue.Attachments, 3), Assert.Single(findings));
        Read(result);
        Assert.DoesNotContain("geheime Beilage", All(result), StringComparison.Ordinal);
    }

    [Fact]
    public void Form_fields_become_part_of_the_page()
    {
        var document = new ArchiveDocument();
        var look = document.Add("<< /Subtype /Form /BBox [0 0 50 10] >>", "0 g 0 0 50 10 re f");
        var off = document.Add("<< /BBox [0 0 10 10] >>", "n");
        var text = document.Add($"<< /Type /Annot /Subtype /Widget /FT /Tx /T (a) /Rect [100 200 200 220] /AP << /N {look} >> >>");
        var box = document.Add($"<< /Type /Annot /Subtype /Widget /FT /Btn /T (b) /AS /Off /Rect [0 0 10 10] /AP << /N << /Off {off} /Yes {look} >> >> >>");
        var hidden = document.Add($"<< /Type /Annot /Subtype /Widget /FT /Tx /T (c) /F 2 /Rect [0 0 10 10] /AP << /N {look} >> >>");
        var signature = document.Add($"<< /Type /Annot /Subtype /Widget /FT /Sig /T (d) /V << /Type /Sig >> /Rect [0 0 10 10] /AP << /N {look} >> >>");
        document.Page("q 1 0 0 1 5 5 cm q", more: $"/Annots [{text} {box} {hidden} {signature}]");
        document.Catalog.Set("/AcroForm", ArchiveDocument.Value($"<< /Fields [{text} {box} {hidden} {signature}] /NeedAppearances true /XFA (x) >>"));
        document.Catalog.Set("/StructTreeRoot", ArchiveDocument.Value($"<< /Type /StructTreeRoot /K << /S /Form /K [<< /Type /OBJR /Obj {text} >> 7] >> >>"));
        var (findings, file) = document.Convert();
        Assert.Equal(new[] { new ArchiveFinding(ArchiveIssue.FormFields, 3), new ArchiveFinding(ArchiveIssue.Signatures, 1) }, findings);

        var graph = Read(file);
        Assert.Null(Catalog(graph)["/AcroForm"]);
        Assert.Null(Page(graph)["/Annots"]);
        Assert.DoesNotContain("/OBJR", All(file), StringComparison.Ordinal);
        var parts = graph.Array(Page(graph)["/Contents"])!.Items.ConvertAll(c => Encoding.Latin1.GetString(StreamCodec.Decode(graph, graph.Stream(c)!)!));
        Assert.Equal(3, parts.Count);
        Assert.Equal("q\n", parts[0]);
        Assert.StartsWith("\nQ Q Q ", parts[2], StringComparison.Ordinal); // the two states the page leaves open, and the one around it
        Assert.Contains("q 2 0 0 2 100 200 cm /PvField1 Do Q", parts[2], StringComparison.Ordinal);
        Assert.Contains("/PvField3 Do", parts[2], StringComparison.Ordinal);
        Assert.DoesNotContain("/PvField4", parts[2], StringComparison.Ordinal); // the hidden one is not drawn
    }

    [Fact]
    public void Annotations_get_the_flags_and_looks_the_standard_asks_for()
    {
        var document = new ArchiveDocument();
        var look = document.Add("<< /Subtype /Form /BBox [0 0 9 9] >>", "0 g 0 0 9 9 re f");
        document.Page("n", more: "/Annots ["
            + $"<< /Subtype /Square /Rect [0 0 9 9] /F 4 /AP << /N {look} /D {look} >> >>"
            + $"<< /Subtype /Square /Rect [0 0 9 9] /AP << /N {look} >> >>"
            + $"<< /Subtype /Square /Rect [0 0 9 9] /F 2 /AP << /N {look} >> /Contents (versteckt) >>"
            + "<< /Subtype /Line /Rect [0 0 9 9] /F 4 >>"
            + "<< /Subtype /Text /Rect [0 0 9 9] /F 4 >>"
            + "<< /Subtype /Text /Rect [0 0 9 9] /F 30 /IRT 1 0 R /Contents (Antwort) >>"
            + $"<< /Subtype /Screen /Rect [0 0 9 9] /AP << /N {look} >> >>"
            + "<< /Subtype /Popup /Rect [0 0 9 9] /F 0 >>]");
        var (findings, file) = document.Convert();
        Assert.Equal(new[] { ArchiveIssue.AnnotationsPrinted, ArchiveIssue.AnnotationsWithoutLook, ArchiveIssue.HiddenAnnotations, ArchiveIssue.Multimedia }, Issues(findings));

        var graph = Read(file);
        var annotations = graph.Array(Page(graph)["/Annots"])!.Items.ConvertAll(a => graph.Dict(a)!);
        Assert.Equal(new[] { "/Square", "/Square", "/Square", "/Line", "/Text", "/Text", "/Popup" }, annotations.Select(a => graph.Name(a["/Subtype"])));
        Assert.All(annotations, a => Assert.Equal(4, graph.Integer(a["/F"]) & 0x127));
        var hidden = graph.Stream(graph.Dict(annotations[2]["/AP"])!["/N"])!;
        Assert.Empty(StreamCodec.Decode(graph, hidden)!); // still not to be seen, but its text is there
        Assert.NotNull(annotations[2]["/Contents"]);
        Assert.Contains("/PvField1", All(file), StringComparison.Ordinal); // what the video showed stays
    }

    [Fact]
    public void Cmyk_gets_a_profile_wherever_it_is_used()
    {
        var document = new ArchiveDocument();
        var image = document.Add("<< /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceCMYK >>", "\0\0\0\0");
        var function = "<< /FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [0 1 0 0] /N 1 >>";
        document.Page(
            "0 0 0 1 k /Spot cs 1 scn /Bild Do /Weich gs",
            $"/XObject << /Bild {image} >> /ColorSpace << /Spot [/Separation /Rot /DeviceCMYK {function}] /Index [/Indexed /DeviceCMYK 0 <00000000>] >> /ExtGState << /Weich << /OPM 1 /op true /BM [/Seltsam /Multiply] >> >>",
            "/Group << /S /Transparency /CS /DeviceCMYK >>");
        var (findings, file) = document.Convert();
        Assert.Equal(new[] { ArchiveIssue.CmykDefined, ArchiveIssue.Overprinting, ArchiveIssue.BlendingInRgb }, Issues(findings));
        var graph = Read(file);
        Assert.DoesNotContain("/DeviceCMYK", All(file), StringComparison.Ordinal);
        Assert.NotNull(graph.Dict(graph.Dict(Page(graph)["/Resources"])!["/ColorSpace"])!["/DefaultCMYK"]);
        Assert.Contains("/BM /Multiply", All(file), StringComparison.Ordinal);
    }

    [Fact]
    public void A_damaged_profile_is_replaced_and_a_forbidden_filter_unpacked()
    {
        var document = new ArchiveDocument();
        var profile = document.Add("<< /N 3 >>", "kein Profil");
        document.Page("/P cs 0 0 0 sc", $"/ColorSpace << /P [/ICCBased {profile}] >>");
        var contents = document.Add("<< /Filter /LZWDecode >>", "\u0080\u000B\u0060\u0050\u0022\u000C\u000C\u0085\u0001");
        document.Catalog.Set("/X", ArchiveDocument.Value(contents));
        var (findings, file) = document.Convert();
        Assert.Equal(new[] { ArchiveIssue.ColorProfileReplaced }, Issues(findings));
        var graph = Read(file);
        Assert.DoesNotContain("/LZWDecode", All(file), StringComparison.Ordinal);
        Assert.Equal("-----A---B", Encoding.ASCII.GetString(StreamCodec.Decode(graph, graph.Stream(Catalog(graph)["/X"])!)!)); // the example of ISO 32000-1, 7.4.4.2
    }

    [Fact]
    public void Layers_get_names_and_a_complete_list_and_do_not_switch_by_themselves()
    {
        var document = new ArchiveDocument();
        document.Page("n");
        var (a, b) = (document.Add("<< /Type /OCG /Name (A) >>"), document.Add("<< /Type /OCG /Name (B) >>"));
        document.Catalog.Set("/OCProperties", ArchiveDocument.Value($"<< /OCGs [{a} {b}] /D << /Order [(Gruppe) [{a}]] /AS [<< /Event /Print >>] >> /Configs [<< /Name (Ebenen) >>] >>"));
        var (findings, file) = document.Convert();
        Assert.Equal(new[] { ArchiveIssue.LayersNotAutomatic }, Issues(findings));
        Read(file);
    }

    [Theory]
    [InlineData("0 0 m 5 5 l S ungueltig", "", "", ArchiveIssue.ContentDamaged)]
    [InlineData("<414> pop", "", "", ArchiveIssue.ContentDamaged)]
    [InlineData("/Fehlt Do", "", "", ArchiveIssue.ContentDamaged)]
    [InlineData("/Komisch ri", "", "", ArchiveIssue.ContentDamaged)]
    [InlineData("BI /W 1 /H 1 /BPC 8 /CS /G /F /LZW ID xx EI", "", "", ArchiveIssue.Picture)]
    [InlineData("/G gs", "/ExtGState << /G << /BM /Erfunden >> >>", "", ArchiveIssue.Transparency)]
    [InlineData("/C cs", "/ColorSpace << /C [/Erfunden] >>", "", ArchiveIssue.ColorSpace)]
    [InlineData("n", "", "/CropBox [0 0 1 1]", ArchiveIssue.PageSize)]
    [InlineData("n", "", "/CropBox [0 0 20000 100]", ArchiveIssue.PageSize)]
    [InlineData("BT /F 9 Tf (A) Tj ET", "/Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Unbekannt /FirstChar 65 /LastChar 65 /Widths [600] >> >>", "", ArchiveIssue.FontNotEmbedded)]
    [InlineData("BT /F 9 Tf (A) Tj ET", "/Font << /F << /Type /Font /Subtype /Type0 /BaseFont /Unbekannt /Encoding /UniGB-UCS2-H /DescendantFonts [<< /Type /Font /Subtype /CIDFontType0 /BaseFont /Unbekannt >>] >> >>", "", ArchiveIssue.FontNotCheckable)]
    public void What_cannot_be_done_faithfully_is_refused_without_a_file(string content, string resources, string more, ArchiveIssue expected)
    {
        var document = new ArchiveDocument();
        document.Page(content, resources, more);
        var (findings, file) = document.Convert();
        Assert.Contains(expected, Issues(findings));
        Assert.Equal(ArchiveVerdict.OnlyAsPictures, ArchivePolicy.Decide(findings));
        Assert.Empty(file);
    }

    [Fact]
    public void A_dynamic_xfa_form_cannot_be_shown_at_all()
    {
        var document = new ArchiveDocument();
        document.Page("n");
        document.Catalog.Set("/AcroForm", ArchiveDocument.Value("<< /XFA (x) >>"));
        document.Catalog.Set("/NeedsRendering", new PdfRaw("true"));
        Assert.Equal(ArchiveVerdict.Impossible, ArchivePolicy.Decide(document.Convert().Findings));
    }

    /// <summary>The text layer of a scan is never drawn: its font needs no file (6.2.11.4.1).</summary>
    [Fact]
    public void Invisible_text_needs_no_font_file()
    {
        var document = new ArchiveDocument();
        document.Page("BT 3 Tr /F 9 Tf (Text) Tj ET", "/Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >>");
        var (findings, file) = document.Convert();
        Assert.Empty(findings);
        Read(file);
    }

    [Fact]
    public void Existing_metadata_are_taken_over_and_others_reported()
    {
        const string Rdf = "<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><rdf:Description rdf:about='' xmlns:dc='http://purl.org/dc/elements/1.1/' xmlns:eigen='http://example.com/eigen/' ";
        var document = new ArchiveDocument();
        document.Page("n");
        document.Catalog.Set("/Metadata", ArchiveDocument.Value(document.Add("<< /Type /Metadata /Subtype /XML >>", Rdf + "eigen:Akte='4711'><dc:title><rdf:Alt><rdf:li xml:lang='x-default'>Titel aus XMP</rdf:li></rdf:Alt></dc:title></rdf:Description></rdf:RDF></x:xmpmeta>")));
        var (findings, file) = document.Convert();
        Assert.Equal(new[] { ArchiveIssue.ExtraMetadata }, Issues(findings));
        var graph = Read(file);
        Assert.Contains("Titel aus XMP", Encoding.UTF8.GetString(graph.Stream(Catalog(graph)["/Metadata"])!.Stream!), StringComparison.Ordinal);
        Assert.DoesNotContain("4711", All(file), StringComparison.Ordinal);
    }

    [Fact]
    public void Pages_as_pictures_are_a_valid_file()
    {
        var archive = new PageImageArchive();
        archive.Add(new SizeD(100, 100), SamplePixels, 2, 2);
        archive.Add(new SizeD(1, 100_000), Enumerable.Repeat((byte)128, 16).ToArray(), 2, 2);
        var document = new ArchiveDocument();
        document.Page("n");
        document.Graph.Trailer.Set("/Info", ArchiveDocument.Dict("<< /Title (Titel) >>"));
        using var target = new MemoryStream();
        archive.Write(target, document.ToArray(), ArchiveDocument.Now, new byte[16], CancellationToken.None);

        var graph = Read(target.ToArray());
        var pictures = graph.Objects.Where(o => o.Value is PdfDict d && graph.Name(d["/Subtype"]) == "/Image").OrderBy(o => o.Number).ToList();
        Assert.Equal(new[] { "/DeviceRGB", "/DeviceGray" }, pictures.Select(p => graph.Name(((PdfDict)p.Value)["/ColorSpace"])));
        Assert.Equal(new byte[] { 0, 0, 0, 255, 255, 255, 30, 20, 10, 200, 200, 200 }, StreamCodec.Decode(graph, pictures[0]));
        Assert.Equal(new[] { 0.0, 0, 3, 14400 }, graph.Numbers(Page(graph, 1)["/MediaBox"], 4));
        Assert.Equal("Titel", PdfText.TextOf((PdfString)graph.Dict(graph.Trailer["/Info"])!["/Title"]!));

        var (width, height) = PageImageArchive.PixelsFor(new SizeD(595, 842));
        Assert.Equal((2479, 3508), (width, height));
        var large = PageImageArchive.PixelsFor(new SizeD(14400, 14400));
        Assert.InRange((long)large.Width * large.Height, PageImageArchive.MaxPixels * 99 / 100, PageImageArchive.MaxPixels * 101 / 100);
    }

    /// <summary>Whatever the bytes hold, the conversion ends with findings; the worker is there for the rest.</summary>
    [Fact]
    public void Damaged_files_never_cause_an_unexpected_error()
    {
        var document = new ArchiveDocument();
        var look = document.Add("<< /Subtype /Form /BBox [0 0 9 9] >>", "0 g 0 0 9 9 re f");
        document.Page("BT 3 Tr /F 9 Tf (Text) Tj [(a) 5 <41>] TJ ET 0 0 0 1 k /S cs 1 scn", "/Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> /ColorSpace << /S [/Separation /Rot /DeviceCMYK << /FunctionType 2 /Domain [0 1] /N 1 >>] >>", $"/Annots [<< /Subtype /Widget /FT /Tx /Rect [0 0 9 9] /AP << /N {look} >> >>]");
        document.Catalog.Set("/OCProperties", ArchiveDocument.Value("<< /OCGs [] /D << /Order [] >> >>"));
        var valid = document.ToArray();
        var random = new Random(20261229);
        for (var round = 0; round < 3000; round++)
        {
            var damaged = valid.ToArray();
            for (var i = random.Next(1, 6); i > 0; i--)
            {
                damaged[random.Next(damaged.Length)] = (byte)(random.Next(3) == 0 ? random.Next(256) : "0123456789/<>[]() RqQ"[random.Next(21)]);
            }

            var (findings, file) = ArchiveDocument.Convert(damaged);
            Assert.Equal(file.Length == 0, ArchivePolicy.Decide(findings) >= ArchiveVerdict.OnlyAsPictures);
            if (file.Length > 0)
            {
                Assert.Empty(ArchiveChecker.CheckFile(file, null, CancellationToken.None));
            }
        }
    }
}
