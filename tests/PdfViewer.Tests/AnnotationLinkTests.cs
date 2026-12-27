using System.Globalization;
using System.Text;
using PdfViewer.Core.Security;

namespace PdfViewer.Tests;

/// <summary>References put into a finished file in place of placeholders (decision 187): only those bytes change, and nothing broken gets through.</summary>
public sealed class AnnotationLinkTests
{
    private static readonly AnnotationLink Link = new(0, 1, "PdfViewerLink0123456789ABCDEF01234567");

    /// <summary>Two pages in a nested tree; the second one has the annotations.</summary>
    private static byte[] Build(string annots = "[4 0 R 5 0 R]", string? answer = null, string kids = "[6 0 R]")
    {
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 7 0 R] /Count 2 >>",
            "<< /Type /Page >>",
            "<< /Type /Annot /Subtype /Highlight /Contents (Text) >>",
            answer ?? $"<</Contents(Antwort)/IRT({Link.Placeholder})/Subtype/Text>>",
            $"<< /Type /Page /Annots {annots} >>",
            $"<< /Type /Pages /Kids {kids} /Count 1 >>",
        };
        var pdf = new StringBuilder("%PDF-1.7\n");
        var table = new StringBuilder($"xref\n0 {objects.Length + 1}\n0000000000 65535 f\r\n");
        for (var i = 0; i < objects.Length; i++)
        {
            table.Append(CultureInfo.InvariantCulture, $"{pdf.Length:D10} 00000 n\r\n");
            pdf.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var at = pdf.Length;
        return Encoding.Latin1.GetBytes(pdf.Append(table).Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{at}\n%%EOF\n").ToString());
    }

    private static void Resolve(byte[] file, AnnotationLink link, int page = 1) =>
        AnnotationLink.Resolve(file, new Dictionary<int, IReadOnlyList<AnnotationLink>> { [page] = new[] { link } });

    [Fact]
    public void Only_the_placeholder_changes()
    {
        var file = Build();
        var expected = Encoding.Latin1.GetString(file).Replace($"({Link.Placeholder})", " 4 0 R".PadRight(Link.Placeholder.Length + 2), StringComparison.Ordinal);
        Resolve(file, Link);
        Assert.Equal(expected, Encoding.Latin1.GetString(file));

        // As it comes out of a buffer that is larger than the file.
        var larger = new byte[file.Length + 5000];
        Build().CopyTo(larger, 0);
        Resolve(larger, Link);
        Assert.Equal(expected, Encoding.Latin1.GetString(larger).TrimEnd('\0'));
    }

    [Fact]
    public void Every_placeholder_is_different()
    {
        var made = Enumerable.Range(0, 100).Select(_ => AnnotationLink.Create(0, 1).Placeholder).ToList();
        Assert.Equal(100, made.Distinct().Count());
        Assert.All(made, p => Assert.True(p.All(char.IsAsciiLetterOrDigit) && p.Length == Link.Placeholder.Length));
    }

    [Fact]
    public void Whatever_is_not_as_expected_is_refused()
    {
        Assert.Throws<PdfSyntaxException>(() => Resolve(Build(), Link, page: 0)); // no annotations there
        Assert.Throws<PdfSyntaxException>(() => Resolve(Build(), Link, page: 2));
        Assert.Throws<PdfSyntaxException>(() => Resolve(Build(), Link with { Parent = 2 }));
        Assert.Throws<PdfSyntaxException>(() => Resolve(Build(), Link with { Answer = 0 })); // another annotation
        Assert.Throws<PdfSyntaxException>(() => Resolve(Build(), Link with { Placeholder = "anders" }));
        Assert.Throws<PdfSyntaxException>(() => Resolve(Build(annots: "[<< /Subtype /Highlight >> 5 0 R]"), Link));
        Assert.Throws<PdfSyntaxException>(() => Resolve(Build(annots: "[4 0 R 99 0 R]"), Link));
        Assert.Throws<PdfSyntaxException>(() => Resolve(Build(kids: "[2 0 R]"), Link)); // a tree without end
        Assert.Throws<PdfSyntaxException>(() => Resolve(Build(answer: "<</Contents(ohne)>>"), Link));
    }

    [Fact]
    public void Damaged_files_end_in_the_one_expected_error()
    {
        var random = new Random(187);
        for (var i = 0; i < 3000; i++)
        {
            var file = Build();
            for (var k = 0; k < 4; k++)
            {
                file[random.Next(file.Length)] = (byte)random.Next(256);
            }

            try
            {
                Resolve(i % 2 == 0 ? file : file[..random.Next(file.Length)], Link);
            }
            catch (PdfSyntaxException)
            {
                // nothing else may come out
            }
        }
    }
}
