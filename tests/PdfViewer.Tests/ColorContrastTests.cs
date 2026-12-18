using PdfViewer.Core.Rendering;

namespace PdfViewer.Tests;

/// <summary>M7: the WCAG contrast ratio used to check the design tokens.</summary>
public class ColorContrastTests
{
    [Fact]
    public void Black_on_white_is_21_and_equal_colors_are_1()
    {
        Assert.Equal(21, ColorContrast.Ratio((0, 0, 0), (255, 255, 255)), 3);
        Assert.Equal(21, ColorContrast.Ratio((255, 255, 255), (0, 0, 0)), 3); // order does not matter
        Assert.Equal(1, ColorContrast.Ratio((0x80, 0x40, 0x20), (0x80, 0x40, 0x20)), 6);
    }

    [Theory]
    [InlineData(0x76, 4.54)] // #767676: the lightest gray that passes AA on white
    [InlineData(0x77, 4.48)] // #777777 fails
    [InlineData(0x94, 3.03)] // #949494: just above the non-text minimum on white
    public void Known_grays_on_white(byte gray, double expected)
    {
        Assert.Equal(expected, ColorContrast.Ratio((gray, gray, gray), (255, 255, 255)), 2);
    }

    [Fact]
    public void Translucent_color_is_blended_over_the_background()
    {
        Assert.Equal((127, 127, 127), ColorContrast.Over((128, 0, 0, 0), (255, 255, 255))); // 255 × (1 − 128/255)
        Assert.Equal((10, 20, 30), ColorContrast.Over((255, 10, 20, 30), (255, 255, 255)));
        Assert.Equal((255, 255, 255), ColorContrast.Over((0, 10, 20, 30), (255, 255, 255)));
    }
}
