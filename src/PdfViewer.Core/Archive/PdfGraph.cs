using System.Globalization;
using System.Text;
using PdfViewer.Core.Security;

namespace PdfViewer.Core.Archive;

/// <summary>
/// The objects of a file PDFium has just written, to be changed and written again (conversion to PDF/A, decision 190). Names are kept in
/// one spelling (<see cref="Normalize(string)"/>), so "/#4aavaScript" is found like "/JavaScript". Written is only what the
/// catalog and the document information still refer to.
/// </summary>
internal sealed class PdfGraph
{
    private const int MaxChain = 32;

    private readonly Dictionary<int, PdfObject> _objects = new();
    private int _next = 1;

    /// <summary>An empty document (pages made of pictures).</summary>
    public PdfGraph() => Trailer = new PdfDict(new());

    private PdfGraph(PdfDict trailer) => Trailer = trailer;

    public PdfDict Trailer { get; }

    /// <summary>Every object, in no particular order. Objects may be changed meanwhile, but not added.</summary>
    public IEnumerable<PdfObject> Objects => _objects.Values;

    /// <exception cref="PdfSyntaxException">The file is not in the form PDFium writes.</exception>
    public static PdfGraph Read(byte[] source, CancellationToken cancellationToken)
    {
        var (objects, trailer, _) = PdfObjects.Read(source, cancellationToken);
        var graph = new PdfGraph((PdfDict)Normalize(trailer));
        foreach (var o in objects)
        {
            graph._objects.Add(o.Number, o with { Generation = 0, Value = Normalize(o.Value) });
            graph._next = Math.Max(graph._next, o.Number + 1);
        }

        return graph;
    }

    // ---------------------------------------------------------------- reading

    /// <summary>The object a reference names, or null.</summary>
    public PdfObject? Find(PdfValue? value)
    {
        PdfObject? found = null;
        for (var i = 0; i < MaxChain && value is PdfRef r; i++)
        {
            if (!_objects.TryGetValue(r.Number, out found))
            {
                return null;
            }

            value = found.Value;
        }

        return value is PdfRef ? null : found;
    }

    /// <summary>The value itself, with references followed; null for a missing object and for the null object.</summary>
    public PdfValue? Resolve(PdfValue? value)
    {
        var result = value is PdfRef ? Find(value)?.Value : value;
        return result is PdfRaw { Text: "null" } ? null : result;
    }

    public PdfDict? Dict(PdfValue? value) => Resolve(value) as PdfDict;

    public PdfArray? Array(PdfValue? value) => Resolve(value) as PdfArray;

    /// <summary>A name with its slash, or null.</summary>
    public string? Name(PdfValue? value) => (Resolve(value) as PdfName)?.Text;

    public double? Number(PdfValue? value) => Resolve(value) is PdfRaw raw ? ParseNumber(raw.Text) : null;

    public int? Integer(PdfValue? value) => Number(value) is { } n && Math.Abs(n) <= int.MaxValue ? (int)n : null;

    public bool IsTrue(PdfValue? value) => Resolve(value) is PdfRaw { Text: "true" };

    /// <summary>The stream a reference names, or null.</summary>
    public PdfObject? Stream(PdfValue? value) => Find(value) is { Stream: not null, Value: PdfDict } o ? o : null;

    public double[]? Numbers(PdfValue? value, int count)
    {
        if (Array(value) is not { } array || array.Items.Count < count)
        {
            return null;
        }

        var result = new double[count];
        for (var i = 0; i < count; i++)
        {
            if (Number(array.Items[i]) is not { } n)
            {
                return null;
            }

            result[i] = n;
        }

        return result;
    }

    public static double? ParseNumber(string text) =>
        double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : null;

    public static PdfRaw Raw(double value) => new(value.ToString("0.#####", CultureInfo.InvariantCulture));

    public static PdfRaw Raw(int value) => new(value.ToString(CultureInfo.InvariantCulture));

    public static PdfDict NewDict(params (string Key, PdfValue Value)[] entries) =>
        new(entries.Select(e => new KeyValuePair<string, PdfValue>(e.Key, e.Value)).ToList());

    public static PdfArray NewArray(params PdfValue[] items) => new(items.ToList());

    // ---------------------------------------------------------------- changing

    public PdfRef Add(PdfValue value, byte[]? stream = null)
    {
        var number = _next++;
        _objects.Add(number, new PdfObject(number, 0, value, stream));
        return new PdfRef(number, 0);
    }

    /// <summary>A new stream, compressed.</summary>
    public PdfRef AddStream(PdfDict dictionary, byte[] data)
    {
        dictionary.Set("/Filter", new PdfName("/FlateDecode"));
        return Add(dictionary, StreamCodec.Deflate(data));
    }

    public void Replace(int number, PdfValue value, byte[]? stream) => _objects[number] = new PdfObject(number, 0, value, stream);

    // ---------------------------------------------------------------- writing

    /// <summary>Writes the file: header with binary comment, objects, one cross-reference table, trailer with /ID, nothing after %%EOF.</summary>
    public void Write(Stream target, byte[] documentId, CancellationToken cancellationToken)
    {
        var used = Reachable();
        using var output = new CountingStream(target);
        Write(output, "%PDF-1.7\n");
        output.Write(new byte[] { (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n' });

        // Numbered anew: no gaps, and a table that begins with the one free entry.
        var numbers = new Dictionary<int, int>(used.Count);
        foreach (var number in used)
        {
            numbers.Add(number, numbers.Count + 1);
        }

        var offsets = new long[used.Count];
        for (var i = 0; i < used.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var o = _objects[used[i]];
            offsets[i] = output.Position;
            var value = Renumber(o.Value, numbers);
            Write(output, string.Create(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n"));
            if (o.Stream is { } data)
            {
                var dictionary = value as PdfDict ?? throw new PdfSyntaxException("Stream ohne Dictionary.");
                dictionary.Set("/Length", Raw(data.Length));
                Write(output, PdfWriter.ToText(dictionary) + "\nstream\r\n");
                output.Write(data);
                Write(output, "\r\nendstream\nendobj\n");
            }
            else
            {
                Write(output, PdfWriter.ToText(value) + "\nendobj\n");
            }
        }

        var xref = output.Position;
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"xref\n0 {used.Count + 1}\n0000000000 65535 f\r\n");
        foreach (var offset in offsets)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n\r\n");
        }

        var trailer = NewDict(("/Size", Raw(used.Count + 1)), ("/Root", Trailer["/Root"] ?? throw new PdfSyntaxException("Der Trailer hat keinen /Root-Eintrag.")));
        if (Trailer["/Info"] is { } info)
        {
            trailer.Set("/Info", info);
        }

        trailer.Set("/ID", NewArray(new PdfString(documentId), new PdfString(documentId)));
        sb.Append("trailer\n").Append(PdfWriter.ToText(Renumber(trailer, numbers))).Append(CultureInfo.InvariantCulture, $"\nstartxref\n{xref}\n%%EOF\n");
        Write(output, sb.ToString());
    }

    /// <summary>The numbers of all objects the trailer leads to, ascending.</summary>
    public List<int> Reachable()
    {
        var found = new HashSet<int>();
        var open = new Stack<PdfValue>();
        foreach (var key in new[] { "/Root", "/Info" })
        {
            if (Trailer[key] is { } value)
            {
                open.Push(value);
            }
        }

        while (open.TryPop(out var value))
        {
            switch (value)
            {
                case PdfRef r when _objects.TryGetValue(r.Number, out var o) && found.Add(r.Number):
                    open.Push(o.Value);
                    break;
                case PdfArray a:
                    a.Items.ForEach(open.Push);
                    break;
                case PdfDict d:
                    d.Entries.ForEach(e => open.Push(e.Value));
                    break;
            }
        }

        return found.Order().ToList();
    }

    /// <summary>The value with the new numbers; a reference to an object that is not there is the null object (ISO 32000-1, 7.3.10).</summary>
    private static PdfValue Renumber(PdfValue value, Dictionary<int, int> numbers) => value switch
    {
        PdfRef r => numbers.TryGetValue(r.Number, out var number) ? new PdfRef(number, 0) : new PdfRaw("null"),
        PdfArray a => new PdfArray(a.Items.ConvertAll(v => Renumber(v, numbers))),
        PdfDict d => new PdfDict(d.Entries.ConvertAll(e => new KeyValuePair<string, PdfValue>(e.Key, Renumber(e.Value, numbers)))),
        _ => value,
    };

    private static void Write(Stream stream, string text) => stream.Write(Encoding.Latin1.GetBytes(text));

    // ---------------------------------------------------------------- names

    private static PdfValue Normalize(PdfValue value) => value switch
    {
        PdfName n => n.Text.Contains('#', StringComparison.Ordinal) ? new PdfName(Normalize(n.Text)) : n,
        PdfArray a => new PdfArray(a.Items.ConvertAll(Normalize)),
        PdfDict d => new PdfDict(d.Entries.ConvertAll(e => new KeyValuePair<string, PdfValue>(Normalize(e.Key), Normalize(e.Value)))),
        _ => value,
    };

    /// <summary>One spelling for a name: only what has to be escaped is.</summary>
    public static string Normalize(string name) => name.Contains('#', StringComparison.Ordinal) ? Encode(Decode(name)) : name;

    /// <summary>The characters of a name (without the slash), one for each byte.</summary>
    public static string Decode(string name)
    {
        var sb = new StringBuilder(name.Length);
        for (var i = name.StartsWith('/') ? 1 : 0; i < name.Length; i++)
        {
            if (name[i] == '#' && i + 2 < name.Length && byte.TryParse(name.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var b))
            {
                sb.Append((char)b);
                i += 2;
            }
            else
            {
                sb.Append(name[i]);
            }
        }

        return sb.ToString();
    }

    /// <summary>A name with its slash from characters that stand for one byte each.</summary>
    public static string Encode(string characters)
    {
        var sb = new StringBuilder("/", characters.Length + 1);
        foreach (var c in characters)
        {
            if (c is > ' ' and < (char)127 && c != '#' && !PdfParser.IsDelimiter((byte)c))
            {
                sb.Append(c);
            }
            else
            {
                sb.Append(CultureInfo.InvariantCulture, $"#{(int)c & 0xFF:X2}");
            }
        }

        return sb.ToString();
    }
}
