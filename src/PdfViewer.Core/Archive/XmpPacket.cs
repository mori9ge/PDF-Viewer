using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace PdfViewer.Core.Archive;

/// <summary>What a document says about itself; empty: not stated.</summary>
internal sealed record DocumentFacts(string Title = "", string Author = "", string Subject = "", string Keywords = "", string Creator = "", string Producer = "", DateTimeOffset? Created = null, DateTimeOffset? Modified = null);

/// <summary>
/// The metadata of a PDF/A file (XMP, ISO 16684-1; ISO 19005-2, 6.6). It is always written anew with the properties every reader
/// knows: others would need a description of their own in the file.
/// </summary>
internal static class XmpPacket
{
    private static readonly XNamespace Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace Xmp = "http://ns.adobe.com/xap/1.0/";
    private static readonly XNamespace Pdf = "http://ns.adobe.com/pdf/1.3/";
    private static readonly XNamespace PdfaId = "http://www.aiim.org/pdfa/ns/id/";
    private static readonly XNamespace Meta = "adobe:ns:meta/";

    /// <summary>Version numbers and marks of the writing program; nobody misses them.</summary>
    private static readonly HashSet<XNamespace> Technical = new() { "http://ns.adobe.com/xap/1.0/mm/", "http://ns.adobe.com/xap/1.0/t/pg/", "http://ns.adobe.com/pdfx/1.3/", PdfaId, Pdf };

    public static byte[] Write(DocumentFacts facts)
    {
        var description = new XElement(
            Rdf + "Description",
            new XAttribute(Rdf + "about", string.Empty),
            new XAttribute(XNamespace.Xmlns + "dc", Dc),
            new XAttribute(XNamespace.Xmlns + "xmp", Xmp),
            new XAttribute(XNamespace.Xmlns + "pdf", Pdf),
            new XAttribute(XNamespace.Xmlns + "pdfaid", PdfaId),
            new XElement(PdfaId + "part", "2"),
            new XElement(PdfaId + "conformance", "B"),
            new XElement(Dc + "format", "application/pdf"));
        void Add(XName name, string text, Func<string, object> shape)
        {
            if (Clean(text) is { Length: > 0 } clean)
            {
                description.Add(new XElement(name, shape(clean)));
            }
        }

        static XElement Alternatives(string text) => new(Rdf + "Alt", new XElement(Rdf + "li", new XAttribute(XNamespace.Xml + "lang", "x-default"), text));
        Add(Dc + "title", facts.Title, Alternatives);
        Add(Dc + "creator", facts.Author, t => new XElement(Rdf + "Seq", new XElement(Rdf + "li", t)));
        Add(Dc + "description", facts.Subject, Alternatives);
        Add(Pdf + "Keywords", facts.Keywords, t => t);
        Add(Xmp + "CreatorTool", facts.Creator, t => t);
        Add(Pdf + "Producer", facts.Producer, t => t);
        Add(Xmp + "CreateDate", Date(facts.Created), t => t);
        Add(Xmp + "ModifyDate", Date(facts.Modified), t => t);
        Add(Xmp + "MetadataDate", Date(facts.Modified), t => t);

        var root = new XElement(Meta + "xmpmeta", new XAttribute(XNamespace.Xmlns + "x", Meta), new XElement(Rdf + "RDF", new XAttribute(XNamespace.Xmlns + "rdf", Rdf), description));
        var text = new StringBuilder("<?xpacket begin=\"\uFEFF\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n");
        text.Append(root.ToString(SaveOptions.None).ReplaceLineEndings("\n")).Append('\n');
        text.Append("<?xpacket end=\"r\"?>");
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private static string Date(DateTimeOffset? date) => date?.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>Without characters XML cannot hold.</summary>
    private static string Clean(string text)
    {
        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (XmlConvert.IsXmlChar(text[i]))
            {
                sb.Append(text[i]);
            }
            else if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i]))
            {
                sb.Append(text[i]).Append(text[++i]);
            }
        }

        return sb.ToString().Trim();
    }

    /// <summary>The properties of an existing packet, and whether it holds more than the program keeps. Null: not readable.</summary>
    public static (DocumentFacts Facts, bool HasMore, string Part, string Conformance)? Read(byte[] packet)
    {
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(packet), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 64 * 1024 * 1024 });
            document = XDocument.Load(reader);
        }
        catch (Exception ex) when (ex is XmlException or InvalidOperationException or ArgumentException)
        {
            return null;
        }

        // Simple properties can be attributes of the description as well.
        var values = new Dictionary<XName, string>();
        foreach (var description in document.Descendants(Rdf + "Description"))
        {
            foreach (var attribute in description.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace != Rdf))
            {
                values.TryAdd(attribute.Name, attribute.Value);
            }

            foreach (var element in description.Elements())
            {
                values.TryAdd(element.Name, string.Join("; ", element.Descendants(Rdf + "li").Select(l => l.Value)) is { Length: > 0 } list ? list : element.Value);
            }
        }

        string Value(XName name) => values.GetValueOrDefault(name, string.Empty);
        static DateTimeOffset? When(string text) => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date : null;
        var known = new HashSet<XName>
        {
            Dc + "title", Dc + "creator", Dc + "description", Dc + "format", Pdf + "Keywords", Pdf + "Producer", Xmp + "CreatorTool", Xmp + "CreateDate", Xmp + "ModifyDate", Xmp + "MetadataDate",
            PdfaId + "part", PdfaId + "conformance",
        };
        return (
            new DocumentFacts(
                Value(Dc + "title"), Value(Dc + "creator"), Value(Dc + "description"), Value(Pdf + "Keywords"), Value(Xmp + "CreatorTool"), Value(Pdf + "Producer"),
                When(Value(Xmp + "CreateDate")), When(Value(Xmp + "ModifyDate"))),
            values.Any(v => !known.Contains(v.Key) && !Technical.Contains(v.Key.Namespace) && v.Value.Trim().Length > 0),
            Value(PdfaId + "part"),
            Value(PdfaId + "conformance"));
    }
}
