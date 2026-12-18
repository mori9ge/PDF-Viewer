using System.Globalization;
using System.IO;
using System.Text;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Writes small test PDFs object by object with a classic cross-reference table. Objects are bytes (ASCII dictionaries,
/// binary stream data allowed), numbered in the order they are added; <see cref="Reserve"/> takes a number for an object
/// written later (e.g. the page tree before its pages).
/// </summary>
internal sealed class TestPdfWriter
{
    private readonly List<byte[]?> _objects = new();

    public static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    public int Add(string dictionary) => Add(Encoding.Latin1.GetBytes(dictionary));

    public int Add(byte[] content)
    {
        _objects.Add(content);
        return _objects.Count;
    }

    public int Reserve()
    {
        _objects.Add(null);
        return _objects.Count;
    }

    public void Set(int number, string dictionary) => _objects[number - 1] = Encoding.Latin1.GetBytes(dictionary);

    public void Set(int number, byte[] content) => _objects[number - 1] = content;

    /// <summary>A stream object with <paramref name="data"/> (Latin-1 bytes) and optional extra dictionary entries.</summary>
    public int Stream(string data, string extra = "") => Stream(Encoding.Latin1.GetBytes(data), extra);

    public int Stream(byte[] data, string extra = "") => Add(StreamObject(data, extra));

    public static byte[] StreamObject(byte[] data, string extra = "")
    {
        using var ms = new MemoryStream();
        var head = Encoding.Latin1.GetBytes($"<< /Length {data.Length} {extra}>>\nstream\n");
        ms.Write(head);
        ms.Write(data);
        ms.Write(Encoding.Latin1.GetBytes("\nendstream"));
        return ms.ToArray();
    }

    /// <summary>The file: header, all objects, xref table, trailer (<paramref name="trailerExtra"/> e.g. /Encrypt, /ID).</summary>
    public byte[] Build(int catalog, string trailerExtra = "")
    {
        using var ms = new MemoryStream();
        void Write(string s) => ms.Write(Encoding.Latin1.GetBytes(s));
        Write("%PDF-1.7\n");
        var offsets = new long[_objects.Count];
        for (var i = 0; i < _objects.Count; i++)
        {
            offsets[i] = ms.Position;
            Write($"{i + 1} 0 obj\n");
            ms.Write(_objects[i] ?? throw new InvalidOperationException($"object {i + 1} was reserved but never written"));
            Write("\nendobj\n");
        }

        var xref = ms.Position;
        Write($"xref\n0 {_objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            Write(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        }

        Write($"trailer\n<< /Size {_objects.Count + 1} /Root {catalog} 0 R {trailerExtra}>>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }

    /// <summary>A one-font document (Helvetica, WinAnsi) with one content stream per page, A4 portrait.</summary>
    public static byte[] SimpleDocument(params string[] pageContents)
    {
        var w = new TestPdfWriter();
        var font = w.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        var pages = w.Reserve();
        var kids = new List<int>();
        foreach (var content in pageContents)
        {
            var stream = w.Stream(content);
            kids.Add(w.Add($"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 {font} 0 R >> >> /Contents {stream} 0 R >>"));
        }

        w.Set(pages, $"<< /Type /Pages /Kids [{string.Join(" ", kids.Select(k => $"{k} 0 R"))}] /Count {kids.Count} >>");
        var catalog = w.Add($"<< /Type /Catalog /Pages {pages} 0 R >>");
        return w.Build(catalog);
    }
}
