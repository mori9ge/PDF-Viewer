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
    /// <summary>Encrypts <paramref name="source"/> into <paramref name="target"/>.</summary>
    public static void Encrypt(byte[] source, Stream target, IPdfEncryption encryption, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(encryption);
        var (all, trailer, version) = PdfObjects.Read(source, cancellationToken);
        var objects = WithoutLeftovers(all, trailer);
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

    private static void Write(Stream stream, string text) => stream.Write(Encoding.Latin1.GetBytes(text));
}
