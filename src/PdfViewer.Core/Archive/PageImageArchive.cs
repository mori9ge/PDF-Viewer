using System.Globalization;
using System.Text;
using PdfViewer.Core.Security;

namespace PdfViewer.Core.Archive;

/// <summary>
/// A PDF/A-2b file whose pages are pictures: the way out for documents that cannot be converted faithfully (decision 191). The pictures are
/// stored without loss. Text, links, comments and everything else of the original are gone, except for title and author.
/// </summary>
public sealed class PageImageArchive
{
    /// <summary>Good enough to read small print and to run a text recognition later.</summary>
    public const double Dpi = 300;

    /// <summary>Most pixels of a page; larger pages get fewer dots per inch.</summary>
    public const long MaxPixels = 40_000_000;

    private const double MinSide = 3;
    private const double MaxSide = 14400;

    private readonly PdfGraph _graph = new();
    private readonly PdfArray _pages = new(new());
    private readonly PdfRef _tree;
    private readonly PdfDict _treeDict;

    public PageImageArchive()
    {
        _treeDict = PdfGraph.NewDict(("/Type", new PdfName("/Pages")));
        _tree = _graph.Add(_treeDict);
    }

    /// <summary>The pixels of a page picture.</summary>
    public static (int Width, int Height) PixelsFor(SizeD page)
    {
        var (width, height) = (Math.Max(1, page.Width), Math.Max(1, page.Height));
        var scale = Math.Min(Dpi / 72, Math.Sqrt(MaxPixels / (width * height)));
        return ((int)Math.Max(1, Math.Round(width * scale)), (int)Math.Max(1, Math.Round(height * scale)));
    }

    /// <summary>Adds a page. Sizes PDF/A does not allow are brought to the nearest allowed one, with the same proportions as far as possible.</summary>
    /// <param name="bgra">The picture, four bytes for each pixel, rows without gaps, from top to bottom.</param>
    public void Add(SizeD page, ReadOnlySpan<byte> bgra, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(bgra.Length, checked(width * height * 4));
        var scale = Math.Min(1, MaxSide / Math.Max(page.Width, page.Height));
        var (w, h) = (Math.Max(MinSide, page.Width * scale), Math.Max(MinSide, page.Height * scale));

        var isGray = true;
        for (var i = 0; i < bgra.Length && isGray; i += 4)
        {
            isGray = bgra[i] == bgra[i + 1] && bgra[i] == bgra[i + 2];
        }

        var colors = isGray ? 1 : 3;
        var picture = _graph.Add(
            PdfGraph.NewDict(
                ("/Type", new PdfName("/XObject")),
                ("/Subtype", new PdfName("/Image")),
                ("/Width", PdfGraph.Raw(width)),
                ("/Height", PdfGraph.Raw(height)),
                ("/ColorSpace", new PdfName(isGray ? "/DeviceGray" : "/DeviceRGB")),
                ("/BitsPerComponent", PdfGraph.Raw(8)),
                ("/Filter", new PdfName("/FlateDecode")),
                ("/DecodeParms", PdfGraph.NewDict(("/Predictor", PdfGraph.Raw(15)), ("/Colors", PdfGraph.Raw(colors)), ("/BitsPerComponent", PdfGraph.Raw(8)), ("/Columns", PdfGraph.Raw(width))))),
            StreamCodec.Deflate(Rows(bgra, width, height, colors)));
        var content = _graph.AddStream(PdfGraph.NewDict(), Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"q {w:0.###} 0 0 {h:0.###} 0 0 cm /P Do Q")));
        _pages.Items.Add(_graph.Add(PdfGraph.NewDict(
            ("/Type", new PdfName("/Page")),
            ("/Parent", _tree),
            ("/MediaBox", PdfGraph.NewArray(PdfGraph.Raw(0), PdfGraph.Raw(0), PdfGraph.Raw(w), PdfGraph.Raw(h))),
            ("/Resources", PdfGraph.NewDict(("/XObject", PdfGraph.NewDict(("/P", picture))))),
            ("/Contents", content))));
    }

    /// <summary>Each row as the difference to the one above: white paper and straight edges become almost nothing.</summary>
    private static byte[] Rows(ReadOnlySpan<byte> bgra, int width, int height, int colors)
    {
        var row = (width * colors) + 1;
        var result = new byte[checked(row * height)];
        for (var y = 0; y < height; y++)
        {
            var target = y * row;
            result[target++] = 2; // PNG "up"
            for (var x = 0; x < width; x++)
            {
                var at = 4 * ((y * width) + x);
                for (var c = 0; c < colors; c++)
                {
                    var above = y == 0 ? 0 : bgra[at - (4 * width) + 2 - c];
                    result[target++] = (byte)(bgra[at + 2 - c] - above);
                }
            }
        }

        return result;
    }

    /// <summary>Writes the file.</summary>
    /// <param name="source">The document the pictures show; its title, author and dates are taken over. Null: none.</param>
    public void Write(Stream target, byte[]? source, DateTimeOffset now, byte[] documentId, CancellationToken cancellationToken)
    {
        _treeDict.Set("/Kids", _pages);
        _treeDict.Set("/Count", PdfGraph.Raw(_pages.Items.Count));
        var catalog = PdfGraph.NewDict(("/Type", new PdfName("/Catalog")), ("/Pages", _tree));
        _graph.Trailer.Set("/Root", _graph.Add(catalog));
        ArchiveConverter.WriteMarking(_graph, catalog, source is null ? null : Original(source, cancellationToken), now);
        _graph.Write(target, documentId, cancellationToken);
    }

    private static PdfGraph? Original(byte[] source, CancellationToken cancellationToken)
    {
        try
        {
            return PdfGraph.Read(source, cancellationToken);
        }
        catch (PdfSyntaxException)
        {
            return null;
        }
    }
}
