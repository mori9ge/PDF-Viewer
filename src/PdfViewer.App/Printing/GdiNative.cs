using System.Runtime.InteropServices;

namespace PdfViewer.App.Printing;

/// <summary>The few GDI calls the print job needs on the printer DC (clip per page, raster bands, N-up frames).</summary>
internal static partial class GdiNative
{
    private const uint SrcCopy = 0x00CC0020;
    private const int DibRgbColors = 0;
    private const int NullBrush = 5;
    private const int PsSolid = 0;

    [LibraryImport("gdi32.dll")]
    public static partial int SaveDC(IntPtr hdc);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RestoreDC(IntPtr hdc, int savedDc);

    [LibraryImport("gdi32.dll")]
    public static partial int IntersectClipRect(IntPtr hdc, int left, int top, int right, int bottom);

    /// <summary>Sends a top-down 32-bit BGRA band to the device, stretched to the destination rectangle.</summary>
    public static unsafe void DrawBand(IntPtr hdc, int x, int y, int width, int height, byte[] pixels, int pixelWidth, int pixelHeight)
    {
        var header = new BitmapInfoHeader { Size = sizeof(BitmapInfoHeader), Width = pixelWidth, Height = -pixelHeight, Planes = 1, BitCount = 32 };
        fixed (byte* data = pixels)
        {
            if (StretchDIBits(hdc, x, y, width, height, 0, 0, pixelWidth, pixelHeight, (IntPtr)data, ref header, DibRgbColors, SrcCopy) == 0)
            {
                throw new InsufficientMemoryException("Der Drucker hat ein Bildband nicht angenommen.");
            }
        }
    }

    /// <summary>A thin frame (N-up), in device pixels.</summary>
    public static void DrawFrame(IntPtr hdc, int left, int top, int right, int bottom, int width)
    {
        var pen = CreatePen(PsSolid, Math.Max(1, width), 0x00505050);
        var oldPen = SelectObject(hdc, pen);
        var oldBrush = SelectObject(hdc, GetStockObject(NullBrush));
        try
        {
            _ = Rectangle(hdc, left, top, right, bottom);
        }
        finally
        {
            SelectObject(hdc, oldBrush);
            SelectObject(hdc, oldPen);
            DeleteObject(pen);
        }
    }

    [LibraryImport("gdi32.dll")]
    private static partial int StretchDIBits(IntPtr hdc, int xDest, int yDest, int destWidth, int destHeight, int xSrc, int ySrc, int srcWidth, int srcHeight, IntPtr bits, ref BitmapInfoHeader info, int usage, uint rop);

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr CreatePen(int style, int width, uint color);

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr SelectObject(IntPtr hdc, IntPtr obj);

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr GetStockObject(int index);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(IntPtr obj);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Rectangle(IntPtr hdc, int left, int top, int right, int bottom);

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
