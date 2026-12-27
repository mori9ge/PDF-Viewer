using System.Globalization;
using System.Text;

namespace PdfViewer.Core.Security;

/// <summary>
/// The cross-reference table and trailer of a file PDFium has just written (<c>FPDF_SaveAsCopy</c>, non-incremental): one classic
/// table, every object stored on its own. Anything else is refused with <see cref="PdfSyntaxException"/>; whatever the bytes hold,
/// memory and time stay in proportion to their number.
/// </summary>
internal sealed record PdfFileTable(Dictionary<int, (long Offset, int Generation)> Entries, PdfDict Trailer, string Version)
{
    /// <summary>Highest object number (ISO 32000-1, Annex C).</summary>
    public const int MaxObjectNumber = 8_388_607;

    public static PdfFileTable Read(byte[] source)
    {
        if (source.Length < 16 || Encoding.Latin1.GetString(source, 0, 5) != "%PDF-")
        {
            throw new PdfSyntaxException("Die Datei ist kein PDF.");
        }

        var version = Encoding.Latin1.GetString(source, 5, 3);
        if (!char.IsAsciiDigit(version[0]) || version[1] != '.' || !char.IsAsciiDigit(version[2]))
        {
            throw new PdfSyntaxException("Unbekannte PDF-Version.");
        }

        var startxref = source.AsSpan().LastIndexOf("startxref"u8);
        if (startxref < 0)
        {
            throw new PdfSyntaxException("„startxref“ fehlt.");
        }

        var parser = new PdfParser(source, startxref + 9);
        var xrefOffset = parser.ReadInt();
        if (xrefOffset <= 0 || xrefOffset >= source.Length)
        {
            throw new PdfSyntaxException("Ungültiger Verweis auf die Querverweistabelle.");
        }

        parser.Position = xrefOffset;
        if (parser.ReadWord() != "xref")
        {
            throw new PdfSyntaxException("Querverweis-Streams werden nicht unterstützt (nur Dateien, die PDFium geschrieben hat).");
        }

        var entries = new Dictionary<int, (long Offset, int Generation)>();
        while (true)
        {
            var word = parser.PeekWord();
            if (word == "trailer")
            {
                parser.ReadWord();
                break;
            }

            var first = parser.ReadInt();
            var count = parser.ReadInt();
            for (var i = 0; i < count; i++)
            {
                var isOffset = long.TryParse(parser.ReadWord(), NumberStyles.None, CultureInfo.InvariantCulture, out var offset);
                var generation = parser.ReadInt();
                var kind = parser.ReadWord();
                var number = (long)first + i;
                if (kind == "n" && number > 0)
                {
                    if (!isOffset || offset >= source.Length || number > MaxObjectNumber)
                    {
                        throw new PdfSyntaxException("Ungültiger Eintrag in der Querverweistabelle.");
                    }

                    entries[(int)number] = (offset, generation);
                }
                else if (kind is not ("n" or "f"))
                {
                    throw new PdfSyntaxException("Ungültiger Eintrag in der Querverweistabelle.");
                }
            }
        }

        if (parser.ReadValue() is not PdfDict trailer)
        {
            throw new PdfSyntaxException("Der Trailer ist kein Dictionary.");
        }

        if (trailer["/Prev"] is not null || trailer["/XRefStm"] is not null)
        {
            throw new PdfSyntaxException("Inkrementell gespeicherte Dateien werden nicht unterstützt.");
        }

        if (trailer["/Encrypt"] is not null)
        {
            throw new PdfSyntaxException("Die Datei ist bereits verschlüsselt.");
        }
        return new PdfFileTable(entries, trailer, version);
    }

    /// <summary>The value of an object and where its value ends; a stream keeps only its dictionary.</summary>
    public (PdfValue Value, int Start, int End) ReadObject(byte[] source, PdfRef reference)
    {
        if (!Entries.TryGetValue(reference.Number, out var entry))
        {
            throw new PdfSyntaxException($"Objekt {reference.Number} fehlt.");
        }

        var parser = new PdfParser(source, (int)entry.Offset);
        if (parser.ReadInt() != reference.Number)
        {
            throw new PdfSyntaxException($"Objekt {reference.Number} steht nicht an der angegebenen Stelle.");
        }

        parser.ReadInt();
        parser.Expect("obj");
        var start = parser.Position;
        return (parser.ReadValue(), start, parser.Position);
    }
}
