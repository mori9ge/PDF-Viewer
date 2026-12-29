using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using PdfViewer.Core.Security;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// The annotations of an unprotected PDF exactly as they stand in the file, read without PDFium: every key and value, references
/// replaced by what they lead to. For comparing a file before and after saving.
/// </summary>
internal static partial class AnnotationDump
{
    /// <summary>One annotation: its dictionary and a comparable text without the parts every writer sets itself (page, object numbers).</summary>
    public sealed record Entry(string Subtype, string Contents, string Text, PdfDict Dict);

    public static IReadOnlyList<IReadOnlyList<Entry>> Read(byte[] pdf)
    {
        var objects = new Dictionary<int, PdfValue>();
        foreach (Match match in ObjectStart().Matches(Encoding.Latin1.GetString(pdf)))
        {
            objects[int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)] = new PdfParser(pdf, match.Index + match.Length).ReadValue();
        }

        PdfValue? Resolve(PdfValue? value) => value is PdfRef r ? objects.GetValueOrDefault(r.Number) : value;
        var pages = new List<IReadOnlyList<Entry>>();
        void Walk(PdfDict node)
        {
            if (Resolve(node["/Kids"]) is PdfArray kids)
            {
                foreach (var kid in kids.Items)
                {
                    Walk((PdfDict)Resolve(kid)!);
                }

                return;
            }

            var annots = (Resolve(node["/Annots"]) as PdfArray)?.Items.Select(a => Resolve(a)).OfType<PdfDict>().ToList() ?? new List<PdfDict>();
            pages.Add(annots.Select(a => new Entry(Name(a["/Subtype"]), Text(a["/Contents"]), Describe(a, annots, Resolve), a)).ToList());
        }

        var catalog = objects.Values.OfType<PdfDict>().Single(d => Name(d["/Type"]) == "Catalog");
        Walk((PdfDict)Resolve(catalog["/Pages"])!);
        return pages;
    }

    /// <summary>A text string: UTF-16 with byte order mark, else Latin-1 (enough for what these tests write).</summary>
    public static string Text(PdfValue? value) => value is not PdfString s ? string.Empty
        : s.Bytes is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode.GetString(s.Bytes, 2, s.Bytes.Length - 2) : Encoding.Latin1.GetString(s.Bytes);

    private static string Name(PdfValue? value) => value is null ? string.Empty : PdfWriter.ToText(value).Trim().TrimStart('/');

    private static string Describe(PdfDict annot, List<PdfDict> siblings, Func<PdfValue?, PdfValue?> resolve)
    {
        var text = new StringBuilder();
        foreach (var (key, value) in annot.Entries.Where(e => e.Key.TrimStart('/') is not ("P" or "AP" or "Type")).OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            var target = resolve(value);
            text.Append(key).Append('=').Append(value is PdfRef && target is PdfDict d && siblings.IndexOf(d) is >= 0 and var index
                ? $"annotation {index}"
                : target is null ? "missing" : target is PdfString ? $"({Text(target)})" : Numbers().Replace(PdfWriter.ToText(target), m => Math.Round(double.Parse(m.Value, CultureInfo.InvariantCulture), 3).ToString(CultureInfo.InvariantCulture))).Append('\n');
        }

        return text.ToString();
    }

    [GeneratedRegex(@"(?<![0-9])(\d+) 0 obj\b")]
    private static partial Regex ObjectStart();

    [GeneratedRegex(@"-?\d*\.\d+")]
    private static partial Regex Numbers();
}
