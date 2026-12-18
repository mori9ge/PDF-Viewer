using System.IO;
using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Layout;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Rotation end to end (E2): the central <see cref="PageTransform"/> agrees with what PDFium renders for a rotated page
/// (also with a CropBox that does not start at 0,0), and saving writes own /Rotate + user rotation, keeping the size.
/// </summary>
public class RotationTests
{
    /// <summary>A page with its own /Rotate and a CropBox offset (40, 60) inside a 600 x 800 MediaBox.</summary>
    private static byte[] CreateCroppedPdf(int ownRotation)
    {
        using var builder = new PdfiumPdfBuilder();
        var page = builder.AddPage(600, 800);
        builder.AddText(page, "Kopfzeile der beschnittenen Seite", 20, 80, 700);
        for (var i = 0; i < 6; i++)
        {
            builder.AddText(page, $"Zeile {i + 1} im sichtbaren Bereich", 11, 80, 650 - (i * 18));
        }

        builder.AddText(page, "unsichtbar ausserhalb", 11, 5, 20); // outside the CropBox
        builder.SetCropBox(page, 40, 60, 560, 760);
        builder.SetRotation(page, ownRotation);
        return builder.ToArray();
    }

    [Theory]
    [InlineData(0, 90)]
    [InlineData(0, 180)]
    [InlineData(0, 270)]
    [InlineData(90, 90)]
    [InlineData(270, 180)]
    public void Page_transform_matches_pdfium_for_rotated_cropped_pages(int ownRotation, int userRotation)
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(CreateCroppedPdf(ownRotation)), "crop.pdf", null);
        var upright = new PageRef(s.Id, 0);
        var rotated = upright.Rotated(userRotation);
        var size = sources.GetPageSize(upright);
        Assert.Equal(rotated.Apply(size), sources.GetPageSize(rotated));

        // Text in page coordinates (rotation 0) mapped by the central transform must land where PDFium puts the text
        // of the page rendered with the user rotation.
        var text0 = sources.GetPageText(upright, CancellationToken.None);
        var textR = sources.GetPageText(rotated, CancellationToken.None);
        Assert.Equal(text0.Text, textR.Text);
        Assert.DoesNotContain("unsichtbar", text0.Text, StringComparison.Ordinal);
        var transform = new PageTransform(new RectD(0, 0, size.Width, size.Height), userRotation, 1, default);
        for (var i = 0; i < text0.Lines.Count; i++)
        {
            var mapped = transform.ToView(text0.Lines[i].Bounds);
            var line = textR.Lines.MinBy(l => l.Bounds.DistanceTo(mapped.Center))!;
            Assert.Equal(mapped.Left, line.Bounds.Left, 0.5);
            Assert.Equal(mapped.Top, line.Bounds.Top, 0.5);
            Assert.Equal(mapped.Width, line.Bounds.Width, 0.5);
            Assert.Equal(mapped.Height, line.Bounds.Height, 0.5);
            var back = transform.ToPage(mapped);
            Assert.Equal(text0.Lines[i].Bounds.Left, back.Left, 6);
            Assert.Equal(text0.Lines[i].Bounds.Top, back.Top, 6);
        }

        // Rendering agrees: the heading has ink at the mapped place in the rotated rendering.
        var displaySize = sources.GetPageSize(rotated);
        using var pixels = sources.RenderTile(rotated, new RectD(0, 0, displaySize.Width, displaySize.Height), (int)displaySize.Width, (int)displaySize.Height, CancellationToken.None);
        Assert.True(MeanBrightness(pixels, transform.ToView(text0.Lines[0].Bounds)) < 245, "the heading must be drawn where the transform maps it");
    }

    [Theory]
    [InlineData(0, 90)]
    [InlineData(90, 90)]
    [InlineData(90, 270)]
    [InlineData(270, 180)]
    public void Saved_rotation_is_own_plus_user_rotation_and_size_matches(int ownRotation, int userRotation)
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(CreateCroppedPdf(ownRotation)), "crop.pdf", null);
        var model = new PageListModel();
        model.Reset(sources.PagesOf(s.Id));
        model.Rotate(new[] { 0 }, userRotation);
        var shownSize = sources.GetPageSize(model[0]);
        var shownText = sources.GetPageText(model[0], CancellationToken.None);

        using var ms = new MemoryStream();
        new PdfiumAssembler(sources).Assemble(model.Pages, ms, null, CancellationToken.None);
        using var saved = PdfiumDocument.Open(ms.ToArray());

        Assert.Equal((ownRotation + userRotation) % 360, saved.GetPageRotation(0));
        Assert.Equal(shownSize.Width, saved.GetPageSize(0).Width, 0.01);
        Assert.Equal(shownSize.Height, saved.GetPageSize(0).Height, 0.01);

        // The saved page at rotation 0 is what was shown: the same lines in reading order at the same places (vector
        // and text kept). PDFium's raw character order may differ with another /Rotate, the reading order does not.
        var savedText = saved.GetPageText(0, CancellationToken.None);
        Assert.Equal(LineTexts(shownText), LineTexts(savedText));
        Assert.Equal(shownText.Orientation, savedText.Orientation);
        for (var i = 0; i < shownText.Lines.Count; i++)
        {
            Assert.Equal(shownText.Lines[i].Bounds.Left, savedText.Lines[i].Bounds.Left, 0.5);
            Assert.Equal(shownText.Lines[i].Bounds.Top, savedText.Lines[i].Bounds.Top, 0.5);
        }
    }

    [Fact]
    public void Four_right_rotations_save_the_original_rotation()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(CreateCroppedPdf(90)), "crop.pdf", null);
        var model = new PageListModel();
        model.Reset(sources.PagesOf(s.Id));
        for (var i = 0; i < 4; i++)
        {
            model.RotateAll(90);
        }

        using var ms = new MemoryStream();
        new PdfiumAssembler(sources).Assemble(model.Pages, ms, null, CancellationToken.None);
        using var saved = PdfiumDocument.Open(ms.ToArray());
        Assert.Equal(90, saved.GetPageRotation(0));
    }

    private static string[] LineTexts(Core.Text.PageText text) => text.Lines.Select(l => text.GetText(l.Start, l.End)).ToArray();

    private static double MeanBrightness(Core.Rendering.PixelBuffer buffer, RectD r)
    {
        long sum = 0;
        var count = 0;
        for (var y = Math.Max(0, (int)r.Top); y < (int)r.Bottom && y < buffer.Height; y++)
        {
            for (var x = Math.Max(0, (int)r.Left); x < (int)r.Right && x < buffer.Width; x++)
            {
                var i = (y * buffer.Stride) + (x * 4);
                sum += (buffer.Pixels[i] + buffer.Pixels[i + 1] + buffer.Pixels[i + 2]) / 3;
                count++;
            }
        }

        return count == 0 ? 255 : (double)sum / count;
    }
}
