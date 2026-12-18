using PdfViewer.Core.Annotations;

namespace PdfViewer.Core.Text;

/// <summary>Path operations of glyph outlines and text box paths.</summary>
public enum PathVerb : byte
{
    MoveTo,
    LineTo,

    /// <summary>Cubic Bézier with two control points and the end point.</summary>
    CubicTo,
    Close,
}

/// <summary>One path operation; unused points are default.</summary>
public readonly record struct PathCommand(PathVerb Verb, PointD P1, PointD P2 = default, PointD P3 = default);

/// <summary>Outline of one glyph in em units (1 = font size), origin on the baseline, y up (PDF glyph space).</summary>
public sealed class GlyphOutline
{
    public GlyphOutline(IReadOnlyList<PathCommand> commands) => Commands = commands;

    public IReadOnlyList<PathCommand> Commands { get; }
}

/// <summary>
/// Glyph outlines of the four Helvetica variants for the supported characters (<see cref="StandardFontMetrics"/>). Read
/// once from PDFium's standard fonts (no font embedding, no extra dependency) and shared by the display and the
/// appearance streams, so both draw exactly the same shapes. Immutable.
/// </summary>
public sealed class GlyphOutlineSet
{
    private readonly IReadOnlyDictionary<(TextBoxFont Font, char Char), GlyphOutline> _outlines;

    public GlyphOutlineSet(IReadOnlyDictionary<(TextBoxFont Font, char Char), GlyphOutline> outlines) => _outlines = outlines;

    public int Count => _outlines.Count;

    public GlyphOutline? Get(TextBoxFont font, char c) => _outlines.GetValueOrDefault((font, c));
}

/// <summary>Glyph paths of one color (consecutive glyphs of the same color form one group).</summary>
public sealed record TextPathGroup(AnnotationColor Color, List<PathCommand> Commands);

/// <summary>
/// The outline of a text box's text in page coordinates: the glyphs of <see cref="TextBoxLayout"/> placed at their
/// positions, each in its own Helvetica variant and size, turned into page coordinates through the box's frame (text
/// rotation), grouped by color. The display fills these paths with WPF, the appearance stream writes the same paths in
/// PDF user space.
/// </summary>
public static class TextBoxPaths
{
    public static List<TextPathGroup> Build(TextBoxAnnotation box, GlyphOutlineSet outlines) =>
        Build(box.Layout, box.Frame, outlines);

    /// <param name="frame">Frame coordinates to page coordinates (<c>ToView</c>).</param>
    public static List<TextPathGroup> Build(TextBoxLayout layout, Layout.PageTransform frame, GlyphOutlineSet outlines)
    {
        var result = new List<TextPathGroup>();
        foreach (var (c, x, baseline, style) in layout.Glyphs())
        {
            if (outlines.Get(style.Font, c) is not { } outline)
            {
                continue;
            }

            if (result.Count == 0 || result[^1].Color != style.Color)
            {
                result.Add(new TextPathGroup(style.Color, new List<PathCommand>()));
            }

            var commands = result[^1].Commands;
            var size = style.FontSize;
            PointD Map(PointD em) => frame.ToView(new PointD(x + (em.X * size), baseline - (em.Y * size)));
            foreach (var cmd in outline.Commands)
            {
                commands.Add(cmd.Verb switch
                {
                    PathVerb.CubicTo => new PathCommand(PathVerb.CubicTo, Map(cmd.P1), Map(cmd.P2), Map(cmd.P3)),
                    PathVerb.Close => cmd,
                    _ => new PathCommand(cmd.Verb, Map(cmd.P1)),
                });
            }
        }

        return result;
    }
}
