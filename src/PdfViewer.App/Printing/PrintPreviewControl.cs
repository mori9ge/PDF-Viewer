using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Caching;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Printing;
using PdfViewer.Core.Scheduling;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Printing;

/// <summary>Identifies a rendered preview bitmap: page with the rotation on the sheet, pixel size, with or without annotations.</summary>
internal readonly record struct PreviewKey(PageRef Page, int PixelWidth, int PixelHeight, bool Annotations);

/// <summary>
/// The sheet of the print preview: paper with shadow, printable area (dashed), the placed pages of one side of the
/// <see cref="PrintPlan"/>. Page bitmaps come from the live pipeline (<see cref="PrintPreviewRenderer"/>) through the
/// app's <see cref="JobScheduler{TKey, TRequest, TResult}"/> (one worker, outdated requests are canceled when the user
/// pages on) into an own <see cref="LruCache{TKey, TValue}"/>. While a bitmap is missing, a cached bitmap of the same page in
/// another size is stretched, otherwise a gray placeholder is drawn; ink and text boxes are vectors on top.
/// The UI thread only draws finished, frozen bitmaps.
/// </summary>
internal sealed class PrintPreviewControl : FrameworkElement, IDisposable, Theme.IThemedDrawing
{
    private const long CacheBytes = 64L * 1024 * 1024;
    private const int PixelStep = 48;
    private const int MaxPixels = 2400;
    private const double Padding = 18;

    private static Brush Background => Theme.DesignTokens.DocumentBackgroundBrush;
    private static Brush Shadow => Theme.DesignTokens.PageShadowBrush;
    private static readonly Brush Placeholder = Theme.DesignTokens.PagePlaceholderBrush;
    private static Pen PaperPen => Theme.DesignTokens.PaperEdgePen;
    private static readonly Pen ImageablePen = Frozen(new Pen(Theme.DesignTokens.EditChromeBrush, 1) { DashStyle = new DashStyle(new[] { 4.0, 3.0 }, 0) });
    private static readonly Pen FramePen = Theme.DesignTokens.FrozenPen(Theme.DesignTokens.PrintedLine, 0.75); // the printed frame line
    private static Brush HintBrush => Theme.DesignTokens.TextSecondaryBrush;

    private readonly LruCache<PreviewKey, BitmapSource> _cache = new(CacheBytes);
    private readonly HashSet<PreviewKey> _failed = new();
    private JobScheduler<PreviewKey, PreviewKey, BitmapSource>? _scheduler;
    private DocumentSession? _session;
    private IReadOnlyList<PageRef> _pages = Array.Empty<PageRef>();
    private PrintSide? _side;
    private bool _annotations = true;
    private string? _message;
    private int _wanted;
    private int _missing;
    private bool _disposed;

    void Theme.IThemedDrawing.OnThemeChanged() => InvalidateVisual();

    public PrintPreviewControl()
    {
        Theme.ThemeResources.Follow(this);
        TextBoxVisuals.OutlinesLoaded += OnOutlinesLoaded;
        Unloaded += (_, _) => Dispose();
    }

    /// <summary>Raised on the UI thread when a bitmap arrived (UI test: wait until <see cref="IsComplete"/>).</summary>
    public event EventHandler? BitmapRendered;

    /// <summary>All pages of the shown side have their bitmap in the needed size.</summary>
    public bool IsComplete => _side is not null && _missing == 0;

    /// <summary>Bitmaps requested for the shown side.</summary>
    public int WantedCount => _wanted;

    /// <summary>Bitmaps rendered so far (scheduler statistics).</summary>
    public long RenderedCount => _scheduler?.CompletedCount ?? 0;

    /// <summary>Connects the document whose pages are previewed (the dialog is modal: the document does not change meanwhile).</summary>
    public void Attach(DocumentSession session)
    {
        _session = session;
        _scheduler?.Dispose();
        _scheduler = new JobScheduler<PreviewKey, PreviewKey, BitmapSource>(Render, OnRendered, maxConcurrency: 1, OnFailed);
    }

    /// <summary>Shows one side of the plan. <paramref name="pages"/> maps the plan's positions to pages.</summary>
    public void Show(PrintSide? side, IReadOnlyList<PageRef> pages, bool annotations, string? message = null)
    {
        _side = side;
        _pages = pages;
        _annotations = annotations;
        _message = message;
        InvalidateVisual();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        TextBoxVisuals.OutlinesLoaded -= OnOutlinesLoaded;
        _scheduler?.Dispose();
        _scheduler = null;
        _cache.Clear();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var bounds = new Rect(0, 0, ActualWidth, ActualHeight);
        dc.DrawRectangle(Background, null, bounds);
        if (_side is not { } side || _session is not { } session || _disposed)
        {
            DrawCenteredText(dc, _message ?? "Keine Vorschau", bounds);
            _scheduler?.SetWanted(Array.Empty<(PreviewKey, PreviewKey, double)>());
            _wanted = _missing = 0;
            return;
        }

        var paper = side.Sheet.Paper;
        var scale = Math.Min((ActualWidth - (2 * Padding)) / Math.Max(1, paper.Width), (ActualHeight - (2 * Padding)) / Math.Max(1, paper.Height));
        if (!(scale > 0))
        {
            return;
        }

        var origin = new Point((ActualWidth - (paper.Width * scale)) / 2, (ActualHeight - (paper.Height * scale)) / 2);
        Rect ToView(RectD r) => new(origin.X + (r.X * scale), origin.Y + (r.Y * scale), Math.Max(0, r.Width * scale), Math.Max(0, r.Height * scale));
        var paperRect = ToView(new RectD(0, 0, paper.Width, paper.Height));
        dc.DrawRectangle(Shadow, null, new Rect(paperRect.X + 3, paperRect.Y + 3, paperRect.Width, paperRect.Height));
        dc.DrawRectangle(Theme.DesignTokens.PaperBrush, PaperPen, paperRect);

        var dpi = VisualTreeHelper.GetDpi(this);
        var wanted = new List<(PreviewKey, PreviewKey, double)>();
        var missing = 0;
        foreach (var printed in side.Pages)
        {
            if (printed.Position < 0 || printed.Position >= _pages.Count)
            {
                continue;
            }

            var placement = printed.Placement;
            var page = _pages[printed.Position].Rotated(placement.QuarterTurns * 90);
            var target = ToView(placement.Bounds);
            var key = KeyFor(page, target, dpi.DpiScaleX);
            dc.PushClip(new RectangleGeometry(Rect.Intersect(ToView(placement.Clip), paperRect)));
            BitmapSource? bitmap = null;
            if (_cache.TryGet(key, out var exact))
            {
                bitmap = exact;
            }
            else
            {
                missing++;
                if (!_failed.Contains(key))
                {
                    wanted.Add((key, key, wanted.Count));
                }

                bitmap = FindFallback(key);
                if (bitmap is null)
                {
                    dc.DrawRectangle(Placeholder, null, target);
                    DrawCenteredText(dc, _failed.Contains(key) ? "Seite kann nicht dargestellt werden" : $"Seite {printed.Position + 1} wird geladen …", target);
                }
            }

            var unrotated = session.Sources.Get(page.SourceId).Document.GetPageSize(page.SourcePageIndex);
            PrintPreviewRenderer.DrawPage(dc, bitmap, _annotations ? session.Model.GetAnnotations(page) : null, page, unrotated, target);
            if (side.Frames)
            {
                dc.DrawRectangle(null, FramePen, target);
            }

            dc.Pop();
        }

        dc.DrawRectangle(null, ImageablePen, ToView(side.Sheet.Imageable));
        if (side.IsBlank)
        {
            DrawCenteredText(dc, "Leere Seite (die nächste Kopie beginnt auf einem neuen Blatt)", paperRect);
        }

        _wanted = wanted.Count + side.Pages.Count - missing;
        _missing = missing;
        _scheduler?.SetWanted(wanted);
    }

    /// <summary>Pixel size of the bitmap for a page drawn into <paramref name="target"/>, rounded up to steps so small layout changes reuse bitmaps.</summary>
    private PreviewKey KeyFor(PageRef page, Rect target, double dpiScale)
    {
        var width = Math.Clamp((int)Math.Ceiling(target.Width * dpiScale / PixelStep) * PixelStep, PixelStep, MaxPixels);
        var height = Math.Clamp((int)Math.Round(width * (target.Height / Math.Max(1e-6, target.Width))), 1, MaxPixels * 4);
        return new PreviewKey(page, width, height, _annotations);
    }

    private BitmapSource? FindFallback(PreviewKey key)
    {
        foreach (var other in _cache.GetKeysByRecency())
        {
            if (other.Page == key.Page && other.Annotations == key.Annotations && _cache.TryPeek(other, out var bitmap))
            {
                return bitmap;
            }
        }

        return null;
    }

    // Worker thread.
    private BitmapSource Render(PreviewKey key, CancellationToken ct)
    {
        var session = _session ?? throw new ObjectDisposedException(nameof(PrintPreviewControl));
        return PrintPreviewRenderer.RenderBase(session, key.Page, key.PixelWidth, key.PixelHeight, key.Annotations, ct);
    }

    // Worker thread.
    private void OnRendered(PreviewKey key, BitmapSource bitmap)
    {
        _cache.Add(key, bitmap, (long)bitmap.PixelWidth * bitmap.PixelHeight * 4);
        Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            InvalidateVisual();
            BitmapRendered?.Invoke(this, EventArgs.Empty);
        });
    }

    // Worker thread.
    private void OnFailed(PreviewKey key, Exception error)
    {
        if (error is OperationCanceledException or ObjectDisposedException)
        {
            return;
        }

        AppLog.Warning(LogCategory.Exception, $"print preview {key.Page} failed: {error.Message}");
        Dispatcher.BeginInvoke(() =>
        {
            _failed.Add(key);
            InvalidateVisual();
        });
    }

    private void OnOutlinesLoaded(object? sender, EventArgs e) => InvalidateVisual();

    private void DrawCenteredText(DrawingContext dc, string text, Rect area)
    {
        if (area.Width < 20 || area.Height < 12)
        {
            return;
        }

        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Theme.DesignTokens.LabelTypeface, Theme.DesignTokens.FontSizeCaption, HintBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = Math.Max(10, area.Width - 12),
            TextAlignment = TextAlignment.Center,
            MaxTextHeight = Math.Max(12, area.Height),
        };
        dc.DrawText(formatted, new Point(area.X + 6, area.Y + ((area.Height - formatted.Height) / 2)));
    }

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
