using System.Text;
using PdfViewer.Core.Archive;
using PdfViewer.Core.Security;

namespace PdfViewer.Tests;

/// <summary>Small documents in the form PDFium writes, for the conversion to PDF/A.</summary>
internal sealed class ArchiveDocument
{
    private readonly PdfGraph _graph = new();
    private readonly List<PdfValue> _pages = new();
    private readonly PdfDict _tree = Dict("<< /Type /Pages >>");
    private readonly PdfRef _treeRef;

    public ArchiveDocument()
    {
        _treeRef = _graph.Add(_tree);
        Catalog = Dict("<< /Type /Catalog >>");
        Catalog.Set("/Pages", _treeRef);
    }

    public PdfDict Catalog { get; }

    public PdfGraph Graph => _graph;

    public static PdfValue Value(string text) => new PdfParser(Encoding.Latin1.GetBytes(text + " "), 0).ReadValue();

    public static PdfDict Dict(string text) => (PdfDict)Value(text);

    /// <summary>Adds an object and returns "n 0 R".</summary>
    public string Add(string value, string? stream = null)
    {
        var reference = _graph.Add(Value(value), stream is null ? null : Encoding.Latin1.GetBytes(stream));
        return $"{reference.Number} 0 R";
    }

    public string Page(string content, string resources = "", string more = "")
    {
        var contents = Add("<< >>", content);
        var page = Add($"<< /Type /Page /Parent {_treeRef.Number} 0 R /MediaBox [0 0 595 842] /Resources << {resources} >> /Contents {contents} {more} >>");
        _pages.Add(Value(page));
        return page;
    }

    public byte[] ToArray()
    {
        _tree.Set("/Kids", new PdfArray(_pages));
        _tree.Set("/Count", PdfGraph.Raw(_pages.Count));
        _graph.Trailer.Set("/Root", _graph.Add(Catalog));
        using var target = new MemoryStream();
        _graph.Write(target, new byte[16], CancellationToken.None);
        return target.ToArray();
    }

    public (IReadOnlyList<ArchiveFinding> Findings, byte[] File) Convert(IArchiveHelper? helper = null) => Convert(ToArray(), helper);

    public static (IReadOnlyList<ArchiveFinding> Findings, byte[] File) Convert(byte[] source, IArchiveHelper? helper = null)
    {
        using var target = new MemoryStream();
        var findings = ArchiveConverter.Convert(source, target, helper ?? new Helper(), Now, Enumerable.Range(1, 16).Select(i => (byte)i).ToArray(), null, CancellationToken.None);
        return (findings, target.ToArray());
    }

    public static DateTimeOffset Now { get; } = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

    /// <summary>In place of PDFium: no fonts, and paper-white pictures.</summary>
    internal sealed class Helper : IArchiveHelper
    {
        public byte[]? Font { get; init; }

        public byte[]? FindFont(byte[] document) => Font;

        public byte[]? Draw(byte[] document, int width, int height) => Enumerable.Repeat((byte)255, width * height * 4).ToArray();
    }
}
