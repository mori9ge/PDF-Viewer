using System.Diagnostics;
using PdfViewer.Core;
using PdfViewer.Core.Text;
using PDFiumCore;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.Pdfium;

/// <summary>
/// Reads the glyph outlines of PDFium's Base-14 Helvetica fonts (FPDFText_LoadStandardFont, FPDFFont_GetGlyphPath) for
/// the characters text boxes support (decision 44). Done once per process in a scratch document under the PDFium lock
/// (about 900 glyphs, a few milliseconds). Outlines come in em units with y up; Bézier segments as triples.
/// </summary>
public static class PdfiumGlyphOutlines
{
    // FPDF_SEGMENT_*: line, Bézier, move.
    private const int SegmentLineTo = 0;
    private const int SegmentBezierTo = 1;
    private const int SegmentMoveTo = 2;

    private static readonly Lazy<GlyphOutlineSet> Outlines = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The outlines (read on first use; takes the PDFium lock then). Any thread.</summary>
    public static GlyphOutlineSet Get() => Outlines.Value;

    /// <summary>True once the outlines were read (the display can then draw without waiting).</summary>
    public static bool IsLoaded => Outlines.IsValueCreated;

    private static GlyphOutlineSet Load()
    {
        var sw = Stopwatch.StartNew();
        PdfiumLibrary.EnsureInitialized();
        var result = new Dictionary<(TextBoxFont, char), GlyphOutline>();
        lock (PdfiumLibrary.Sync)
        {
            var doc = fpdf_edit.FPDF_CreateNewDocument();
            try
            {
                foreach (var font in Enum.GetValues<TextBoxFont>())
                {
                    var handle = fpdf_edit.FPDFTextLoadStandardFont(doc, StandardFontMetrics.BaseFontName(font));
                    if (handle is null || handle.__Instance == IntPtr.Zero)
                    {
                        continue;
                    }

                    try
                    {
                        foreach (var c in StandardFontMetrics.Characters)
                        {
                            if (ReadGlyph(handle, c) is { } outline)
                            {
                                result[(font, c)] = outline;
                            }
                        }
                    }
                    finally
                    {
                        fpdf_edit.FPDFFontClose(handle);
                    }
                }
            }
            finally
            {
                fpdfview.FPDF_CloseDocument(doc);
            }
        }

        AppLog.Info(LogCategory.General, $"text boxes: {result.Count} glyph outlines read in {sw.ElapsedMilliseconds} ms");
        return new GlyphOutlineSet(result);
    }

    private static GlyphOutline? ReadGlyph(FpdfFontT font, char c)
    {
        var path = fpdf_edit.FPDFFontGetGlyphPath(font, c, 1000);
        if (path is null || path.__Instance == IntPtr.Zero)
        {
            return null; // e.g. the space: no outline
        }

        var count = fpdf_edit.FPDFGlyphPathCountGlyphSegments(path);
        var commands = new List<PathCommand>(count);
        var pending = new List<PointD>(3);
        for (var i = 0; i < count; i++)
        {
            var segment = fpdf_edit.FPDFGlyphPathGetGlyphPathSegment(path, i);
            float x = 0, y = 0;
            if (segment is null || fpdf_edit.FPDFPathSegmentGetPoint(segment, ref x, ref y) == 0)
            {
                continue;
            }

            var p = new PointD(x, y);
            switch (fpdf_edit.FPDFPathSegmentGetType(segment))
            {
                case SegmentMoveTo:
                    pending.Clear();
                    commands.Add(new PathCommand(PathVerb.MoveTo, p));
                    break;
                case SegmentLineTo:
                    pending.Clear();
                    commands.Add(new PathCommand(PathVerb.LineTo, p));
                    break;
                case SegmentBezierTo:
                    pending.Add(p);
                    if (pending.Count == 3)
                    {
                        commands.Add(new PathCommand(PathVerb.CubicTo, pending[0], pending[1], pending[2]));
                        pending.Clear();
                    }

                    break;
            }

            if (fpdf_edit.FPDFPathSegmentGetClose(segment) != 0)
            {
                commands.Add(new PathCommand(PathVerb.Close, default));
            }
        }

        return commands.Count == 0 ? null : new GlyphOutline(commands);
    }
}
