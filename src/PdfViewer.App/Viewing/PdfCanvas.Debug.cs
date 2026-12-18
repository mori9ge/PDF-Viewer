using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PdfViewer.Core.Layout;

namespace PdfViewer.App.Viewing;

/// <summary>Debug overlay (F12): tile borders and live performance counters, drawn last.</summary>
public sealed partial class PdfCanvas
{
    private static readonly Pen TileBorderPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xA0, 0xFF, 0x30, 0x30)), 1));
    private static readonly Brush DebugPanelBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xD0, 0x10, 0x10, 0x10)));
    private static readonly Typeface DebugTypeface = new("Consolas");

    private bool _showDebugOverlay;

    /// <summary>Shows tile borders and performance counters.</summary>
    public bool ShowDebugOverlay
    {
        get => _showDebugOverlay;
        set
        {
            _showDebugOverlay = value;
            InvalidateVisual();
        }
    }

    private void DrawDebugOverlay(DrawingContext dc, DocumentSession session, TileGrid grid, int firstPage, int lastPage)
    {
        if (!_showDebugOverlay)
        {
            return;
        }

        // Tile borders of the current level.
        var visible = VisibleLayoutRect;
        for (var page = firstPage; page <= lastPage; page++)
        {
            var pageRect = PageViewRect(page);
            var pageLayout = _layout.GetPageRect(page);
            var region = pageLayout.Intersect(visible);
            if (region.IsEmpty)
            {
                continue;
            }

            var size = session.PageSizes[page];
            var pageRef = session.PageAt(page);
            var regionPts = new Core.RectD((region.X - pageLayout.X) / _layout.Scale, (region.Y - pageLayout.Y) / _layout.Scale, region.Width / _layout.Scale, region.Height / _layout.Scale);
            var (c0, c1, r0, r1) = grid.GetTileRange(regionPts, size);
            for (var row = r0; row <= r1; row++)
            {
                for (var col = c0; col <= c1; col++)
                {
                    var spec = grid.GetTile(pageRef, col, row, size);
                    var r = PageToView(pageRect, spec.SourceRect);
                    dc.DrawRectangle(null, TileBorderPen, r);
                }
            }
        }

        var perf = session.Perf;
        var scheduler = session.Scheduler;
        var tiles = session.Tiles;
        var inv = CultureInfo.InvariantCulture;
        var lines = new[]
        {
            string.Create(inv, $"Zoom {_zoom:P0}  Level {grid.ZoomLevel} %  DPI {_dpiScale:F2}  Tile {grid.TilePixelSize} px"),
            string.Create(inv, $"Seiten {firstPage + 1}-{lastPage + 1} / {PageCount}"),
            string.Create(inv, $"Cache  {tiles.Count} Kacheln  {tiles.CurrentBytes / 1048576.0:F1} / {tiles.MaxBytes / 1048576.0:F0} MB  Hit {tiles.HitRate:P1}  Evict {tiles.Evictions}"),
            string.Create(inv, $"Jobs   offen {scheduler.PendingCount}  laufend {scheduler.RunningCount}  fertig {scheduler.CompletedCount}  abgebrochen {scheduler.CanceledCount}  Fehler {scheduler.FailedCount}"),
            string.Create(inv, $"Render erste Kachel {perf.TimeToFirstTile?.TotalMilliseconds ?? double.NaN:F0} ms  Ø Kachel {perf.AverageTileRenderMilliseconds:F1} ms"),
            string.Create(inv, $"Text   {session.Text.Count} Seiten  Ø Laden {session.Text.AverageLoadMilliseconds:F1} ms  Hit {session.Text.HitRate:P0}"),
            string.Create(inv, $"Index  {session.Indexer.Final} / {session.Indexer.Total} Seiten endgültig, {session.Indexer.Indexed - session.Indexer.Final} vorläufig  {session.SearchIndex.EstimatedBytes / 1048576.0:F1} MB  {(session.IndexElapsed is { } t ? $"fertig nach {t.TotalMilliseconds:F0} ms" : session.Indexer.IsPaused ? "pausiert" : "läuft")}  Worker {session.Indexer.Workers}"),
            string.Create(inv, $"HitTest letzter {perf.LastHitTestMicroseconds:F1} µs  Ø {perf.AverageHitTestMicroseconds:F1} µs  ({perf.HitTests})"),
            string.Create(inv, $"Frame  letzter {perf.LastFrameMilliseconds:F2} ms  max {perf.MaxFrameMilliseconds:F2} ms"),
        };

        var text = new FormattedText(string.Join(Environment.NewLine, lines), inv, FlowDirection.LeftToRight, DebugTypeface, 11, Brushes.White, _dpiScale);
        var panel = new Rect(8, 8, text.Width + 16, text.Height + 12);
        dc.DrawRoundedRectangle(DebugPanelBrush, null, panel, 4, 4);
        dc.DrawText(text, new Point(16, 14));
    }
}
