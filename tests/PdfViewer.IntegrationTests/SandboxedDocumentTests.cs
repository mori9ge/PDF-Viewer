using System.IO;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Links;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Sandbox;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// The sandboxed way of reading a file (decision 167) gives exactly what PDFium gives in this process: same page sizes, pixels,
/// characters with positions, links, outline, form fields and annotations, for every generated sample.
/// </summary>
[Collection(SandboxTestGroup.Name)]
public sealed class SandboxedDocumentTests
{
    [RequiresTheory(TestRequirement.Sandbox)]
    [SampleData("sample-500.pdf")]
    [SampleData("rotated.pdf")]
    [SampleData("watermark.pdf")]
    [SampleData("watermark-scan.pdf")]
    [SampleData("section-scan.pdf")]
    [SampleData("notext.pdf")]
    [SampleData("columns.pdf")]
    [SampleData("links.pdf")]
    [SampleData("toc.pdf")]
    [SampleData("form.pdf")]
    [SampleData("form-two-pages.pdf")]
    [SampleData("form-registration.pdf")]
    public void Everything_read_in_the_sandbox_equals_the_former_way(string name)
    {
        var path = SearchSamples.TryFind(name)!;
        using var direct = PdfiumDocument.Open(path);
        using var sandboxed = SandboxedDocument.Open(path);
        Assert.Equal(direct.PageCount, sandboxed.PageCount);
        Assert.Equal(direct.FormKind, sandboxed.FormKind);
        Assert.Equal(direct.HasForm, sandboxed.HasForm);
        Assert.Equal(direct.IsEncrypted, sandboxed.IsEncrypted);
        Assert.Equal(direct.HasOwnerRights, sandboxed.HasOwnerRights);
        AssertOutline(direct.ReadOutline(1, CancellationToken.None), sandboxed.ReadOutline(1, CancellationToken.None));
        AssertForms(direct.ReadFormModel(1, CancellationToken.None), sandboxed.ReadFormModel(1, CancellationToken.None));
        for (var page = 0; page < direct.PageCount; page += Math.Max(1, direct.PageCount / 8))
        {
            Assert.Equal(direct.GetPageSize(page), sandboxed.GetPageSize(page));
            AssertText(Text(direct, page), Text(sandboxed, page));
            AssertLinks(direct.GetPageLinks(page, CancellationToken.None), sandboxed.GetPageLinks(page, CancellationToken.None), direct, sandboxed);
            foreach (var rotation in new[] { 0, 90 })
            {
                AssertTile(direct, sandboxed, page, rotation, null);
                AssertTile(direct, sandboxed, page, rotation, new FormRenderState(1, FormFieldValueStore.Empty, HighlightFields: true));
            }
        }
    }

    private static RawPageText Text(ISourceDocument document, int page) => document.GetRawPageText(page, 0, keepPageOpen: true, WorkPriority.Normal, CancellationToken.None);

    /// <summary>A tile in the middle of the page (with the margin PDFium needs) and the whole page small.</summary>
    internal static void AssertTile(ISourceDocument expected, ISourceDocument actual, int page, int rotation, FormRenderState? forms)
    {
        var size = expected.GetPageSize(page, rotation);
        foreach (var (rect, width, height) in new[]
        {
            (new RectD(size.Width / 3, size.Height / 3, 192, 192), 256, 256),
            (new RectD(0, 0, size.Width, size.Height), 200, Math.Max(1, (int)(200 * size.Height / size.Width))),
        })
        {
            using var a = expected.RenderTile(page, rotation, rect, width, height, forms, TileRenderMode.Display, WorkPriority.Visible, CancellationToken.None);
            using var b = actual.RenderTile(page, rotation, rect, width, height, forms, TileRenderMode.Display, WorkPriority.Visible, CancellationToken.None);
            Assert.Equal(Pixels(a), Pixels(b));
        }
    }

    internal static byte[] Pixels(PixelBuffer buffer)
    {
        var result = new byte[buffer.Width * 4 * buffer.Height];
        for (var y = 0; y < buffer.Height; y++)
        {
            Buffer.BlockCopy(buffer.Pixels, y * buffer.Stride, result, y * buffer.Width * 4, buffer.Width * 4);
        }

        return result;
    }

    private static void AssertText(RawPageText expected, RawPageText actual)
    {
        Assert.Equal(expected.Text, actual.Text);
        Assert.Equal(expected.Boxes, actual.Boxes);
        Assert.Equal(expected.Metrics, actual.Metrics);
        Assert.Equal(expected.IsScanWithTextLayer, actual.IsScanWithTextLayer);
    }

    private static void AssertLinks(IReadOnlyList<PageLink> expected, IReadOnlyList<PageLink> actual, PdfiumDocument direct, SandboxedDocument sandboxed)
    {
        Assert.Equal(expected.Count, actual.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Equal((expected[i].Kind, expected[i].Target, expected[i].Destination, expected[i].Origin), (actual[i].Kind, actual[i].Target, actual[i].Destination, actual[i].Origin));
            Assert.Equal(expected[i].Rects, actual[i].Rects);
            if (expected[i].Destination is { } destination)
            {
                Assert.Equal(direct.ResolveDestination(destination, CancellationToken.None), sandboxed.ResolveDestination(destination, CancellationToken.None));
            }
        }
    }

    private static void AssertOutline(DocumentOutline expected, DocumentOutline actual)
    {
        Assert.Equal((expected.Count, expected.Truncated), (actual.Count, actual.Truncated));
        static IEnumerable<(string, LinkDestination?, int)> Flat(IEnumerable<OutlineEntry> entries) =>
            entries.SelectMany(e => Flat(e.Children).Prepend((e.Title, e.Destination, e.Level)));
        Assert.Equal(Flat(expected.Roots), Flat(actual.Roots));
    }

    private static void AssertForms(FormModel expected, FormModel actual)
    {
        Assert.Equal(expected.Kind, actual.Kind);
        Assert.Equal(expected.Fields.Count, actual.Fields.Count);
        foreach (var (a, b) in expected.Fields.Zip(actual.Fields))
        {
            Assert.Equal((a.Name, a.Type, a.Flags, a.FileValue, a.DefaultValue), (b.Name, b.Type, b.Flags, b.FileValue, b.DefaultValue));
            Assert.Equal((a.MaxLength, a.FontSize, a.TextColor, a.Alignment, a.HasJavaScript), (b.MaxLength, b.FontSize, b.TextColor, b.Alignment, b.HasJavaScript));
            Assert.Equal(a.Options, b.Options);
            Assert.Equal(a.Widgets, b.Widgets);
        }
    }
}
