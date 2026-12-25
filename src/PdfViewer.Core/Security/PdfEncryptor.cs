using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PdfViewer.Core.Security;

/// <summary>
/// Writes an encrypted copy of an unencrypted PDF (L4c, decisions 94 and 96). The input is a file PDFium wrote with
/// <c>FPDF_SaveAsCopy</c> (non-incremental): one classic cross-reference table, every object stored on its own. Every
/// object is read, its strings and stream data are encrypted with <see cref="IPdfEncryption"/> (except the /Contents of
/// signature dictionaries), /Length is set to the encrypted length, the /Encrypt dictionary is added as a new object and
/// a new cross-reference table and trailer (with /ID) are written.
/// <para>
/// PDFium copies structure objects of the original file as ordinary objects although its own table no longer uses them:
/// the old cross-reference stream (/Type /XRef), unused object streams (/Type /ObjStm) and the linearization dictionary
/// (/Linearized). They are left out (decision 96), but only if neither a remaining object nor the trailer refers to
/// them. Anything else (a cross-reference stream as the file's table, /Prev, an existing /Encrypt, a reference to a
/// left-out object) is refused with <see cref="PdfSyntaxException"/>: nothing is guessed, the caller writes nothing then.
/// </para>
/// <para>
/// The input comes from a worker process that a malicious file may have taken over (decision 172). Whatever it holds, the only
/// error is <see cref="PdfSyntaxException"/>, and memory and time stay in proportion to its size: object numbers are bounded, and
/// objects may not lie inside each other.
/// </para>
/// </summary>
public static class PdfEncryptor
{
    /// <summary>Highest object number (ISO 32000-1, Annex C): the table of the result has a line for every number up to it.</summary>
    private const int MaxObjectNumber = 8_388_607;

    private sealed record PdfObject(int Number, int Generation, PdfValue Value, byte[]? Stream)
    {
        /// <summary>A structure object of the original file that the cross-reference table no longer uses.</summary>
        public bool IsLeftover => Value is PdfDict d
            && (Stream is not null ? d["/Type"] is PdfName { Text: "/XRef" or "/ObjStm" } : d["/Linearized"] is not null);
    }

    /// <summary>Encrypts <paramref name="source"/> into <paramref name="target"/>.</summary>
    public static void Encrypt(byte[] source, Stream target, IPdfEncryption encryption, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(encryption);
        var (objects, trailer, version) = Read(source, cancellationToken);
        var rootRef = trailer["/Root"] as PdfRef ?? throw new PdfSyntaxException("Der Trailer hat keinen /Root-Eintrag.");
        var size = objects.Count == 0 ? 1 : objects.Max(o => o.Number) + 1;
        var encryptNumber = size;

        var offsets = new SortedDictionary<int, (long Offset, int Generation)>();
        using var output = new CountingStream(target);
        Write(output, $"%PDF-{(string.CompareOrdinal(version, "1.7") < 0 ? "1.7" : version)}\n");
        output.Write(new byte[] { (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n' });
        foreach (var obj in objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var value = EncryptValue(obj.Value, obj.Number, obj.Generation, encryption);
            if (obj.Number == rootRef.Number && value is PdfDict root && root["/Extensions"] is null && string.CompareOrdinal(version, "2.0") < 0)
            {
                // AES-256 for PDF 1.7 readers: Adobe extension level 8 (ISO 32000-2 is PDF 2.0).
                root.Set("/Extensions", new PdfDict(new()
                {
                    new("/ADBE", new PdfDict(new() { new("/BaseVersion", new PdfName("/1.7")), new("/ExtensionLevel", new PdfRaw("8")) })),
                }));
            }

            offsets[obj.Number] = (output.Position, obj.Generation);
            Write(output, $"{obj.Number} {obj.Generation} obj\n");
            if (obj.Stream is { } data)
            {
                var encrypted = encryption.Encrypt(data, obj.Number, obj.Generation);
                var dict = (PdfDict)value;
                dict.Set("/Length", new PdfRaw(encrypted.Length.ToString(CultureInfo.InvariantCulture)));
                Write(output, PdfWriter.ToText(dict) + "\nstream\r\n");
                output.Write(encrypted);
                Write(output, "\r\nendstream\nendobj\n");
            }
            else
            {
                Write(output, PdfWriter.ToText(value) + "\nendobj\n");
            }
        }

        offsets[encryptNumber] = (output.Position, 0);
        Write(output, $"{encryptNumber} 0 obj\n{PdfWriter.ToText(encryption.EncryptDictionary)}\nendobj\n");

        var xref = output.Position;
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"xref\n0 {encryptNumber + 1}\n");
        for (var n = 0; n <= encryptNumber; n++)
        {
            sb.Append(offsets.TryGetValue(n, out var entry)
                ? string.Create(CultureInfo.InvariantCulture, $"{entry.Offset:D10} {entry.Generation:D5} n\r\n")
                : "0000000000 65535 f\r\n");
        }

        var newTrailer = new PdfDict(new() { new("/Size", new PdfRaw((encryptNumber + 1).ToString(CultureInfo.InvariantCulture))), new("/Root", rootRef) });
        if (trailer["/Info"] is PdfRef info)
        {
            newTrailer.Set("/Info", info);
        }

        newTrailer.Set("/ID", encryption.DocumentId is { } fixedId
            ? new PdfArray(new() { new PdfString(fixedId), new PdfString(fixedId) })
            : trailer["/ID"] is PdfArray { Items.Count: 2 } id ? id : new PdfArray(new() { new PdfString(RandomNumberGenerator.GetBytes(16)), new PdfString(RandomNumberGenerator.GetBytes(16)) }));
        newTrailer.Set("/Encrypt", new PdfRef(encryptNumber, 0));
        sb.Append("trailer\n").Append(PdfWriter.ToText(newTrailer)).Append(CultureInfo.InvariantCulture, $"\nstartxref\n{xref}\n%%EOF\n");
        Write(output, sb.ToString());
    }

    /// <summary>A copy of the value with every string encrypted (the /Contents of a signature stays as it is).</summary>
    private static PdfValue EncryptValue(PdfValue value, int number, int generation, IPdfEncryption encryption) => value switch
    {
        PdfString s => new PdfString(encryption.Encrypt(s.Bytes, number, generation)),
        PdfArray a => new PdfArray(a.Items.Select(v => EncryptValue(v, number, generation, encryption)).ToList()),
        PdfDict d => new PdfDict(d.Entries.Select(e => new KeyValuePair<string, PdfValue>(
            e.Key,
            e.Key == "/Contents" && IsSignature(d) ? e.Value : EncryptValue(e.Value, number, generation, encryption))).ToList()),
        _ => value,
    };

    private static bool IsSignature(PdfDict d) =>
        d["/Type"] is PdfName { Text: "/Sig" or "/DocTimeStamp" } || d["/ByteRange"] is not null;

    private static (List<PdfObject> Objects, PdfDict Trailer, string Version) Read(byte[] source, CancellationToken cancellationToken)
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

        var startxref = LastIndexOf(source, "startxref"u8);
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

        var objects = new List<PdfObject>(entries.Count);
        long used = 0;
        foreach (var (number, (offset, generation)) in entries.OrderBy(e => e.Key))
        {
            cancellationToken.ThrowIfCancellationRequested();
            objects.Add(ReadObject(source, number, generation, (int)offset, entries, out var end));
            used += end - offset;
            if (used > source.Length)
            {
                throw new PdfSyntaxException("Objekte liegen ineinander."); // each would be a copy of the same bytes
            }
        }

        return (WithoutLeftovers(objects, trailer), trailer, version);
    }

    /// <summary>
    /// Leaves out the structure objects PDFium copied from the original file (<see cref="PdfObject.IsLeftover"/>);
    /// refuses the file if anything still refers to one of them.
    /// </summary>
    private static List<PdfObject> WithoutLeftovers(List<PdfObject> objects, PdfDict trailer)
    {
        var leftovers = objects.Where(o => o.IsLeftover).Select(o => o.Number).ToHashSet();
        if (leftovers.Count == 0)
        {
            return objects;
        }

        var kept = objects.Where(o => !leftovers.Contains(o.Number)).ToList();
        if (RefersTo(trailer, leftovers) || kept.Exists(o => RefersTo(o.Value, leftovers)))
        {
            throw new PdfSyntaxException("Ein Objekt- oder Querverweis-Stream der Datei wird noch verwendet.");
        }

        return kept;
    }

    private static bool RefersTo(PdfValue value, HashSet<int> numbers) => value switch
    {
        PdfRef r => numbers.Contains(r.Number),
        PdfArray a => a.Items.Exists(v => RefersTo(v, numbers)),
        PdfDict d => d.Entries.Exists(e => RefersTo(e.Value, numbers)),
        _ => false,
    };

    private static PdfObject ReadObject(byte[] source, int number, int generation, int offset, Dictionary<int, (long Offset, int Generation)> entries, out int end)
    {
        var parser = new PdfParser(source, offset);
        if (parser.ReadInt() != number || parser.ReadInt() != generation)
        {
            throw new PdfSyntaxException($"Objekt {number} steht nicht an der angegebenen Stelle.");
        }

        parser.Expect("obj");
        var value = parser.ReadValue();
        if (parser.PeekWord() == "stream")
        {
            if (value is not PdfDict dict)
            {
                throw new PdfSyntaxException($"Stream ohne Dictionary in Objekt {number}.");
            }

            parser.Expect("stream");
            var p = parser.Position;
            if (p < source.Length && source[p] == '\r')
            {
                p++;
            }

            if (p < source.Length && source[p] == '\n')
            {
                p++;
            }

            var length = dict["/Length"] switch
            {
                PdfRaw raw when int.TryParse(raw.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var l) => l,
                PdfRef r when entries.TryGetValue(r.Number, out var e) => ReadInteger(source, r.Number, e.Offset),
                _ => throw new PdfSyntaxException($"Stream ohne gültige Länge in Objekt {number}."),
            };
            if (length < 0 || length > source.Length - p)
            {
                throw new PdfSyntaxException($"Stream-Länge außerhalb der Datei in Objekt {number}.");
            }

            var data = source[p..(p + length)];
            parser.Position = p + length;
            parser.Expect("endstream");
            parser.Expect("endobj");
            end = parser.Position;
            return new PdfObject(number, generation, value, data);
        }

        parser.Expect("endobj");
        end = parser.Position;
        return new PdfObject(number, generation, value, null);
    }

    private static int ReadInteger(byte[] source, int number, long offset)
    {
        var parser = new PdfParser(source, checked((int)offset));
        parser.ReadInt();
        parser.ReadInt();
        parser.Expect("obj");
        return parser.ReadValue() is PdfRaw raw && int.TryParse(raw.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new PdfSyntaxException($"Objekt {number} ist keine Länge.");
    }

    private static int LastIndexOf(byte[] data, ReadOnlySpan<byte> pattern) => data.AsSpan().LastIndexOf(pattern);

    private static void Write(Stream stream, string text) => stream.Write(Encoding.Latin1.GetBytes(text));

    /// <summary>Counts the bytes written (offsets of the cross-reference table) without seeking the target.</summary>
    private sealed class CountingStream(Stream inner) : Stream
    {
        private long _position;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => _position;

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
            _position += count;
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            inner.Write(buffer);
            _position += buffer.Length;
        }

        protected override void Dispose(bool disposing)
        {
            // The caller owns the target stream: it is not disposed here.
            base.Dispose(disposing);
        }
    }
}
