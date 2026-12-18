using PdfViewer.Core;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

public class TextClassifierTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 0)]
    [InlineData(357, 0)]
    [InlineData(90, 1)]
    [InlineData(92.5, 1)]
    [InlineData(180, 2)]
    [InlineData(270, 3)]
    [InlineData(40, 4 + 0)]
    [InlineData(45, 4 + 1)]
    [InlineData(315, 4 + 0)]
    [InlineData(135, 4 + 2)]
    public void Angles_map_to_orientation_buckets(double angle, int bucket) =>
        Assert.Equal(bucket, TextClassifier.BucketOf(angle, 5));

    [Fact]
    public void Body_rotated_decorative_and_duplicates_are_classified()
    {
        var page = new SyntheticPageBuilder()
            .Line("first body line of text", 50, 50)
            .Line("second body line here", 50, 66)
            .Diagonal("WATERMARK", 100, 300, fontSize: 90)
            .Vertical("margin note", 580, 100, reading: 270)
            .Line("bold", 50, 82)
            .Line("bold", 50.3, 82) // pseudo-bold: drawn twice
            .Build();

        string Of(CharClassification c) => new(Enumerable.Range(0, page.Length).Where(i => page.Classes[i] == c && page.Boxes[i].HasBox).Select(i => page.Text[i]).ToArray());

        Assert.Equal("WATERMARK", Of(CharClassification.Decorative));
        Assert.Equal("margin note", Of(CharClassification.Rotated));
        Assert.Equal("bold", Of(CharClassification.Duplicate));
        Assert.Equal("first body line of textsecond body line herebold", Of(CharClassification.Body));
    }

    [Fact]
    public void Large_axis_aligned_watermark_is_decorative_but_a_heading_is_not()
    {
        var page = new SyntheticPageBuilder()
            .Line("Heading", 50, 20, fontSize: 24)
            .Line("body text line one", 50, 60)
            .Line("body text line two", 50, 76)
            .Line("ENTWURF", 50, 300, fontSize: 80)
            .Build();

        Assert.All(Indices(page, "Heading"), i => Assert.Equal(CharClassification.Body, page.Classes[i]));
        Assert.All(Indices(page, "ENTWURF"), i => Assert.Equal(CharClassification.Decorative, page.Classes[i]));
    }

    [Fact]
    public void Without_metrics_large_boxes_are_still_decorative()
    {
        // Synthetic data without angle/font size: the box height decides.
        var boxes = new List<CharBox>();
        var chars = new List<char>();
        for (var i = 0; i < 20; i++)
        {
            chars.Add('a');
            boxes.Add(CharBox.FromRect(new RectD(50 + (i * 6), 50, 6, 12)));
        }

        chars.Add('X');
        boxes.Add(CharBox.FromRect(new RectD(60, 20, 60, 80)));
        var text = new PageText(0, new string(chars.ToArray()), boxes.ToArray());

        Assert.Equal(CharClassification.Decorative, text.Classes[^1]);
        Assert.Equal(CharClassification.Body, text.Classes[0]);
    }

    [Fact]
    public void Too_few_characters_produce_no_decorative_class()
    {
        var page = new SyntheticPageBuilder().Line("Hi", 50, 50).Line("BIG", 50, 200, fontSize: 100).Build();

        Assert.DoesNotContain(CharClassification.Decorative, page.Classes);
    }

    private static IEnumerable<int> Indices(PageText page, string word)
    {
        var start = page.Text.IndexOf(word, StringComparison.Ordinal);
        return Enumerable.Range(start, word.Length);
    }
}
