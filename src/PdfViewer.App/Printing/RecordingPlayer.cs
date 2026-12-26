using System.Runtime.InteropServices;
using PdfViewer.Core.Sandbox;

namespace PdfViewer.App.Printing;

/// <summary>
/// Draws a checked page of the print worker on the printer (decision 174): one GDI function per record, the same calls PDFium would
/// make on this device context. Windows never gets the metafile itself. Failures of single calls are ignored, as PDFium ignores
/// them, except for a lack of memory: then the page would be incomplete.
/// </summary>
internal sealed unsafe partial class RecordingPlayer(IntPtr dc) : IRecordingTarget, IDisposable
{
    private const uint DibRgbColors = 0;
    private const uint SourceCopy = 0x00CC0020;
    private const uint StencilCopy = 0x00B8074A;
    private const uint PatternCopy = 0x00F00021;
    private const int ClipAnd = 1;
    private const int WhiteBrush = 0;
    private const int BlackPen = 7;
    private const int ErrorNotEnoughMemory = 8;
    private const int ErrorOutOfMemory = 14;

    private readonly IntPtr[] _objects = new IntPtr[PageRecording.MaxSlots + 1];

    public void SaveState() => _ = GdiNative.SaveDC(dc);

    public void RestoreState() => _ = GdiNative.RestoreDC(dc, -1);

    public void IntersectClip(int left, int top, int right, int bottom) => _ = GdiNative.IntersectClipRect(dc, left, top, right, bottom);

    public void SetFillMode(bool winding) => _ = SetPolyFillMode(dc, winding ? 2 : 1);

    public void SetStretchMode(bool smooth) => _ = SetStretchBltMode(dc, smooth ? 4 : 3);

    public void SetMiterLimit(int limit) => _ = SetMiterLimit(dc, limit, IntPtr.Zero);

    public void CreateBrush(int slot, uint color) => Keep(slot, CreateSolidBrush(color));

    public void CreatePen(int slot, RecordedPen pen)
    {
        if (pen.Style == 0)
        {
            Keep(slot, CreatePen(0, pen.Width, pen.Color));
            return;
        }

        var brush = new LogBrush { Color = pen.Color };
        var dashes = pen.Dashes.ToArray();
        fixed (uint* lengths = dashes)
        {
            Keep(slot, ExtCreatePen(pen.Style, (uint)pen.Width, &brush, (uint)dashes.Length, dashes.Length == 0 ? null : lengths));
        }
    }

    private void Keep(int slot, IntPtr created) =>
        _objects[slot] = created != IntPtr.Zero ? created : throw new InsufficientMemoryException("Windows konnte keinen Stift oder Pinsel anlegen.");

    public void Select(int slot) => _ = SelectObject(dc, _objects[slot]);

    public void SelectDefaultBrush() => _ = SelectObject(dc, GetStockObject(WhiteBrush));

    public void SelectDefaultPen() => _ = SelectObject(dc, GetStockObject(BlackPen));

    public void Delete(int slot)
    {
        _ = DeleteObject(_objects[slot]);
        _objects[slot] = IntPtr.Zero;
    }

    public void BeginPath() => _ = BeginPath(dc);

    public void EndPath() => _ = EndPath(dc);

    public void CloseFigure() => _ = CloseFigure(dc);

    public void MoveTo(int x, int y) => _ = MoveToEx(dc, x, y, IntPtr.Zero);

    public void LineTo(int x, int y) => _ = LineTo(dc, x, y);

    public void BezierTo(ReadOnlySpan<RecordedPoint> points)
    {
        fixed (RecordedPoint* first = points)
        {
            _ = PolyBezierTo(dc, first, (uint)points.Length);
        }
    }

    public void FillPath() => _ = FillPath(dc);

    public void StrokePath() => _ = StrokePath(dc);

    public void StrokeAndFillPath() => _ = StrokeAndFillPath(dc);

    public void WidenPath() => _ = WidenPath(dc);

    public void ClipToPath() => _ = SelectClipPath(dc, ClipAnd);

    public void FillRectangle(int x, int y, int width, int height) => _ = PatBlt(dc, x, y, width, height, PatternCopy);

    public void DrawBitmap(in RecordedBitmap bitmap, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> bits)
    {
        // The header is made here from checked numbers; nothing of the recorded one is passed on.
        var header = stackalloc byte[sizeof(BitmapInfoHeader) + (256 * 4)];
        *(BitmapInfoHeader*)header = new BitmapInfoHeader
        {
            Size = sizeof(BitmapInfoHeader),
            Width = bitmap.PixelWidth,
            Height = bitmap.PixelHeight,
            Planes = 1,
            BitCount = (short)bitmap.BitsPerPixel,
        };
        palette.CopyTo(new Span<byte>(header + sizeof(BitmapInfoHeader), 256 * 4));
        fixed (byte* data = bits)
        {
            var rows = StretchDIBits(
                dc, bitmap.X, bitmap.Y, bitmap.Width, bitmap.Height, bitmap.SourceX, bitmap.SourceY, bitmap.SourceWidth, bitmap.SourceHeight,
                data, header, DibRgbColors, bitmap.IsMask ? StencilCopy : SourceCopy);
            if (rows == 0 && Marshal.GetLastPInvokeError() is ErrorNotEnoughMemory or ErrorOutOfMemory)
            {
                throw new InsufficientMemoryException("Der Drucker hat ein Bild nicht angenommen.");
            }
        }
    }

    /// <summary>Deletes what the page has left behind. The caller has restored the state of the device context before.</summary>
    public void Dispose()
    {
        for (var slot = 0; slot < _objects.Length; slot++)
        {
            if (_objects[slot] != IntPtr.Zero)
            {
                Delete(slot);
            }
        }
    }

    [LibraryImport("gdi32")]
    private static partial int SetPolyFillMode(IntPtr hdc, int mode);

    [LibraryImport("gdi32")]
    private static partial int SetStretchBltMode(IntPtr hdc, int mode);

    [LibraryImport("gdi32")]
    private static partial int SetMiterLimit(IntPtr hdc, float limit, IntPtr previous);

    [LibraryImport("gdi32")]
    private static partial IntPtr CreateSolidBrush(uint color);

    [LibraryImport("gdi32")]
    private static partial IntPtr CreatePen(int style, int width, uint color);

    [LibraryImport("gdi32")]
    private static partial IntPtr ExtCreatePen(uint style, uint width, LogBrush* brush, uint dashCount, uint* dashes);

    [LibraryImport("gdi32")]
    private static partial IntPtr SelectObject(IntPtr hdc, IntPtr handle);

    [LibraryImport("gdi32")]
    private static partial IntPtr GetStockObject(int index);

    [LibraryImport("gdi32")]
    private static partial int DeleteObject(IntPtr handle);

    [LibraryImport("gdi32")]
    private static partial int BeginPath(IntPtr hdc);

    [LibraryImport("gdi32")]
    private static partial int EndPath(IntPtr hdc);

    [LibraryImport("gdi32")]
    private static partial int CloseFigure(IntPtr hdc);

    [LibraryImport("gdi32")]
    private static partial int MoveToEx(IntPtr hdc, int x, int y, IntPtr previous);

    [LibraryImport("gdi32")]
    private static partial int LineTo(IntPtr hdc, int x, int y);

    [LibraryImport("gdi32")]
    private static partial int PolyBezierTo(IntPtr hdc, RecordedPoint* points, uint count);

    [LibraryImport("gdi32")]
    private static partial int FillPath(IntPtr hdc);

    [LibraryImport("gdi32")]
    private static partial int StrokePath(IntPtr hdc);

    [LibraryImport("gdi32")]
    private static partial int StrokeAndFillPath(IntPtr hdc);

    [LibraryImport("gdi32")]
    private static partial int WidenPath(IntPtr hdc);

    [LibraryImport("gdi32")]
    private static partial int SelectClipPath(IntPtr hdc, int mode);

    [LibraryImport("gdi32")]
    private static partial int PatBlt(IntPtr hdc, int x, int y, int width, int height, uint operation);

    [LibraryImport("gdi32", SetLastError = true)]
    private static partial int StretchDIBits(
        IntPtr hdc, int x, int y, int width, int height, int sourceX, int sourceY, int sourceWidth, int sourceHeight, byte* bits, byte* header, uint usage, uint operation);

    [StructLayout(LayoutKind.Sequential)]
    private struct LogBrush
    {
        public uint Style;
        public uint Color;
        public nuint Hatch;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
    }
}
