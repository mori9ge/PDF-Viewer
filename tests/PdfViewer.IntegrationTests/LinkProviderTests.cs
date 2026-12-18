using System.IO;
using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Links;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// J4.1/J4.8 with real PDFium on <see cref="LinkPdf"/> (= <c>samples/links.pdf</c>): the provider delivers exactly the
/// expected links (URI annotations on http, https, javascript:, file:, an internal link, a launch action, two URLs written
/// only in the text) at the right places, also on a rotated page with CropBox, and the policy lets exactly http and https
/// through. All PDFium handles are closed (the document count returns to where it was; the class runs alone because that
/// count is process-wide).
/// </summary>
[Collection(TimingTestGroup.Name)]
public class LinkProviderTests
{
    /// <summary>A rectangle in PDF user space of an A4 page without /Rotate and CropBox, in page coordinates.</summary>
    private static RectD UserToPage(double[] r) => RectD.FromLtrb(r[0], 842 - r[3], r[2], 842 - r[1]);

    private static void AssertRect(RectD expected, RectD actual)
    {
        Assert.Equal(expected.Left, actual.Left, 1);
        Assert.Equal(expected.Top, actual.Top, 1);
        Assert.Equal(expected.Right, actual.Right, 1);
        Assert.Equal(expected.Bottom, actual.Bottom, 1);
    }

    [Fact]
    public void Provider_returns_exactly_the_expected_links_of_page_1()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "links.pdf", null);

        var links = sources.GetPageLinks(new PageRef(s.Id, 0), CancellationToken.None);

        Assert.Equal(8, links.Count);
        var annotations = links.Where(l => l.Origin == PageLinkOrigin.Annotation).ToList();
        Assert.Equal(6, annotations.Count);
        Assert.Equal(
            new[] { (PageLinkKind.Uri, LinkPdf.HttpUri), (PageLinkKind.Uri, LinkPdf.HttpsUri), (PageLinkKind.Uri, LinkPdf.JavaScriptUri), (PageLinkKind.Uri, LinkPdf.FileUri), (PageLinkKind.Internal, (string?)null), (PageLinkKind.Unsupported, LinkPdf.LaunchFile) },
            annotations.Select(l => (l.Kind, l.Target)));
        for (var i = 0; i < annotations.Count; i++)
        {
            AssertRect(UserToPage(LinkPdf.Page1Rects[i]), Assert.Single(annotations[i].Rects));
        }

        Assert.Equal(new LinkDestination(1, 72, 600), annotations[4].Destination);

        var text = links.Where(l => l.Origin == PageLinkOrigin.Text).ToList();
        Assert.Equal(new[] { LinkPdf.TextUrl, LinkPdf.TextWwwUrl }, text.Select(l => l.Target));
        Assert.All(text, l => Assert.Equal(PageLinkKind.Uri, l.Kind));

        // The text URLs lie on their lines (baseline 620 and 590 in user space, 12 pt Helvetica).
        Assert.InRange(text[0].Bounds.Center.Y, 842 - 630, 842 - 615);
        Assert.InRange(text[1].Bounds.Center.Y, 842 - 600, 842 - 585);
    }

    [Fact]
    public void Policy_lets_exactly_http_and_https_through()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "links.pdf", null);
        var links = sources.GetPageLinks(new PageRef(s.Id, 0), CancellationToken.None);

        var allowed = links.Where(l => l.CanOpen && l.Kind == PageLinkKind.Uri).Select(l => l.Check!.Address).ToList();
        Assert.Equal(new[] { "http://example.com/http-link", "https://example.com/Secure?x=1&y=2", "https://example.org/text-link", "https://www.example.net/start" }, allowed);
        Assert.All(links.Where(l => l.Kind == PageLinkKind.Uri), l => Assert.Equal(l.Check!.IsAllowed, l.Check.Uri?.Scheme is "http" or "https"));

        var refused = links.Where(l => l.Kind == PageLinkKind.Uri && !l.CanOpen).Select(l => (l.Target, l.Check!.Rejection)).ToList();
        Assert.Equal(new[] { ((string?)LinkPdf.JavaScriptUri, LinkRejection.SchemeNotAllowed), (LinkPdf.FileUri, LinkRejection.SchemeNotAllowed) }, refused);
        Assert.False(links.Single(l => l.Kind == PageLinkKind.Unsupported).CanOpen);
        Assert.True(links.Single(l => l.Target == LinkPdf.TextWwwUrl).Check!.RequiresConfirmation);
    }

    [Fact]
    public void Rotated_page_with_crop_box_puts_the_link_on_its_words()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "links.pdf", null);
        var page = new PageRef(s.Id, 2);

        var link = Assert.Single(sources.GetPageLinks(page, CancellationToken.None));
        Assert.Equal(LinkPdf.RotatedUri, link.Target);

        // /Rotate 90, CropBox 20 20 575 822: user (x, y) -> page (y - 20, x - 20); the page is 802 x 555 points.
        Assert.Equal(new SizeD(802, 555), sources.GetPageSize(page));
        var r = LinkPdf.Page3Rect;
        AssertRect(RectD.FromLtrb(r[1] - 20, r[0] - 20, r[3] - 20, r[2] - 20), link.Bounds);

        // The words "Link auf der gedrehten Seite" (baseline y 705) lie inside the link.
        var text = sources.GetPageText(page, CancellationToken.None);
        var line = text.Lines.Single(l => text.GetText(l.Start, l.End).Contains("Link auf", StringComparison.Ordinal));
        Assert.True(link.Bounds.Inflate(1, 1).Contains(line.Bounds.Center), $"line {line.Bounds} in link {link.Bounds}");

        // Hit at every user rotation through the central transform (rotation does not change page coordinates).
        foreach (var rotation in new[] { 0, 90, 180, 270 })
        {
            var transform = new PageTransform(new RectD(0, 0, 802, 555), rotation, 1.5, new PointD(30, 40));
            Assert.Same(link, new PageLinks(new[] { link }).HitTest(transform, transform.ToView(link.Bounds.Center)));
        }
    }

    [Fact]
    public void Internal_destinations_resolve_to_page_coordinates()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "links.pdf", null);
        var first = new PageRef(s.Id, 0);
        var toPage2 = sources.GetPageLinks(first, CancellationToken.None).Single(l => l.Kind == PageLinkKind.Internal);
        var back = Assert.Single(sources.GetPageLinks(new PageRef(s.Id, 1), CancellationToken.None));

        Assert.Equal(new LinkJump(1, 72, 842 - 600), sources.ResolveDestination(first, toPage2.Destination!.Value, CancellationToken.None));
        Assert.Equal(new LinkJump(0, 0, 842 - 800), sources.ResolveDestination(first, back.Destination!.Value, CancellationToken.None));
        Assert.Equal(new LinkJump(1, null, null), sources.ResolveDestination(first, new LinkDestination(1, null, null), CancellationToken.None));
        Assert.Null(sources.ResolveDestination(first, new LinkDestination(9, 0, 0), CancellationToken.None));

        // Rotated page 3 (/Rotate 90, CropBox from 20/20): user y becomes the horizontal, user x the vertical position.
        Assert.Equal(new LinkJump(2, 700 - 20, 72 - 20), sources.ResolveDestination(first, new LinkDestination(2, 72, 700), CancellationToken.None));
    }

    [Fact]
    public void Pages_without_links_and_handles_are_closed()
    {
        var live = PdfiumDocument.LiveCount;
        using (var sources = new PdfiumSources())
        {
            var s = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Ohne Links", pages: 2)), "plain.pdf", null);
            Assert.Empty(sources.GetPageLinks(new PageRef(s.Id, 1), CancellationToken.None));
            for (var i = 0; i < 50; i++)
            {
                sources.GetPageLinks(new PageRef(s.Id, i % 2), CancellationToken.None); // no handle leak in a loop
            }
        }

        Assert.Equal(live, PdfiumDocument.LiveCount);
    }

    [Fact]
    public async Task Link_cache_over_pdfium_loads_lazily_keyed_by_source_page()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "links.pdf", null);
        using var cache = new PageLinkCache(sources);

        Assert.False(cache.TryGet(new PageRef(s.Id, 0), out _));
        var links = await cache.GetAsync(new PageRef(s.Id, 0, 90));
        Assert.Equal(8, links.Count);
        Assert.True(cache.TryGet(new PageRef(s.Id, 0, 180), out var same));
        Assert.Same(links, same);
        Assert.Equal(1, cache.LoadCount);
    }

    [SampleFact("links.pdf")]
    public void The_sample_file_matches_the_test_builder()
    {
        // samples/links.pdf comes from New-SamplePdfs.ps1, which writes the same bytes as LinkPdf.
        Assert.Equal(LinkPdf.Create(), File.ReadAllBytes(FormDisplayTests.FindSample("links.pdf")));
    }
}
