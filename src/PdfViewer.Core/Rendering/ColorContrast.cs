namespace PdfViewer.Core.Rendering;

/// <summary>
/// Contrast ratio of two opaque sRGB colors as defined by WCAG 2.x (relative luminance, (L1 + 0.05) / (L2 + 0.05)).
/// Used to check the design tokens (M7): text at least 4.5:1 (AA), icons and control borders at least 3:1.
/// </summary>
public static class ColorContrast
{
    /// <summary>WCAG AA for normal text.</summary>
    public const double TextMinimum = 4.5;

    /// <summary>WCAG AA for non-text elements (icons, borders of controls, focus rings).</summary>
    public const double NonTextMinimum = 3.0;

    /// <summary>Relative luminance (0 black … 1 white).</summary>
    public static double Luminance(byte r, byte g, byte b) =>
        (0.2126 * Linear(r)) + (0.7152 * Linear(g)) + (0.0722 * Linear(b));

    /// <summary>Contrast ratio between two colors, 1 … 21, independent of the order.</summary>
    public static double Ratio((byte R, byte G, byte B) a, (byte R, byte G, byte B) b)
    {
        var la = Luminance(a.R, a.G, a.B);
        var lb = Luminance(b.R, b.G, b.B);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>
    /// A color with alpha <paramref name="alpha"/> drawn over an opaque background (e.g. a translucent hover over a
    /// surface): the opaque result.
    /// </summary>
    public static (byte R, byte G, byte B) Over((byte A, byte R, byte G, byte B) top, (byte R, byte G, byte B) background)
    {
        var a = top.A / 255.0;
        return (Mix(top.R, background.R, a), Mix(top.G, background.G, a), Mix(top.B, background.B, a));
    }

    private static byte Mix(byte top, byte below, double alpha) => (byte)Math.Round((top * alpha) + (below * (1 - alpha)));

    private static double Linear(byte channel)
    {
        var c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}
