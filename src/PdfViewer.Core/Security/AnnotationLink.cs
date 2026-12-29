using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace PdfViewer.Core.Security;

/// <summary>
/// A reference from one annotation to another (decision 187). PDFium can read /IRT ("in reply to") but not write it: it writes a text
/// of its own instead, and <see cref="Resolve"/> puts the reference in its place in the finished file. The reference takes exactly as
/// many bytes, so every other byte and all offsets of the file stay as PDFium wrote them.
/// </summary>
/// <param name="Parent">Position in /Annots of the annotation that is answered.</param>
/// <param name="Answer">Position in /Annots of the annotation that holds the placeholder.</param>
/// <param name="Placeholder">Text of the placeholder: letters and digits only.</param>
public sealed record AnnotationLink(int Parent, int Answer, string Placeholder)
{
    private static int _count;

    /// <summary>With a placeholder no file can know in advance.</summary>
    public static AnnotationLink Create(int parent, int answer) =>
        new(parent, answer, string.Create(CultureInfo.InvariantCulture, $"PdfViewerLink{Stopwatch.GetTimestamp():X16}{Interlocked.Increment(ref _count):X8}"));

    /// <summary>Replaces the placeholders in <paramref name="file"/>, which PDFium has just written (bytes behind its end may be zero).</summary>
    /// <param name="links">The links of each page with new answers.</param>
    /// <exception cref="PdfSyntaxException">The file is not as expected; it must not be used then.</exception>
    public static void Resolve(byte[] file, IReadOnlyDictionary<int, IReadOnlyList<AnnotationLink>> links)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(links);
        var table = PdfFileTable.Read(file);
        var pages = FindPages(file, table, links.Keys.ToHashSet());
        foreach (var (page, ofPage) in links)
        {
            var annotations = Resolved(file, table, pages[page]["/Annots"]) as PdfArray ?? throw new PdfSyntaxException("Die Seite hat keine Annotationen.");
            foreach (var link in ofPage)
            {
                var (_, start, end) = table.ReadObject(file, Reference(annotations, link.Answer));
                var placeholder = Encoding.ASCII.GetBytes($"({link.Placeholder})");
                var at = file.AsSpan(start, end - start).IndexOf(placeholder);
                var parent = Reference(annotations, link.Parent);
                var reference = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $" {parent.Number} {parent.Generation} R"));
                if (at < 0 || reference.Length > placeholder.Length)
                {
                    throw new PdfSyntaxException("Der Platzhalter einer Antwort fehlt.");
                }

                var target = file.AsSpan(start + at, placeholder.Length);
                target.Fill((byte)' ');
                reference.CopyTo(target);
            }
        }
    }

    private static PdfRef Reference(PdfArray annotations, int position) =>
        position >= 0 && position < annotations.Items.Count && annotations.Items[position] is PdfRef reference
            ? reference
            : throw new PdfSyntaxException("Eine Annotation ist kein eigenes Objekt.");

    private static PdfValue? Resolved(byte[] file, PdfFileTable table, PdfValue? value) => value is PdfRef r ? table.ReadObject(file, r).Value : value;

    /// <summary>The wanted pages by their place in the page tree; every node is visited once.</summary>
    private static Dictionary<int, PdfDict> FindPages(byte[] file, PdfFileTable table, HashSet<int> wanted)
    {
        var found = new Dictionary<int, PdfDict>();
        var visited = new HashSet<int>();
        var open = new Stack<PdfValue>();
        open.Push((Resolved(file, table, table.Trailer["/Root"]) as PdfDict)?["/Pages"] ?? throw new PdfSyntaxException("Der Seitenbaum fehlt."));
        for (var index = 0; open.Count > 0 && found.Count < wanted.Count;)
        {
            var next = open.Pop();
            if (next is PdfRef r && !visited.Add(r.Number))
            {
                throw new PdfSyntaxException("Der Seitenbaum verweist auf sich selbst.");
            }

            if (Resolved(file, table, next) is not PdfDict node)
            {
                throw new PdfSyntaxException("Ungültiger Knoten im Seitenbaum.");
            }

            if (Resolved(file, table, node["/Kids"]) is PdfArray kids)
            {
                for (var i = kids.Items.Count - 1; i >= 0; i--)
                {
                    open.Push(kids.Items[i]);
                }
            }
            else
            {
                if (wanted.Contains(index))
                {
                    found.Add(index, node);
                }

                index++;
            }
        }

        return found.Count == wanted.Count ? found : throw new PdfSyntaxException("Eine Seite fehlt im Seitenbaum.");
    }
}
