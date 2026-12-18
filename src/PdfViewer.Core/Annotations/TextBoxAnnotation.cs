using PdfViewer.Core.Layout;
using PdfViewer.Core.Text;

namespace PdfViewer.Core.Annotations;

/// <summary>
/// A text box (PDF /Subtype /FreeText): text in a rectangle, wrapped by <see cref="TextBoxLayout"/>, transparent and
/// without border. Page coordinates like every annotation.
/// <para>
/// The text may have character formats (<see cref="Styles"/>: size, bold, italic, color per passage). Without them the
/// whole text has the box's base style (<see cref="Color"/>, <see cref="FontSize"/>, <see cref="Font"/>); with them the
/// base style is the style of the first character. Alignment and rotation belong to the whole box.
/// </para>
/// </summary>
/// <param name="Color">Text color (of the first character).</param>
/// <param name="Rect">The box in page coordinates.</param>
/// <param name="Text">Plain text, paragraphs separated by "\n".</param>
/// <param name="FontSize">Points (6..96), of the first character.</param>
/// <param name="Rotation">
/// Clockwise rotation of the text relative to page coordinates (0, 90, 180, 270). A box drawn on a page the user has
/// rotated gets the opposite rotation, so its text is upright on screen; it turns with the page afterwards.
/// </param>
public sealed record TextBoxAnnotation(long Id, AnnotationColor Color, RectD Rect, string Text, double FontSize, TextBoxFont Font = TextBoxFont.Helvetica, TextBoxAlignment Alignment = TextBoxAlignment.Left, int Rotation = 0)
    : Annotation(Id, Color)
{
    public const double MinFontSize = 6;
    public const double MaxFontSize = 96;
    public const double DefaultFontSize = 12;

    // Layout cache outside the record fields, so equality and with-expressions are not affected.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBoxAnnotation, TextBoxLayout> Layouts = new();

    /// <summary>
    /// Character formats of <see cref="Text"/>, or null if the whole text has the base style. Ignored if its text differs
    /// from <see cref="Text"/> (e.g. after <see cref="WithText"/>).
    /// </summary>
    public StyledText? Styles { get; init; }

    /// <summary>The base style: that of the first character.</summary>
    public TextStyle BaseStyle => new(FontSize, Font, Color);

    /// <summary>The text with its character formats.</summary>
    public StyledText Content => Styles is { } s && string.Equals(s.Text, Text, StringComparison.Ordinal) ? s : StyledText.Plain(Text, BaseStyle);

    /// <summary>The text has more than one style.</summary>
    public bool HasMixedStyles => !Content.IsUniform;

    public override RectD Bounds => Rect;

    /// <summary>Size of the text frame: the box in the orientation of its text.</summary>
    public SizeD FrameSize => Rotation is 90 or 270 ? new SizeD(Rect.Height, Rect.Width) : new SizeD(Rect.Width, Rect.Height);

    /// <summary>Frame coordinates (see <see cref="TextBoxLayout"/>) to page coordinates: <c>ToView</c> maps frame to page, <c>ToPage</c> back.</summary>
    public PageTransform Frame => FrameOf(Rect, Rotation);

    /// <summary>The layout of the text (computed once per instance; instances are immutable).</summary>
    public TextBoxLayout Layout => Layouts.GetValue(this, b => TextBoxLayout.Create(b.Content, b.FrameSize.Width, b.Alignment));

    public bool IsBold => StandardFontMetrics.IsBold(Font);

    public bool IsItalic => StandardFontMetrics.IsItalic(Font);

    /// <summary>The frame transform of a box rectangle with a text rotation.</summary>
    public static PageTransform FrameOf(RectD rect, int rotation)
    {
        var frame = rotation is 90 or 270 ? new SizeD(rect.Height, rect.Width) : new SizeD(rect.Width, rect.Height);
        return new PageTransform(new RectD(0, 0, frame.Width, frame.Height), rotation, 1, new PointD(rect.Left, rect.Top));
    }

    public static double ClampFontSize(double size) => double.IsFinite(size) ? Math.Clamp(Math.Round(size * 2) / 2, MinFontSize, MaxFontSize) : DefaultFontSize;

    public override bool HitTest(PointD point, double tolerance) => Rect.Inflate(tolerance, tolerance).Contains(point);

    /// <summary>The whole text in another color.</summary>
    public override Annotation WithColor(AnnotationColor color) => WithStyle(s => s with { Color = color });

    /// <summary>Plain text in the base style (character formats are dropped).</summary>
    public TextBoxAnnotation WithText(string text) => this with { Text = text, Styles = null };

    /// <summary>Text with character formats; the base style becomes that of the first character.</summary>
    public TextBoxAnnotation WithContent(StyledText content)
    {
        var first = content.FirstStyle;
        return this with
        {
            Text = content.Text,
            Styles = content.IsUniform ? null : content,
            Color = first.Color,
            FontSize = ClampFontSize(first.FontSize),
            Font = first.Font,
        };
    }

    public TextBoxAnnotation WithRect(RectD rect) => this with { Rect = rect };

    /// <summary>Changes the style of the whole text (every passage).</summary>
    public TextBoxAnnotation WithStyle(Func<TextStyle, TextStyle> change) => WithContent(Content.MapStyles(change));

    /// <summary>Size and font for the whole text, and the alignment.</summary>
    public TextBoxAnnotation WithFormat(double fontSize, TextBoxFont font, TextBoxAlignment alignment) =>
        WithStyle(s => s with { FontSize = ClampFontSize(fontSize), Font = font }) with { Alignment = alignment };
}
