using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>Several source documents addressed by <see cref="PageRef"/>, including user rotation.</summary>
public class PdfiumSourcesTests
{
    internal static byte[] CreateTextPdf(string label, int pages = 2, double width = 595, double height = 842)
    {
        using var builder = new PdfiumPdfBuilder();
        for (var p = 0; p < pages; p++)
        {
            var page = builder.AddPage(width, height);
            builder.AddText(page, $"{label} Seite {p + 1}", 24, 50, height - 80);
            for (var i = 0; i < 10; i++)
            {
                builder.AddText(page, $"{label} Zeile {i + 1} auf Seite {p + 1}", 11, 50, height - 130 - (i * 16));
            }
        }

        return builder.ToArray();
    }

    [Fact]
    public void Pages_of_several_sources_are_resolved_by_source_id()
    {
        using var sources = new PdfiumSources();
        var a = sources.Add(PdfiumDocument.Open(CreateTextPdf("Alpha")), "a.pdf", null);
        var b = sources.Add(PdfiumDocument.Open(CreateTextPdf("Beta", pages: 3, width: 842, height: 595)), "b.pdf", null);

        Assert.NotEqual(a.Id, b.Id);
        Assert.Equal(3, sources.PagesOf(b.Id).Count);
        Assert.Equal(new SizeD(842, 595), sources.GetPageSize(new PageRef(b.Id, 2)));
        var text = sources.GetPageText(new PageRef(b.Id, 1), CancellationToken.None);
        Assert.StartsWith("Beta Seite 2", text.GetText(text.Lines[0].Start, text.Lines[0].End), StringComparison.Ordinal);
        Assert.StartsWith("Alpha Seite 1", sources.GetPageText(new PageRef(a.Id, 0), CancellationToken.None).Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Rotated_pages_have_rotated_size_text_and_rendering(int rotation)
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(CreateTextPdf("Gamma", pages: 1)), "g.pdf", null);
        var upright = new PageRef(s.Id, 0);
        var rotated = upright.Rotated(rotation);
        var size = sources.GetPageSize(upright);
        var rotatedSize = sources.GetPageSize(rotated);
        Assert.Equal(upright.Apply(size), size);
        Assert.Equal(rotated.Apply(size), rotatedSize);

        var text0 = sources.GetPageText(upright, CancellationToken.None);
        var textR = sources.GetPageText(rotated, CancellationToken.None);
        Assert.Equal((TextOrientation)rotation, textR.Orientation);
        Assert.Equal(text0.GetText(0, text0.Length), textR.GetText(0, textR.Length));

        // The first line's box maps exactly like the page is rotated (clockwise).
        var expected = RotateRect(text0.Lines[0].Bounds, size, rotation);
        var actual = textR.Lines[0].Bounds;
        Assert.Equal(expected.Left, actual.Left, 0.5);
        Assert.Equal(expected.Top, actual.Top, 0.5);
        Assert.Equal(expected.Width, actual.Width, 0.5);
        Assert.Equal(expected.Height, actual.Height, 0.5);

        // Rendering agrees with the text layer: the heading area has the same ink as on the upright page, an empty
        // area stays white.
        using var uprightPixels = sources.RenderTile(upright, new RectD(0, 0, size.Width, size.Height), (int)size.Width, (int)size.Height, CancellationToken.None);
        using var pixels = sources.RenderTile(rotated, new RectD(0, 0, rotatedSize.Width, rotatedSize.Height), (int)rotatedSize.Width, (int)rotatedSize.Height, CancellationToken.None);
        var uprightInk = MeanBrightness(uprightPixels, text0.Lines[0].Bounds);
        Assert.True(uprightInk < 245, $"heading area should contain glyphs (mean {uprightInk:F1})");
        Assert.Equal(uprightInk, MeanBrightness(pixels, actual), 4.0);
        Assert.True(MeanBrightness(pixels, RotateRect(new RectD(300, 600, 200, 150), size, rotation)) > 254, "empty area should be white");
    }

    [Fact]
    public void Removed_source_throws_object_disposed()
    {
        var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(CreateTextPdf("Delta", pages: 1)), "d.pdf", null);
        sources.Remove(s.Id);

        Assert.Throws<ObjectDisposedException>(() => sources.GetPageText(new PageRef(s.Id, 0), CancellationToken.None));
        sources.Dispose();
    }

    /// <summary>Clockwise rotation of a display rectangle on a page of size <paramref name="size"/> (upright).</summary>
    private static RectD RotateRect(RectD r, SizeD size, int rotation) => rotation switch
    {
        90 => new RectD(size.Height - r.Bottom, r.Left, r.Height, r.Width),
        180 => new RectD(size.Width - r.Right, size.Height - r.Bottom, r.Width, r.Height),
        270 => new RectD(r.Top, size.Width - r.Right, r.Height, r.Width),
        _ => r,
    };

    private static double MeanBrightness(Core.Rendering.PixelBuffer buffer, RectD r)
    {
        long sum = 0;
        var count = 0;
        for (var y = (int)r.Top; y < (int)r.Bottom && y < buffer.Height; y++)
        {
            for (var x = (int)r.Left; x < (int)r.Right && x < buffer.Width; x++)
            {
                var i = (y * buffer.Stride) + (x * 4);
                sum += (buffer.Pixels[i] + buffer.Pixels[i + 1] + buffer.Pixels[i + 2]) / 3;
                count++;
            }
        }

        return count == 0 ? 255 : (double)sum / count;
    }
}
