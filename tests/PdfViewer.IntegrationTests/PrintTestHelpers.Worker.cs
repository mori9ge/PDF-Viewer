using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using PdfViewer.App.Printing;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Sandbox;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.IntegrationTests;

/// <summary>Printing through the worker (decision 174): its recordings drawn into a bitmap, its bands, and the way before for comparison.</summary>
internal static partial class PrintTestHelpers
{
    /// <summary>The file the print worker keeps in its memory, put together in the same way.</summary>
    public static byte[] Assemble(DocumentSession session, IReadOnlyList<PageRef> pages, bool annotations)
    {
        using var stream = new MemoryStream();
        new PdfiumAssembler(session.Sources).Assemble(pages, PrintAssembly.OptionsFor(session, annotations), stream, null, CancellationToken.None);
        return stream.ToArray();
    }

    public static DirectPrintDocument OpenDirectly(DocumentSession session, IReadOnlyList<PageRef> pages, bool annotations) =>
        DirectPrintDocument.Open(Assemble(session, pages, annotations));

    /// <summary>Rows of a page as the worker renders them.</summary>
    public static byte[] Band(SandboxedPrint print, int page, int width, int height, int quarterTurns, int top, int rows, bool annotations, bool grayscale)
    {
        var pixels = new byte[width * rows * 4];
        print.RenderBand(page, width, height, quarterTurns, top, rows, annotations, grayscale, memory => Marshal.Copy(memory, pixels, 0, pixels.Length));
        return pixels;
    }

    /// <summary>The recording drawn as the app draws it on a printer, but into a white bitmap (BGRA).</summary>
    public static byte[] Draw(PageRecording recording, int width, int height)
    {
        const uint whiteness = 0x00FF0062;
        var memory = CreateCompatibleDC(IntPtr.Zero);
        var header = new BitmapInfoHeader { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        var dib = CreateDIBSection(memory, ref header, 0, out var bits, IntPtr.Zero, 0);
        var old = SelectObject(memory, dib);
        try
        {
            PatBlt(memory, 0, 0, width, height, whiteness);
            using (var player = new RecordingPlayer(memory))
            {
                recording.Play(player, CancellationToken.None);
            }

            var pixels = new byte[width * height * 4];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            return pixels;
        }
        finally
        {
            SelectObject(memory, old);
            DeleteObject(dib);
            DeleteDC(memory);
        }
    }

    /// <summary>
    /// Two pages with what is hard to print: fonts that are not embedded, clip paths, clipped text, dashes (a line after a shape, too), turned pictures, masks, outlines,
    /// a pattern, a gradient, half-transparent areas and lines. The second one is turned (/Rotate 90).
    /// </summary>
    public static byte[] DifficultPages(string? content = null)
    {
        var picture = new StringBuilder();
        for (var i = 0; i < 64; i++)
        {
            picture.Append(i % 8 < 4 == i / 8 < 4 ? "FF2000" : "20C0FF");
        }

        var writer = new TestPdfWriter();
        var tree = writer.Reserve();
        var fonts = $"/F1 {writer.Add("<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>")} 0 R/F2 {writer.Add("<</Type/Font/Subtype/TrueType/BaseFont/Calibri/Encoding/WinAnsiEncoding>>")} 0 R";
        var image = writer.Stream(picture + ">", "/Type/XObject/Subtype/Image/Width 8/Height 8/BitsPerComponent 8/ColorSpace/DeviceRGB/Filter/ASCIIHexDecode");
        var stencil = writer.Stream("AA55F00FAA5533CC>", "/Type/XObject/Subtype/Image/ImageMask true/Width 8/Height 8/BitsPerComponent 1/Filter/ASCIIHexDecode");
        var pattern = writer.Stream("1 .5 0 rg 0 0 10 10 re f 0 .5 .5 rg 10 10 10 10 re f", "/PatternType 1/PaintType 1/TilingType 1/BBox[0 0 20 20]/XStep 20/YStep 20/Resources<<>>");
        var resources = $"<</Font<<{fonts}>>/ExtGState<</GS1<</ca .5/CA .5>>>>/XObject<</Im1 {image} 0 R/Im3 {stencil} 0 R>>/Pattern<</P1 {pattern} 0 R>>"
            + "/Shading<</Sh1<</ShadingType 2/ColorSpace/DeviceRGB/Coords[300 0 500 0]/Function<</FunctionType 2/Domain[0 1]/C0[1 0 0]/C1[0 0 1]/N 1>>/Extend[true true]>>>>>>";
        var text = "BT /F1 24 Tf 50 780 Td (Nicht eingebettet) Tj ET BT /F2 14 Tf 50 750 Td (Gr\\374\\337e in Calibri) Tj ET "
            + "q 1 0 0 RG 3 w [12 6] 0 d 50 730 m 400 730 l S Q q 0 0 1 RG 2 w [8 4 2 4] 0 d 50 690 200 30 re S 4 w 420 640 m 560 720 l S Q "
            + "q 300 640 m 300 690 380 690 380 640 c 380 590 300 590 300 640 c W n .8 .2 .2 rg 290 580 100 60 re f 0 g BT /F1 12 Tf 295 625 Td (geclippter Text hier) Tj ET Q "
            + "q 80 0 0 80 50 500 cm /Im1 Do Q q 56 56 -56 56 420 500 cm /Im1 Do Q "
            + "q 0 0 0 rg 0 1 0 RG .5 w BT 2 Tr /F1 40 Tf 300 330 Td (Umriss) Tj ET Q "
            + "q BT 7 Tr /F1 60 Tf 50 260 Td (CLIP) Tj ET 1 0 0 rg 50 255 90 60 re f 0 0 1 rg 140 255 100 60 re f Q "
            + "q 0 0 0 RG 0 w 50 240 m 500 240 l S 10 M 0 j 4 w 300 200 m 350 235 l 400 200 l S Q ";
        var more = "q /Pattern cs /P1 scn 50 380 200 100 re f Q q 300 380 200 100 re W n /Sh1 sh Q q 0 0 .8 rg 80 0 0 80 250 500 cm /Im3 Do Q "
            + "q 0 .5 0 rg /GS1 gs 60 600 200 70 re f Q q 1 0 1 RG 5 w 1 J 1 j /GS1 gs 50 340 m 150 370 l 250 340 l S Q ";
        var pages = new[] { (content ?? text, string.Empty), (content ?? (text + more), "/Rotate 90") }.Select(page =>
            writer.Add($"<</Type/Page/Parent {tree} 0 R/MediaBox[0 0 595 842]{page.Item2}/Contents {writer.Stream(page.Item1)} 0 R/Resources {resources}>>")).ToList();
        writer.Set(tree, $"<</Type/Pages/Kids[{string.Join(' ', pages.Select(p => $"{p} 0 R"))}]/Count {pages.Count}>>");
        return writer.Build(writer.Add($"<</Type/Catalog/Pages {tree} 0 R>>"));
    }

    /// <summary>Counts what a recording draws.</summary>
    public sealed class CountingTarget : IRecordingTarget
    {
        public int Paths { get; private set; }

        public int Bitmaps { get; private set; }

        public int Lines { get; private set; }

        /// <summary>The largest coordinates of lines and curves.</summary>
        public int Right { get; private set; }

        public int Bottom { get; private set; }

        private void Reach(int x, int y) => (Right, Bottom) = (Math.Max(Right, x), Math.Max(Bottom, y));

        public void SaveState()
        {
        }

        public void RestoreState()
        {
        }

        public void IntersectClip(int left, int top, int right, int bottom)
        {
        }

        public void SetFillMode(bool winding)
        {
        }

        public void SetStretchMode(bool smooth)
        {
        }

        public void SetMiterLimit(int limit)
        {
        }

        public void CreateBrush(int slot, uint color)
        {
        }

        public void CreatePen(int slot, RecordedPen pen) => Assert.Empty(pen.Dashes);

        public void Select(int slot)
        {
        }

        public void SelectDefaultBrush()
        {
        }

        public void SelectDefaultPen()
        {
        }

        public void Delete(int slot)
        {
        }

        public void BeginPath() => Paths++;

        public void EndPath()
        {
        }

        public void CloseFigure()
        {
        }

        public void MoveTo(int x, int y) => Reach(x, y);

        public void LineTo(int x, int y)
        {
            Lines++;
            Reach(x, y);
        }

        public void BezierTo(ReadOnlySpan<RecordedPoint> points) => Reach(points[^1].X, points[^1].Y);

        public void FillPath()
        {
        }

        public void StrokePath()
        {
        }

        public void StrokeAndFillPath()
        {
        }

        public void WidenPath()
        {
        }

        public void ClipToPath()
        {
        }

        public void FillRectangle(int x, int y, int width, int height)
        {
        }

        public void DrawBitmap(in RecordedBitmap bitmap, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> bits) => Bitmaps++;
    }
}
