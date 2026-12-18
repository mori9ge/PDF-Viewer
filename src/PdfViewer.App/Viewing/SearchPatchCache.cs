using System.Windows;
using System.Windows.Media.Imaging;
using PdfViewer.Core;
using PdfViewer.Core.Rendering;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Search hits multiplied into the pixels of the drawn tiles (L1, decision 91): for a tile and a hit, the covered part of
/// the tile is copied, multiplied with the marker color (<see cref="SearchHighlight"/>) and kept as a small frozen bitmap
/// that the view draws over the tile. The tiles themselves stay untouched (nothing is baked into the tile cache).
/// <para>
/// Keyed by the tile bitmap and the hit's position in the tile's pixels, which do not change while scrolling, so a patch
/// is built once and drawn in every frame (cost per frame: one <c>DrawImage</c> per visible hit). Patches not drawn in
/// the last two frames are dropped (they also hold their tile); everything is dropped when the hits change. UI thread.
/// </para>
/// </summary>
internal sealed class SearchPatchCache
{
    private readonly Dictionary<Key, Entry> _entries = new();
    private readonly List<Key> _stale = new();
    private int _frame;

    /// <summary>Patches built since the last <see cref="Clear"/> (diagnostics).</summary>
    public int Built { get; private set; }

    public int Count => _entries.Count;

    /// <summary>Starts a frame: drops the patches the previous two frames did not draw.</summary>
    public void BeginFrame()
    {
        _frame++;
        if (_entries.Count == 0)
        {
            return;
        }

        _stale.Clear();
        foreach (var (key, entry) in _entries)
        {
            if (entry.Frame < _frame - 2)
            {
                _stale.Add(key);
            }
        }

        foreach (var key in _stale)
        {
            _entries.Remove(key);
        }
    }

    public void Clear()
    {
        _entries.Clear();
        Built = 0;
    }

    /// <summary>
    /// The multiplied patch of <paramref name="tile"/> (drawn at <paramref name="tileView"/>) for a hit at
    /// <paramref name="hitView"/>, and where to draw it; null if the hit does not touch the tile.
    /// </summary>
    public (BitmapSource Image, Rect View)? Get(BitmapSource tile, Rect tileView, Rect hitView, bool current)
    {
        var tileRect = new RectD(tileView.X, tileView.Y, tileView.Width, tileView.Height);
        var width = tile.PixelWidth;
        var height = tile.PixelHeight;
        if (SearchHighlight.GetPatch(tileRect, width, height, new RectD(hitView.X, hitView.Y, hitView.Width, hitView.Height)) is not { } patch)
        {
            return null;
        }

        var key = new Key(tile, Quantize(patch.X + patch.Hit.X), Quantize(patch.Y + patch.Hit.Y), Quantize(patch.Hit.Width), Quantize(patch.Hit.Height), current);
        if (!_entries.TryGetValue(key, out var entry))
        {
            var stride = patch.Width * 4;
            var pixels = new byte[stride * patch.Height];
            tile.CopyPixels(new Int32Rect(patch.X, patch.Y, patch.Width, patch.Height), pixels, stride, 0);
            SearchHighlight.Apply(pixels, stride, patch, current ? Theme.DesignTokens.SearchCurrentHit : Theme.DesignTokens.SearchHit);
            var image = BitmapSource.Create(patch.Width, patch.Height, 96, 96, tile.Format, null, pixels, stride);
            image.Freeze();
            entry = new Entry(image, patch);
            _entries[key] = entry;
            Built++;
        }

        entry.Frame = _frame;
        var view = SearchHighlight.PatchView(tileRect, width, height, entry.Patch);
        return (entry.Image, new Rect(view.X, view.Y, view.Width, view.Height));
    }

    /// <summary>Pixel positions to 1/16 px: the same hit in the same tile gives the same key in every frame.</summary>
    private static long Quantize(double pixels) => (long)Math.Round(pixels * 16);

    private readonly record struct Key(BitmapSource Tile, long X, long Y, long Width, long Height, bool Current);

    private sealed class Entry(BitmapSource image, TilePatch patch)
    {
        public BitmapSource Image { get; } = image;

        public TilePatch Patch { get; } = patch;

        public int Frame { get; set; }
    }
}
