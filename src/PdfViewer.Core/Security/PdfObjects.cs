using System.Globalization;

namespace PdfViewer.Core.Security;

/// <summary>An indirect object of a file; <paramref name="Stream"/> are the raw (still filtered) bytes of a stream.</summary>
internal sealed record PdfObject(int Number, int Generation, PdfValue Value, byte[]? Stream)
{
    /// <summary>A structure object of the original file that the cross-reference table no longer uses.</summary>
    public bool IsLeftover => Value is PdfDict d
        && (Stream is not null ? d["/Type"] is PdfName { Text: "/XRef" or "/ObjStm" } : d["/Linearized"] is not null);
}

/// <summary>
/// Reads every object of a file PDFium has just written (<see cref="PdfFileTable"/>), for the two writers that go through a whole file:
/// <see cref="PdfEncryptor"/> and the conversion to PDF/A. Whatever the bytes hold, the only error is <see cref="PdfSyntaxException"/>, and
/// memory and time stay in proportion to their number.
/// </summary>
internal static class PdfObjects
{
    /// <summary>All objects in ascending order of their numbers, <see cref="PdfObject.IsLeftover">leftovers</see> included.</summary>
    public static (List<PdfObject> Objects, PdfDict Trailer, string Version) Read(byte[] source, CancellationToken cancellationToken)
    {
        var (entries, trailer, version) = PdfFileTable.Read(source);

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

        return (objects, trailer, version);
    }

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
}

/// <summary>Counts the bytes written (offsets of the cross-reference table) without seeking the target.</summary>
internal sealed class CountingStream(Stream inner) : Stream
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
