using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PdfViewer.Core.Text;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Text debug mode (F4): draws every character box colored by its classification and the line bands,
/// and writes the character table of the page under the pointer to the log (once per page and activation).
/// Shift+F4 (or the context menu) exports that table as CSV.
/// </summary>
public sealed partial class PdfCanvas
{
    /// <summary>Exports the character table of the page under the pointer as CSV (handled by the window).</summary>
    public static readonly RoutedUICommand ExportCharTableCommand = new("Zeichentabelle exportieren", nameof(ExportCharTableCommand), typeof(PdfCanvas));

    private static readonly Color[] ClassColors =
    {
        Color.FromRgb(0x10, 0xA0, 0x30), // Body: green
        Color.FromRgb(0x20, 0x60, 0xFF), // Rotated: blue
        Color.FromRgb(0xE0, 0x20, 0x20), // Decorative: red
        Color.FromRgb(0xFF, 0x90, 0x00), // Duplicate: orange
    };

    private static readonly Brush LineBandBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x22, 0x80, 0x00, 0xFF)));

    private readonly Dictionary<int, TextDebugGeometry> _textDebugGeometry = new();
    private readonly HashSet<int> _textDebugLogged = new();
    private bool _showTextDebug;
    private int _textDebugPage = -1;

    /// <summary>Shows character boxes by classification and logs character tables.</summary>
    public bool ShowTextDebug
    {
        get => _showTextDebug;
        set
        {
            _showTextDebug = value;
            _textDebugGeometry.Clear();
            _textDebugLogged.Clear();
            if (value && CurrentPage >= 0)
            {
                LogCharTable(CurrentPage);
            }

            InvalidateVisual();
        }
    }

    /// <summary>Page whose character table is exported: the page under the pointer, else the current page.</summary>
    public int TextDebugPage => _textDebugPage >= 0 && _textDebugPage < PageCount ? _textDebugPage : CurrentPage;

    /// <summary>Loads the page text (background) and returns its character table as CSV.</summary>
    public async Task<string?> GetCharTableCsvAsync(int page)
    {
        if (_session is not { } session || page < 0 || page >= PageCount)
        {
            return null;
        }

        var text = await session.Text.GetAsync(page);
        return PageTextDiagnostics.ToCsv(text);
    }

    private void DrawTextDebug(DrawingContext dc, DocumentSession session, int page, Rect pageViewRect)
    {
        if (!_showTextDebug || !session.Text.TryGet(page, out var text))
        {
            return;
        }

        if (!_textDebugGeometry.TryGetValue(page, out var geometry) || !ReferenceEquals(geometry.Text, text))
        {
            geometry = TextDebugGeometry.Build(text);
            _textDebugGeometry[page] = geometry;
        }

        // Geometry is in page coordinates: one transform per page (including the page's rotation) instead of
        // thousands of rectangles per frame.
        var scale = _layout.Scale;
        var m = PageTextTransform(page, pageViewRect).ToViewMatrix();
        dc.PushTransform(new MatrixTransform(m.M11, m.M12, m.M21, m.M22, m.OffsetX, m.OffsetY));
        dc.DrawGeometry(LineBandBrush, null, geometry.Lines);
        for (var c = 0; c < geometry.ByClass.Length; c++)
        {
            var pen = new Pen(new SolidColorBrush(ClassColors[c]), 1 / scale);
            pen.Freeze();
            dc.DrawGeometry(null, pen, geometry.ByClass[c]);
        }

        dc.Pop();
    }

    private void DrawTextDebugLegend(DrawingContext dc)
    {
        if (!_showTextDebug)
        {
            return;
        }

        var summary = _session is { } s && TextDebugPage >= 0 && s.Text.TryGet(TextDebugPage, out var t)
            ? $"Seite {TextDebugPage + 1}: {PageTextDiagnostics.Summary(t)}"
            : "Seitentext wird geladen …";
        var lines = $"F4 Textdiagnose · grün Body · blau Rotated · rot Decorative · orange Duplicate · violett Zeilen{Environment.NewLine}{summary}{Environment.NewLine}Umschalt+F4: Zeichentabelle als CSV exportieren";
        var formatted = new FormattedText(lines, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, DebugTypeface, 11, Brushes.White, _dpiScale);
        var y = Math.Max(8, _viewport.Height - formatted.Height - 20);
        dc.DrawRoundedRectangle(DebugPanelBrush, null, new Rect(8, y, formatted.Width + 16, formatted.Height + 12), 4, 4);
        dc.DrawText(formatted, new Point(16, y + 6));
    }

    /// <summary>Remembers the page under the pointer and logs its table once.</summary>
    private void TrackTextDebugPage(Point viewPoint)
    {
        if (!_showTextDebug || PageCount == 0)
        {
            return;
        }

        var (page, _) = ViewToPage(viewPoint);
        if (page != _textDebugPage)
        {
            _textDebugPage = page;
            InvalidateVisual();
        }

        LogCharTable(page);
    }

    private void LogCharTable(int page)
    {
        if (_session is not { } session || _textDebugLogged.Contains(page))
        {
            return;
        }

        if (!session.Text.TryGet(page, out var text))
        {
            session.Text.Request(page, -1); // logged when the pointer moves again after loading
            return;
        }

        _textDebugLogged.Add(page);
        if (!AppLog.IsEnabled(LogLevel.Information, LogCategory.PageText))
        {
            return; // release build (decision 119): the page text never reaches the log, the table is not even built
        }

        AppLog.Info(LogCategory.PageText,$"text debug page {page + 1}: {PageTextDiagnostics.Summary(text)}{Environment.NewLine}{PageTextDiagnostics.ToTable(text)}");
    }

    /// <summary>Frozen geometries of one page in page points: character boxes per classification, line bands.</summary>
    private sealed class TextDebugGeometry
    {
        private TextDebugGeometry(PageText text, Geometry[] byClass, Geometry lines)
        {
            Text = text;
            ByClass = byClass;
            Lines = lines;
        }

        public PageText Text { get; }
        public Geometry[] ByClass { get; }
        public Geometry Lines { get; }

        public static TextDebugGeometry Build(PageText text)
        {
            var byClass = new StreamGeometry[ClassColors.Length];
            var contexts = new StreamGeometryContext[ClassColors.Length];
            for (var c = 0; c < byClass.Length; c++)
            {
                byClass[c] = new StreamGeometry();
                contexts[c] = byClass[c].Open();
            }

            for (var i = 0; i < text.Length; i++)
            {
                var b = text.Boxes[i];
                if (!b.HasBox || text.Metrics[i].IsGenerated)
                {
                    continue;
                }

                AddRect(contexts[(int)text.Classes[i]], b.Left, b.Top, b.Right, b.Bottom);
            }

            var lines = new StreamGeometry();
            using (var lc = lines.Open())
            {
                foreach (var line in text.Lines)
                {
                    var r = line.Bounds;
                    AddRect(lc, r.Left, r.Top, r.Right, r.Bottom, filled: true);
                }
            }

            for (var c = 0; c < byClass.Length; c++)
            {
                contexts[c].Close();
                byClass[c].Freeze();
            }

            lines.Freeze();
            return new TextDebugGeometry(text, byClass, lines);
        }

        private static void AddRect(StreamGeometryContext ctx, double l, double t, double r, double b, bool filled = false)
        {
            ctx.BeginFigure(new Point(l, t), filled, true);
            ctx.PolyLineTo(new[] { new Point(r, t), new Point(r, b), new Point(l, b) }, true, false);
        }
    }
}
