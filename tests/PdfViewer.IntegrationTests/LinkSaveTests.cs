using System.IO;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Links;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// J4.6: link annotations survive saving, assembling, reordering, rotating and exporting pages (real PDFium,
/// <see cref="LinkPdf"/>). A whole document is written from a working copy (every link stays, internal ones point to the
/// right pages after reordering); assembled files keep every URI link and the internal links to later pages.
/// </summary>
public class LinkSaveTests
{
    private static byte[] Save(PdfiumSources sources, IReadOnlyList<PageRef> pages, Func<PageRef, PageAnnotations?>? annotationsOf = null)
    {
        using var ms = new MemoryStream();
        new PdfiumAssembler(sources).Assemble(pages, new AssembleOptions(annotationsOf, null, _ => null), ms, null, CancellationToken.None);
        return ms.ToArray();
    }

    private static string[] UriTargets(PdfiumDocument doc, int page) =>
        doc.GetPageLinks(page, CancellationToken.None).Where(l => l.Kind == PageLinkKind.Uri).Select(l => l.Target!).ToArray();

    private static int[] InternalTargets(PdfiumDocument doc, int page) =>
        doc.GetPageLinks(page, CancellationToken.None).Where(l => l.Kind == PageLinkKind.Internal).Select(l => l.Destination!.Value.PageIndex).ToArray();

    private static readonly string[] Page1Uris =
    {
        LinkPdf.HttpUri, LinkPdf.HttpsUri, LinkPdf.JavaScriptUri, LinkPdf.FileUri, LinkPdf.TextUrl, LinkPdf.TextWwwUrl,
    };

    [Fact]
    public void Saving_the_whole_document_keeps_every_link()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "links.pdf", null);

        using var saved = PdfiumDocument.Open(Save(sources, sources.PagesOf(s.Id)));

        Assert.Equal(Page1Uris.Order(), UriTargets(saved, 0).Order());
        Assert.Equal(new[] { 1 }, InternalTargets(saved, 0));
        Assert.Equal(new[] { 0 }, InternalTargets(saved, 1));
        Assert.Equal(new[] { LinkPdf.RotatedUri }, UriTargets(saved, 2));
        Assert.Contains(saved.GetPageLinks(0, CancellationToken.None), l => l.Kind == PageLinkKind.Unsupported && l.Target == LinkPdf.LaunchFile);
    }

    [Fact]
    public void Reordered_and_rotated_pages_keep_their_links_and_internal_links_follow_their_target()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "links.pdf", null);
        var pages = new[] { new PageRef(s.Id, 1), new PageRef(s.Id, 2, 180), new PageRef(s.Id, 0, 90) };

        using var saved = PdfiumDocument.Open(Save(sources, pages));

        // Former page 1 is now first; its GoTo leads to former page 0, now third.
        Assert.Equal(new[] { 2 }, InternalTargets(saved, 0));
        Assert.Equal(new[] { 0 }, InternalTargets(saved, 2));
        Assert.Equal(Page1Uris.Order(), UriTargets(saved, 2).Order());
        Assert.Equal(new[] { LinkPdf.RotatedUri }, UriTargets(saved, 1));
        Assert.Equal(new[] { 0, 270, 90 }, Enumerable.Range(0, 3).Select(saved.GetPageRotation));

        // The http link of former page 0 lies on the same words: rotated by 90 degrees with the page.
        var http = saved.GetPageLinks(2, CancellationToken.None).Single(l => l.Target == LinkPdf.HttpUri);
        var before = new PageTransform(new RectD(0, 0, 595, 842), 90, 1, default).ToView(new RectD(72, 90, 228, 17));
        Assert.Equal(before.X, http.Bounds.X, 1);
        Assert.Equal(before.Y, http.Bounds.Y, 1);
        Assert.Equal(before.Width, http.Bounds.Width, 1);
        Assert.Equal(before.Height, http.Bounds.Height, 1);
    }

    [Fact]
    public void Exported_subsets_keep_uri_links_and_links_to_later_pages()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "links.pdf", null);

        using var forward = PdfiumDocument.Open(Save(sources, new[] { new PageRef(s.Id, 0), new PageRef(s.Id, 1) }));
        Assert.Equal(Page1Uris.Order(), UriTargets(forward, 0).Order());
        Assert.Equal(new[] { 1 }, InternalTargets(forward, 0)); // contents -> later page: kept

        using var single = PdfiumDocument.Open(Save(sources, new[] { new PageRef(s.Id, 2, 90) }));
        Assert.Equal(new[] { LinkPdf.RotatedUri }, UriTargets(single, 0));
    }

    [Fact]
    public void Assembled_files_with_two_sources_and_duplicates_keep_the_links_of_every_copy()
    {
        using var sources = new PdfiumSources();
        var a = sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "a.pdf", null);
        var b = sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "b.pdf", null);
        var pages = new[] { new PageRef(b.Id, 1), new PageRef(a.Id, 0), new PageRef(a.Id, 0, 90), new PageRef(a.Id, 1), new PageRef(b.Id, 0) };

        using var saved = PdfiumDocument.Open(Save(sources, pages));

        Assert.Equal(5, saved.PageCount);
        foreach (var page in new[] { 1, 2, 4 })
        {
            Assert.Equal(Page1Uris.Order(), UriTargets(saved, page).Order());
        }

        Assert.Equal(new[] { 3 }, InternalTargets(saved, 1)); // a's contents -> a's page 2 (position 3)
        Assert.Equal(new[] { 3 }, InternalTargets(saved, 2));
        Assert.Equal(new[] { 0 }, InternalTargets(saved, 4)); // b's contents -> b's page 2 (position 0)
    }

    [Fact]
    public void Links_stay_when_annotations_are_written_in_the_same_pass()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "links.pdf", null);
        var model = new PageListModel { AnnotationSource = sources };
        model.Reset(sources.PagesOf(s.Id));
        var ink = new InkAnnotation(AnnotationIds.Next(), AnnotationPalette.DefaultPen, 2, new[] { (IReadOnlyList<PointD>)new[] { new PointD(100, 400), new PointD(200, 450) } });
        Assert.True(model.AddAnnotations(new[] { (model[0], (Annotation)ink) }));
        var store = model.Annotations;

        // Whole document (working copy) and a subset (import): the ink is written, the links stay.
        foreach (var pages in new[] { model.Pages, (IReadOnlyList<PageRef>)new[] { model[0] } })
        {
            using var saved = PdfiumDocument.Open(Save(sources, pages, p => model.GetManagedAnnotations(store, p)));
            Assert.Equal(Page1Uris.Order(), UriTargets(saved, 0).Order());
            Assert.Single(saved.GetImportedAnnotations(0).Items.OfType<InkAnnotation>());
        }
    }

    [Fact]
    public void Saving_twice_does_not_duplicate_links()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "links.pdf", null);
        var once = Save(sources, sources.PagesOf(s.Id));
        var t = sources.Add(PdfiumDocument.Open(once), "saved.pdf", null);

        using var twice = PdfiumDocument.Open(Save(sources, sources.PagesOf(t.Id)));

        Assert.Equal(8, twice.GetPageLinks(0, CancellationToken.None).Count);
        Assert.Single(twice.GetPageLinks(1, CancellationToken.None));
        Assert.Single(twice.GetPageLinks(2, CancellationToken.None));
    }

    [Fact]
    public void Only_complete_single_sources_without_form_use_the_working_copy()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "links.pdf", null);
        var t = sources.Add(PdfiumDocument.Open(LinkPdf.Create()), "other.pdf", null);
        var form = sources.Add(PdfiumDocument.Open(FormPdf.CreateForm()), "form.pdf", null);
        var assembler = new PdfiumAssembler(sources);

        Assert.Equal(s.Id, assembler.WholeSourceWithoutForm(new[] { new PageRef(s.Id, 2, 90), new PageRef(s.Id, 0), new PageRef(s.Id, 1, 270) }));
        Assert.Null(assembler.WholeSourceWithoutForm(new[] { new PageRef(s.Id, 0), new PageRef(s.Id, 1) })); // page deleted
        Assert.Null(assembler.WholeSourceWithoutForm(new[] { new PageRef(s.Id, 0), new PageRef(s.Id, 0), new PageRef(s.Id, 1) })); // duplicate
        Assert.Null(assembler.WholeSourceWithoutForm(new[] { new PageRef(s.Id, 0), new PageRef(s.Id, 1), new PageRef(s.Id, 2), new PageRef(t.Id, 0) })); // inserted
        Assert.Null(assembler.WholeSourceWithoutForm(sources.PagesOf(form.Id))); // forms: decision 43
    }
}
