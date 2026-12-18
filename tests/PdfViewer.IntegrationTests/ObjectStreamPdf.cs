using System.IO;
using System.IO.Compression;
using System.Text;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Builds a minimal PDF 1.5 whose catalog, page tree, page and font live in a Flate-compressed object stream
/// (/ObjStm) with a Flate-compressed cross-reference stream (/XRef), as modern producers write them.
/// </summary>
internal static class ObjectStreamPdf
{
    public static byte[] Create(string text)
    {
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        };

        // Object stream: header "objnum offset ..." followed by the objects.
        var body = new StringBuilder();
        var header = new StringBuilder();
        for (var i = 0; i < objects.Length; i++)
        {
            header.Append(i + 1).Append(' ').Append(body.Length).Append(' ');
            body.Append(objects[i]).Append('\n');
        }

        var objStmData = Deflate(Encoding.ASCII.GetBytes(header.ToString() + body));
        var content = Encoding.ASCII.GetBytes($"BT /F1 14 Tf 72 760 Td ({text}) Tj ET");

        using var pdf = new MemoryStream();
        void Write(string s) => pdf.Write(Encoding.ASCII.GetBytes(s));
        Write("%PDF-1.5\n%âã\n");
        var offset5 = pdf.Position;
        Write($"5 0 obj\n<< /Length {content.Length} >>\nstream\n");
        pdf.Write(content);
        Write("\nendstream\nendobj\n");
        var offset6 = pdf.Position;
        Write($"6 0 obj\n<< /Type /ObjStm /N {objects.Length} /First {header.Length} /Filter /FlateDecode /Length {objStmData.Length} >>\nstream\n");
        pdf.Write(objStmData);
        Write("\nendstream\nendobj\n");
        var offset7 = pdf.Position;

        // Cross-reference stream, entries of 1 + 4 + 2 bytes: type, field 2, field 3.
        var xref = new MemoryStream();
        void Entry(byte type, long f2, int f3)
        {
            xref.WriteByte(type);
            for (var b = 3; b >= 0; b--)
            {
                xref.WriteByte((byte)(f2 >> (8 * b)));
            }

            xref.WriteByte((byte)(f3 >> 8));
            xref.WriteByte((byte)f3);
        }

        Entry(0, 0, 0xFFFF);
        for (var i = 0; i < objects.Length; i++)
        {
            Entry(2, 6, i); // compressed: in object stream 6 at index i
        }

        Entry(1, offset5, 0);
        Entry(1, offset6, 0);
        Entry(1, offset7, 0);
        var xrefData = Deflate(xref.ToArray());
        Write($"7 0 obj\n<< /Type /XRef /Size 8 /W [1 4 2] /Root 1 0 R /Filter /FlateDecode /Length {xrefData.Length} >>\nstream\n");
        pdf.Write(xrefData);
        Write($"\nendstream\nendobj\nstartxref\n{offset7}\n%%EOF\n");
        return pdf.ToArray();
    }

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var z = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(data);
        }

        return output.ToArray();
    }
}
