using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.Core;
using PdfViewer.Core.Search;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Full-text search in the main view (phase J2): the view is the <see cref="ISearchTarget"/> of the window's
/// <see cref="SearchController"/>. It provides the text of its document (the session's search index, decision 69), the
/// reading position a search starts from, draws the hits (the current one stronger) with the selection's line rectangles,
/// and scrolls to the current hit. The search state itself lives in the controller (per window) and, for a tab being left,
/// in its session (decision 67).
/// <para>
/// The index has no boxes: hit rectangles need the page's <see cref="Core.Text.PageText"/>. They are computed only for
/// pages that are drawn (whose text the view loads anyway) and for the hit jumped to: if its page text is not loaded yet,
/// the view goes to the page at once, loads the text and then centers the hit (<see cref="_pendingReveal"/>).
/// </para>
/// <para>
/// A hit of a provisional index entry (a scanned page before its OCR, decision 75) is a position in the PDF's own text
/// layer, not in the OCR text the view loads for that page: its rectangles come from the session's text-layer texts
/// (<see cref="DocumentSession.LayerTextCache"/>). When the OCR text arrives, the search replaces the page's hits.
/// </para>
/// </summary>
public sealed partial class PdfCanvas : ISearchTarget
{
    /// <summary>Hits multiplied into the drawn tiles (L1): one small patch per tile and hit, never baked into the tiles.</summary>
    private readonly SearchPatchCache _searchPatches = new();

    /// <summary>The hit rectangles of the page being drawn (view coordinates), reused every frame.</summary>
    private readonly List<(Rect View, bool Current)> _pageHits = new();

    /// <summary>
    /// Hit rectangles in page points, computed once per hit and only scaled while drawing; keyed with the text they come
    /// from (a provisional hit and the final hit at the same positions are different rectangles, decision 75).
    /// </summary>
    private readonly Dictionary<(SearchHit Hit, bool Provisional), List<RectD>> _hitRects = new();
    private SearchResults? _searchResults;

    /// <summary>A hit jumped to before its page text was loaded: centered once the text is there.</summary>
    private SearchHit? _pendingReveal;

    /// <summary>
    /// The page list changed: hits address displayed pages and were hidden; the window's search runs again (if its popup
    /// is open).
    /// </summary>
    public event EventHandler? SearchInvalidated;

    /// <summary>Number of hits shown (UI test).</summary>
    public int SearchHitCount => _searchResults?.Count ?? 0;

    /// <summary>Index of the current hit (0-based) or -1 (UI test).</summary>
    public int CurrentSearchHit => _searchResults?.CurrentIndex ?? -1;

    /// <summary>Query of the hits shown (UI test).</summary>
    public string SearchQuery => _searchResults?.Query ?? string.Empty;

    // ---------------------------------------------------------------- ISearchTarget

    public ISearchTextSource? CreateSearchSource() =>
        _session is { IsDisposed: false } session ? session.CreateSearchSource(Math.Max(0, CurrentPage)) : null;

    /// <summary>
    /// The page at the top of the view; its hits lying completely above the visible area come last (the search starts at
    /// the reading position, not at the beginning of the document).
    /// </summary>
    public SearchOrigin GetSearchOrigin()
    {
        if (_session is not { } session || PageCount == 0)
        {
            return new SearchOrigin(0);
        }

        var top = _offset.Y;
        var page = _layout.GetPageIndexAt(top);
        if (_layout.GetPageRect(page).Bottom <= top && page < PageCount - 1)
        {
            page++; // the top of the view lies in the gap below a page
        }

        var layout = _layout;
        return new SearchOrigin(page, hit =>
        {
            var provisional = session.SearchIndex.TryGet(session.PageAt(hit.Page), out _, out var p) && p;
            if (!(provisional ? session.TryGetLayerText(hit.Page, out var text) : session.Text.TryGet(hit.Page, out text)))
            {
                return false;
            }

            var rects = text.GetRangeRects(hit.Start, hit.End);
            return rects.Count > 0 && rects.All(r => layout.ToLayoutRect(hit.Page, r).Bottom <= top);
        });
    }

    public void ShowSearchResults(SearchResults? results)
    {
        if (!ReferenceEquals(results, _searchResults))
        {
            _searchResults = results;
            _hitRects.Clear();
            _searchPatches.Clear();
            _pendingReveal = null;
        }

        InvalidateVisual();
    }

    /// <summary>Scrolls so the hit is visible (centered if it was off-screen).</summary>
    public void RevealSearchHit(SearchHit hit)
    {
        if (_session is not { } session || hit.Page < 0 || hit.Page >= PageCount)
        {
            return;
        }

        _pendingReveal = null;
        if (!TryGetHitText(session, hit.Page, out var text))
        {
            // From the index: the page text (boxes) is loaded now; the page is shown at once and the hit centered later.
            GoToPage(hit.Page);
            _pendingReveal = hit;
            RequestHitText(session, hit.Page);
            return;
        }

        var rects = text.GetRangeRects(hit.Start, hit.End);
        if (rects.Count == 0)
        {
            GoToPage(hit.Page);
            return;
        }

        var target = _layout.ToLayoutRect(hit.Page, rects[0]);
        var visible = VisibleLayoutRect;
        if (target.Top >= visible.Top && target.Bottom <= visible.Bottom && target.Left >= visible.Left && target.Right <= visible.Right)
        {
            return;
        }

        var x = target.Left < visible.Left || target.Right > visible.Right
            ? target.Center.X + HorizontalShift - (_viewport.Width / 2)
            : _offset.X;
        SetOffset(new Vector(x, target.Center.Y - (_viewport.Height / 2)));
    }

    // ---------------------------------------------------------------- drawing

    /// <summary>Hides the hits (document changed).</summary>
    private void ClearSearch() => ShowSearchResults(null);

    /// <summary>A page text arrived: a hit waiting for it is centered now if it is still the current one.</summary>
    private void RevealPendingSearchHit()
    {
        if (_pendingReveal is { } hit && _session is { } session && TryGetHitText(session, hit.Page, out _))
        {
            _pendingReveal = null;
            if (_searchResults?.Current == hit)
            {
                RevealSearchHit(hit);
            }
        }
    }

    private void RaiseSearchInvalidated() => SearchInvalidated?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// The view rectangles of the hits on a page for this frame (the current hit flagged); empty without hits or while
    /// the page text the hits refer to is not loaded (it is requested then). Reuses one list per frame.
    /// </summary>
    private List<(Rect View, bool Current)> CollectSearchHits(DocumentSession session, int page, Rect pageViewRect)
    {
        _pageHits.Clear();
        if (_searchResults is not { } results)
        {
            return _pageHits;
        }

        var hits = results.HitsOnPage(page);
        if (hits.Count == 0)
        {
            return _pageHits;
        }

        var provisional = results.IsProvisional(page);
        if (!TryGetHitText(session, page, out var text))
        {
            RequestHitText(session, page); // a provisional page: its text layer is loaded now (the view's text is requested anyway)
            return _pageHits;
        }

        var current = results.Current;
        foreach (var hit in hits)
        {
            if (!_hitRects.TryGetValue((hit, provisional), out var rects))
            {
                rects = text.GetRangeRects(hit.Start, hit.End);
                _hitRects[(hit, provisional)] = rects;
            }

            var isCurrent = hit == current;
            foreach (var r in rects)
            {
                _pageHits.Add((PageTextToView(page, pageViewRect, r), isCurrent));
            }
        }

        return _pageHits;
    }

    /// <summary>
    /// Draws the hits that touch a tile just drawn at <paramref name="tileView"/>: the multiplied patches of that tile
    /// (<see cref="SearchPatchCache"/>), exactly on its pixels. No frame, no fill outside the hit (L1, L2).
    /// </summary>
    private void DrawSearchPatches(DrawingContext dc, BitmapSource tile, Rect tileView, List<(Rect View, bool Current)> hits)
    {
        foreach (var (view, current) in hits)
        {
            if (view.IntersectsWith(tileView) && _searchPatches.Get(tile, tileView, view, current) is { } patch)
            {
                dc.DrawImage(patch.Image, patch.View);
            }
        }
    }

    /// <summary>
    /// UI test: the view rectangles of the hits on <paramref name="page"/> (current hit flagged), from the same page text and
    /// transform the drawing uses; empty while the page text is not loaded.
    /// </summary>
    internal List<(Rect View, RectD Page, bool Current)> SearchHitViewRectsForTest(int page)
    {
        var result = new List<(Rect, RectD, bool)>();
        if (_session is not { } session || _searchResults is not { } results || !TryGetHitText(session, page, out var text))
        {
            return result;
        }

        var pageViewRect = PageViewRect(page);
        foreach (var hit in results.HitsOnPage(page))
        {
            foreach (var r in text.GetRangeRects(hit.Start, hit.End))
            {
                result.Add((PageTextToView(page, pageViewRect, r), r, hit == results.Current));
            }
        }

        return result;
    }

    /// <summary>UI test: drops the multiplied patches, so the next frame builds them again (first-frame cost).</summary>
    internal int ResetSearchPatchesForTest()
    {
        var built = _searchPatches.Built;
        _searchPatches.Clear();
        return built;
    }

    /// <summary>The text the hits of a page refer to: the text layer for provisional hits, else the view's page text.</summary>
    private bool TryGetHitText(DocumentSession session, int page, out Core.Text.PageText text) =>
        _searchResults?.IsProvisional(page) == true ? session.TryGetLayerText(page, out text) : session.Text.TryGet(page, out text);

    private void RequestHitText(DocumentSession session, int page)
    {
        if (_searchResults?.IsProvisional(page) == true)
        {
            session.RequestLayerText(page);
        }
        else
        {
            session.Text.Request(page, -1);
        }
    }
}
