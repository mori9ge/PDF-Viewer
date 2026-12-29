using System.Text;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Security;

namespace PdfViewer.Core.Archive;

/// <summary>What PDFium has to supply for the conversion; it runs next to it in the worker.</summary>
public interface IArchiveHelper
{
    /// <summary>
    /// The font file PDFium draws the text of a one-page document with, whose only font is not embedded; null if there is none. So the
    /// converted file shows the same letters as this program.
    /// </summary>
    byte[]? FindFont(byte[] document);

    /// <summary>The first page of a document as PDFium draws it: blue, green, red and one more byte for each pixel, from top to bottom; null if it cannot.</summary>
    byte[]? Draw(byte[] document, int width, int height);
}

/// <summary>
/// Turns a file PDFium has just written into PDF/A-2b (ISO 19005-2; decision 190). It changes what the standard asks for in the
/// objects of the file; the contents of pages stay byte for byte, except for the fields burnt into them. Everything done is reported, and
/// whatever cannot be done faithfully is reported as blocked: then there is no file.
/// </summary>
public sealed partial class ArchiveConverter
{
    /// <summary>Larger files are not read into memory as a whole.</summary>
    public const long MaxInput = 1L << 30;

    private readonly PdfGraph _graph;
    private readonly IArchiveHelper _helper;
    private readonly DateTimeOffset _now;
    private readonly CancellationToken _cancellationToken;
    private readonly ArchiveFindings _findings = new();
    private readonly List<PdfDict> _pages = new();
    private readonly PdfDict _catalog;

    private ArchiveConverter(PdfGraph graph, IArchiveHelper helper, DateTimeOffset now, CancellationToken cancellationToken)
    {
        _graph = graph;
        _helper = helper;
        _now = now;
        _cancellationToken = cancellationToken;
        _catalog = graph.Dict(graph.Trailer["/Root"]) ?? throw new PdfSyntaxException("Der Trailer hat keinen /Root-Eintrag.");
    }

    /// <summary>Converts <paramref name="source"/>; nothing is written if a finding is blocked.</summary>
    /// <param name="now">The time of the change, noted in the metadata.</param>
    /// <param name="documentId">16 random bytes.</param>
    public static IReadOnlyList<ArchiveFinding> Convert(byte[] source, Stream target, IArchiveHelper helper, DateTimeOffset now, byte[] documentId, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(helper);
        try
        {
            var converter = new ArchiveConverter(PdfGraph.Read(source, cancellationToken), helper, now, cancellationToken);
            converter.Run(progress);
            var findings = converter._findings;
            if (!findings.IsBlocked)
            {
                // The rules of the finished file, applied to the objects before they are written.
                foreach (var violation in ArchiveChecker.Check(converter._graph, new Share(progress, 0.8, 1), cancellationToken))
                {
                    findings.Add(violation.Issue, violation.Detail, violation.Count);
                }
            }

            if (!findings.IsBlocked)
            {
                converter._graph.Write(target, documentId, cancellationToken);
            }

            return findings.ToList();
        }
        catch (PdfSyntaxException)
        {
            return new[] { new ArchiveFinding(ArchiveIssue.Structure, 1) };
        }
    }

    /// <summary>One step of several, as a part of the whole progress.</summary>
    private sealed class Share(IProgress<double>? whole, double from, double to) : IProgress<double>
    {
        public void Report(double value) => whole?.Report(from + ((to - from) * value));
    }

    private void Run(IProgress<double>? progress)
    {
        CollectPages(_catalog["/Pages"], null, new HashSet<PdfDict>(ReferenceEqualityComparer.Instance), 0);
        if (_pages.Count == 0)
        {
            throw new PdfSyntaxException("Die Datei hat keine Seiten.");
        }

        CleanCatalog();
        for (var i = 0; i < _pages.Count; i++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            CleanPage(_pages[i]);
            progress?.Report(0.3 * i / _pages.Count);
        }

        RemoveForm();
        CleanObjects();
        CleanColorSpaces();
        progress?.Report(0.4);

        var scan = Scan(new Share(progress, 0.4, 0.6));
        progress?.Report(0.6);
        DefineCmyk(scan);
        if (LendResources(scan))
        {
            scan = Scan(new Share(progress, 0.6, 0.7)); // some streams have other resources now
        }

        FixFonts(scan);
        progress?.Report(0.8);
        if (WriteMarking(_graph, _catalog, _graph, _now))
        {
            _findings.Add(ArchiveIssue.ExtraMetadata);
        }
    }

    private ContentScanner Scan(Share progress)
    {
        var scanner = new ContentScanner(_graph, _cancellationToken);
        for (var i = 0; i < _pages.Count; i++)
        {
            progress.Report((double)i / _pages.Count);
            scanner.ScanPage(_pages[i]);
            foreach (var form in ArchiveChecker.Appearances(_graph, _pages[i]))
            {
                scanner.ScanForm(form);
            }
        }

        scanner.Finish();
        return scanner;
    }

    // ---------------------------------------------------------------- catalog and pages

    /// <summary>The pages in order. Each gets the resources it inherits as its own (6.2.2).</summary>
    private void CollectPages(PdfValue? node, PdfValue? inherited, HashSet<PdfDict> seen, int depth)
    {
        if (depth > 64 || _graph.Dict(node) is not { } dict || !seen.Add(dict))
        {
            throw new PdfSyntaxException("Der Seitenbaum ist beschädigt.");
        }

        var resources = dict["/Resources"] ?? inherited;
        if (_graph.Array(dict["/Kids"]) is { } kids)
        {
            foreach (var kid in kids.Items)
            {
                CollectPages(kid, resources, seen, depth + 1);
            }

            return;
        }

        // A copy: burning in fields adds to it, and other pages may share it.
        dict.Set("/Resources", new PdfDict(_graph.Dict(resources)?.Entries.ToList() ?? new()));
        _pages.Add(dict);
    }

    private void CleanCatalog()
    {
        if (_graph.Dict(_catalog["/AcroForm"]) is { } form && form["/XFA"] is not null && _graph.IsTrue(_catalog["/NeedsRendering"]))
        {
            _findings.Add(ArchiveIssue.XfaForm);
        }

        if (_catalog.Remove("/AA"))
        {
            _findings.Add(ArchiveIssue.Actions);
        }

        CleanAction(_catalog, "/OpenAction");
        foreach (var key in new[] { "/Requirements", "/NeedsRendering", "/Perms", "/Collection", "/AF", "/DSS", "/Extensions", "/Version", "/Legal", "/PieceInfo" })
        {
            _catalog.Remove(key);
        }

        if (_graph.Dict(_catalog["/Names"]) is { } names)
        {
            var files = CountNames(names["/EmbeddedFiles"], 0);
            if (files > 0)
            {
                _findings.Add(ArchiveIssue.Attachments, count: files);
            }

            if (names["/JavaScript"] is not null)
            {
                _findings.Add(ArchiveIssue.Scripts);
            }

            // Only the targets of links stay.
            var kept = names["/Dests"];
            _catalog.Remove("/Names");
            if (kept is not null)
            {
                _catalog.Set("/Names", PdfGraph.NewDict(("/Dests", kept)));
            }
        }

        CleanOutline(_graph.Dict(_catalog["/Outlines"]));
        CleanLayers();
    }

    private int CountNames(PdfValue? node, int depth)
    {
        if (depth > 32 || _graph.Dict(node) is not { } dict)
        {
            return 0;
        }

        return ((_graph.Array(dict["/Names"])?.Items.Count ?? 0) / 2) + (_graph.Array(dict["/Kids"])?.Items.Sum(k => CountNames(k, depth + 1)) ?? 0);
    }

    private void CleanOutline(PdfDict? root)
    {
        var seen = new HashSet<PdfDict>(ReferenceEqualityComparer.Instance);
        var open = new Stack<PdfDict>();
        if (root is not null)
        {
            open.Push(root);
        }

        while (open.TryPop(out var item))
        {
            if (!seen.Add(item))
            {
                continue;
            }

            CleanAction(item, "/A");
            foreach (var key in new[] { "/First", "/Next" })
            {
                if (_graph.Dict(item[key]) is { } other)
                {
                    open.Push(other);
                }
            }
        }
    }

    /// <summary>Layer settings need names of their own, may not switch by themselves, and list every layer (6.9).</summary>
    private void CleanLayers()
    {
        if (_graph.Dict(_catalog["/OCProperties"]) is not { } properties)
        {
            return;
        }

        var layers = _graph.Array(properties["/OCGs"])?.Items ?? new List<PdfValue>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in new[] { properties["/D"] }.Concat(_graph.Array(properties["/Configs"])?.Items ?? new List<PdfValue>()))
        {
            if (_graph.Dict(value) is not { } settings)
            {
                continue;
            }

            if (settings.Remove("/AS"))
            {
                _findings.Add(ArchiveIssue.LayersNotAutomatic);
            }

            var name = _graph.Resolve(settings["/Name"]) is PdfString { Bytes.Length: > 0 } s ? PdfText.TextOf(s) : "Ebenen";
            for (var i = 2; !names.Add(name); i++)
            {
                name = $"{name} {i}";
            }

            settings.Set("/Name", PdfText.ToPdf(name));
            if (_graph.Array(settings["/Order"]) is { } order)
            {
                var listed = new HashSet<int>();
                CollectReferences(order, listed, 0);
                var missing = layers.Where(l => l is PdfRef r && !listed.Contains(r.Number)).ToList();
                if (missing.Count > 0)
                {
                    settings.Set("/Order", new PdfArray(order.Items.Concat(missing).ToList()));
                }
            }
        }
    }

    private void CollectReferences(PdfArray array, HashSet<int> numbers, int depth)
    {
        foreach (var item in array.Items)
        {
            if (item is PdfRef r)
            {
                numbers.Add(r.Number);
            }

            if (depth < 32 && _graph.Array(item) is { } nested)
            {
                CollectReferences(nested, numbers, depth + 1);
            }
        }
    }

    private void CleanPage(PdfDict page)
    {
        if (page.Remove("/AA"))
        {
            _findings.Add(ArchiveIssue.Actions);
        }

        foreach (var key in new[] { "/PresSteps", "/AF", "/OutputIntents", "/Thumb", "/PieceInfo" })
        {
            page.Remove(key);
        }

        CleanAnnotations(page);
    }

    // ---------------------------------------------------------------- actions

    /// <summary>Takes a forbidden action out of a chain (6.5); allowed ones after it stay.</summary>
    private void CleanAction(PdfDict owner, string key, int depth = 0)
    {
        if (_graph.Resolve(owner[key]) is not { } value)
        {
            return;
        }

        if (value is PdfArray && key != "/Next")
        {
            return; // the target of /OpenAction
        }

        if (value is PdfArray several)
        {
            foreach (var item in several.Items.ToList())
            {
                var holder = PdfGraph.NewDict(("/Next", item));
                CleanAction(holder, "/Next", depth + 1);
                if (holder["/Next"] is null)
                {
                    several.Items.Remove(item);
                }
            }

            if (several.Items.Count == 0)
            {
                owner.Remove(key);
            }

            return;
        }

        if (value is not PdfDict action || depth > 32)
        {
            owner.Remove(key);
            return;
        }

        CleanAction(action, "/Next", depth + 1);
        if (ArchiveChecker.IsAllowedAction(_graph, action))
        {
            return;
        }

        _findings.Add(_graph.Name(action["/S"]) is "/JavaScript" ? ArchiveIssue.Scripts : ArchiveIssue.Actions);
        if (action["/Next"] is { } next)
        {
            owner.Set(key, next is not PdfRef && _graph.Array(next) is { } rest && key != "/Next" ? rest.Items[0] : next);
        }
        else
        {
            owner.Remove(key);
        }
    }

    // ---------------------------------------------------------------- all objects

    /// <summary>What is not allowed wherever it stands, and can go or be written differently without a loss.</summary>
    private void CleanObjects()
    {
        foreach (var number in _graph.Reachable())
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var o = _graph.Find(new PdfRef(number, 0))!;
            if (o is { Stream: not null, Value: PdfDict stream })
            {
                CleanStream(number, o, stream);
            }

            Visit(o.Value, 0);
        }
    }

    private void Visit(PdfValue value, int depth)
    {
        switch (value)
        {
            case PdfArray a:
                a.Items.ForEach(i => Visit(i, depth + 1));
                break;
            case PdfDict d:
                CleanDict(d);
                d.Entries.ForEach(e => Visit(e.Value, depth + 1));
                break;
        }
    }

    private void CleanDict(PdfDict d)
    {
        // Names of resources are free: an entry only counts if its value is of the kind.
        if (d["/Metadata"] is { } metadata && !ReferenceEquals(d, _catalog) && _graph.Stream(metadata) is { } packet && _graph.Name(((PdfDict)packet.Value)["/Type"]) == "/Metadata")
        {
            d.Remove("/Metadata");
            _findings.Add(ArchiveIssue.ExtraMetadata);
        }

        if (d["/EF"] is not null && (d["/F"] is not null || d["/UF"] is not null))
        {
            d.Remove("/EF");
            d.Remove("/RF");
        }

        if (d["/ExtGState"] is { } states && _graph.Dict(states) is { } named)
        {
            foreach (var (_, state) in named.Entries)
            {
                if (_graph.Dict(state) is { } graphics)
                {
                    CleanGraphicsState(graphics);
                }
            }
        }

        if (_graph.Name(d["/S"]) == "/Transparency" && d["/CS"] is { } space && IsCmyk(space))
        {
            d.Set("/CS", new PdfName("/DeviceRGB"));
            _findings.Add(ArchiveIssue.BlendingInRgb);
        }
    }

    private bool IsCmyk(PdfValue space) => _graph.Name(space) == "/DeviceCMYK"
        || (_graph.Array(space) is { Items.Count: > 1 } array && _graph.Name(array.Items[0]) == "/ICCBased" && _graph.Integer(_graph.Dict(array.Items[1])?["/N"]) == 4);

    private void CleanGraphicsState(PdfDict state)
    {
        var printing = state.Remove("/TR");
        if (state["/TR2"] is { } transfer && _graph.Name(transfer) != "/Default")
        {
            printing |= state.Remove("/TR2");
        }

        printing |= state.Remove("/HTP") | (_graph.Name(state["/HT"]) != "/Default" && state.Remove("/HT"));
        if (printing)
        {
            _findings.Add(ArchiveIssue.PrintSettings);
        }

        // A list of blend modes means the first one that is known (ISO 32000-1, 11.6.3).
        if (_graph.Array(state["/BM"]) is { } modes)
        {
            state.Set("/BM", new PdfName(modes.Items.ConvertAll(_graph.Name).Find(ArchiveChecker.IsBlendMode) ?? "/Normal"));
        }

        if (state["/RI"] is { } intent && !ContentScanner.IsIntent(_graph.Name(intent)))
        {
            state.Remove("/RI");
        }
    }

    private void CleanStream(int number, PdfObject o, PdfDict d)
    {
        switch (_graph.Name(d["/Subtype"]))
        {
            case "/Image":
                CleanPicture(d);
                break;
            case "/Form":
                foreach (var key in new[] { "/OPI", "/PS", "/Subtype2", "/Ref" })
                {
                    d.Remove(key);
                }

                break;
        }

        // LZW and pointless encryption filters: the same data, packed differently.
        var filters = StreamCodec.Filters(_graph, d);
        var last = filters.FindLastIndex(f => f is "/LZWDecode" or "/Crypt");
        if (last < 0)
        {
            return;
        }

        var parameters = _graph.Resolve(d["/DecodeParms"]) as PdfArray;
        var front = PdfGraph.NewDict(("/Filter", new PdfArray(filters.Take(last + 1).Select(f => (PdfValue)new PdfName(f)).ToList())));
        if (d["/DecodeParms"] is { } all)
        {
            front.Set("/DecodeParms", parameters is null ? all : new PdfArray(parameters.Items.Take(last + 1).ToList()));
        }

        if (StreamCodec.Decode(_graph, new PdfObject(number, 0, front, o.Stream)) is not { } data)
        {
            _findings.Add(ArchiveIssue.Structure);
            return;
        }

        d.Remove("/DecodeParms");
        var rest = filters.Skip(last + 1).ToList();
        if (rest.Count == 0)
        {
            d.Set("/Filter", new PdfName("/FlateDecode"));
            data = StreamCodec.Deflate(data);
        }
        else
        {
            d.Set("/Filter", new PdfArray(rest.ConvertAll(f => (PdfValue)new PdfName(f))));
            if (parameters is not null && parameters.Items.Count > last + 1)
            {
                d.Set("/DecodeParms", new PdfArray(parameters.Items.Skip(last + 1).ToList()));
            }
        }

        _graph.Replace(number, d, data);
    }

    private void CleanPicture(PdfDict picture)
    {
        if (picture.Remove("/Alternates"))
        {
            _findings.Add(ArchiveIssue.AlternatePictures);
        }

        picture.Remove("/OPI");
        if (_graph.IsTrue(picture["/Interpolate"]))
        {
            _findings.Add(ArchiveIssue.PictureSmoothing);
        }

        picture.Remove("/Interpolate");
        if (picture["/Intent"] is { } intent && !ContentScanner.IsIntent(_graph.Name(intent)))
        {
            picture.Remove("/Intent");
        }
    }

    /// <summary>Gives streams without resources the ones they borrow where they are drawn (6.2.2). True if there were any.</summary>
    private bool LendResources(ContentScanner scan)
    {
        foreach (var (stream, resources) in scan.Borrowed)
        {
            if (resources is null)
            {
                _findings.Add(ArchiveIssue.ContentDamaged); // drawn in different surroundings, with different meanings
            }
            else
            {
                stream.Set("/Resources", resources);
            }
        }

        return scan.Borrowed.Count > 0;
    }

    // ---------------------------------------------------------------- marking

    /// <summary>The metadata with the PDF/A mark, and the output profile.</summary>
    /// <param name="source">The document that states title, author and dates; null: none.</param>
    /// <returns>True if it holds metadata that are not taken over.</returns>
    internal static bool WriteMarking(PdfGraph graph, PdfDict catalog, PdfGraph? source, DateTimeOffset now)
    {
        var info = source?.Dict(source.Trailer["/Info"]);
        var old = source?.Stream(source.Dict(source.Trailer["/Root"])?["/Metadata"]) is { } stream && StreamCodec.Decode(source, stream) is { } packet ? XmpPacket.Read(packet) : null;

        string Entry(string key, string? other) => source!.Resolve(info?[key]) is PdfString { Bytes.Length: > 0 } s ? PdfText.TextOf(s) : other ?? string.Empty;
        DateTimeOffset? Date(string key, DateTimeOffset? other) => source!.Resolve(info?[key]) is PdfString s ? CommentByline.FromFile(Encoding.Latin1.GetString(s.Bytes)) ?? other : other;
        var facts = new DocumentFacts(
            Entry("/Title", old?.Facts.Title), Entry("/Author", old?.Facts.Author), Entry("/Subject", old?.Facts.Subject), Entry("/Keywords", old?.Facts.Keywords),
            Entry("/Creator", old?.Facts.Creator), Entry("/Producer", old?.Facts.Producer), Date("/CreationDate", old?.Facts.Created), now);

        var written = PdfGraph.NewDict();
        foreach (var (key, text) in new[] { ("/Title", facts.Title), ("/Author", facts.Author), ("/Subject", facts.Subject), ("/Keywords", facts.Keywords), ("/Creator", facts.Creator), ("/Producer", facts.Producer) })
        {
            if (text.Length > 0)
            {
                written.Set(key, PdfText.ToPdf(text));
            }
        }

        if (facts.Created is { } created)
        {
            written.Set("/CreationDate", new PdfString(Encoding.ASCII.GetBytes(CommentByline.ToFile(created))));
        }

        written.Set("/ModDate", new PdfString(Encoding.ASCII.GetBytes(CommentByline.ToFile(now))));
        graph.Trailer.Set("/Info", graph.Add(written));

        // Not compressed, so that simple tools find it too (6.6.2.1).
        catalog.Set("/Metadata", graph.Add(PdfGraph.NewDict(("/Type", new PdfName("/Metadata")), ("/Subtype", new PdfName("/XML"))), XmpPacket.Write(facts)));
        AddOutputProfile(graph, catalog);
        return old is { HasMore: true };
    }

    private static void AddOutputProfile(PdfGraph graph, PdfDict catalog)
    {
        var profile = graph.AddStream(PdfGraph.NewDict(("/N", PdfGraph.Raw(3))), IccProfile.CreateSrgb());
        catalog.Set("/OutputIntents", PdfGraph.NewArray(graph.Add(PdfGraph.NewDict(
            ("/Type", new PdfName("/OutputIntent")),
            ("/S", new PdfName("/GTS_PDFA1")),
            ("/OutputConditionIdentifier", PdfText.ToPdf("sRGB")),
            ("/Info", PdfText.ToPdf("sRGB IEC61966-2.1")),
            ("/DestOutputProfile", profile)))));
    }
}
