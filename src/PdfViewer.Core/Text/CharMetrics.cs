namespace PdfViewer.Core.Text;

/// <summary>
/// Per-character attributes besides the box, as delivered by the text provider.
/// </summary>
/// <param name="Angle">
/// Direction of the baseline in display orientation, in degrees [0, 360), clockwise (Y grows downwards):
/// 0 = left to right, 90 = top to bottom, 270 = bottom to top. <see cref="float.NaN"/> when unknown.
/// The app derives it from <c>FPDFText_GetCharAngle</c> plus the page rotation.
/// </param>
/// <param name="FontSize">Font size in points (<c>FPDFText_GetFontSize</c>); 0 when unknown.</param>
/// <param name="IsGenerated">The character was inserted by PDFium (space or line break), it is not drawn on the page.</param>
public readonly record struct CharMetrics(float Angle, float FontSize, bool IsGenerated)
{
    /// <summary>No information available (e.g. synthetic test data).</summary>
    public static CharMetrics Unknown => new(float.NaN, 0, false);

    /// <summary>A generated character without geometry.</summary>
    public static CharMetrics Generated => new(float.NaN, 0, true);

    public bool HasAngle => !float.IsNaN(Angle);

    public bool HasFontSize => FontSize > 0;

    /// <summary>Normalizes an angle in degrees to [0, 360).</summary>
    public static float NormalizeAngle(double degrees)
    {
        var a = degrees % 360;
        if (a < 0)
        {
            a += 360;
        }

        return a >= 360 ? 0 : (float)a;
    }
}
