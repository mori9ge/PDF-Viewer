namespace PdfViewer.Core.Sandbox;

/// <summary>A point in device pixels, laid out like the POINT of Windows.</summary>
public readonly record struct RecordedPoint(int X, int Y);

/// <summary>A pen of a recording: solid or dashed, never with a pattern.</summary>
/// <param name="Style">The style bits of <c>ExtCreatePen</c> (geometric), or 0: a plain pen of <c>CreatePen</c>.</param>
/// <param name="Width">Device pixels.</param>
/// <param name="Color">0x00BBGGRR.</param>
/// <param name="Dashes">Dash and gap lengths; empty: solid.</param>
public sealed record RecordedPen(uint Style, int Width, uint Color, IReadOnlyList<uint> Dashes);

/// <summary>Where a bitmap of a recording goes and what it is. Only uncompressed bitmaps with 1, 8, 24 or 32 bits exist here.</summary>
/// <param name="X">Left edge on the page.</param>
/// <param name="Y">Top edge on the page.</param>
/// <param name="Width">Width on the page.</param>
/// <param name="Height">Height on the page.</param>
/// <param name="SourceX">Part of the bitmap, always within it.</param>
/// <param name="SourceY">Part of the bitmap, always within it.</param>
/// <param name="SourceWidth">Part of the bitmap, always within it.</param>
/// <param name="SourceHeight">Part of the bitmap, always within it.</param>
/// <param name="PixelWidth">Width of the bitmap.</param>
/// <param name="PixelHeight">Height of the bitmap; negative: the first row is the top one.</param>
/// <param name="BitsPerPixel">1, 8, 24 or 32.</param>
/// <param name="IsMask">A stencil painted with the selected brush instead of a picture.</param>
public readonly record struct RecordedBitmap(
    int X, int Y, int Width, int Height, int SourceX, int SourceY, int SourceWidth, int SourceHeight, int PixelWidth, int PixelHeight, int BitsPerPixel, bool IsMask);

/// <summary>
/// What a checked <see cref="PageRecording"/> can do, and nothing else: one method per allowed record (decision 174). The app draws
/// it on the printer, the tests write it down. Slots are numbers of pens and brushes the recording has created itself; whoever draws
/// can rely on them: a slot is free when something is created, filled when it is selected, and not in use when it is deleted.
/// </summary>
public interface IRecordingTarget
{
    void SaveState();

    void RestoreState();

    void IntersectClip(int left, int top, int right, int bottom);

    /// <param name="winding">Non-zero winding rule, else even-odd.</param>
    void SetFillMode(bool winding);

    /// <param name="smooth">Halftone, else the colors of the nearest pixels.</param>
    void SetStretchMode(bool smooth);

    void SetMiterLimit(int limit);

    void CreateBrush(int slot, uint color);

    void CreatePen(int slot, RecordedPen pen);

    void Select(int slot);

    void SelectDefaultBrush();

    void SelectDefaultPen();

    void Delete(int slot);

    void BeginPath();

    void EndPath();

    void CloseFigure();

    void MoveTo(int x, int y);

    void LineTo(int x, int y);

    /// <param name="points">Three points per curve.</param>
    void BezierTo(ReadOnlySpan<RecordedPoint> points);

    void FillPath();

    void StrokePath();

    void StrokeAndFillPath();

    void WidenPath();

    void ClipToPath();

    /// <summary>Fills a rectangle with the selected brush.</summary>
    void FillRectangle(int x, int y, int width, int height);

    /// <param name="bitmap">Place and format.</param>
    /// <param name="palette">2 or 256 colors of four bytes for 1 and 8 bits, else empty.</param>
    /// <param name="bits">Exactly the rows of the bitmap, each filled up to four bytes.</param>
    void DrawBitmap(in RecordedBitmap bitmap, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> bits);
}
