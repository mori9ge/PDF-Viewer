using System.Text;
using PdfViewer.Core.Security;

namespace PdfViewer.Core.Archive;

/// <summary>
/// Checks a file against the rules of PDF/A-2b (ISO 19005-2:2011) before it may lie at its target (decision 192). It judges only what
/// this program writes and refuses the rest: attachments, form fields and output profiles other than RGB would be allowed under
/// conditions, but are never there. What it cannot judge counts as a violation, except for the points the README names.
/// </summary>
public static class ArchiveChecker
{
    private const int MaxString = 32767;
    private const int MaxName = 127;

    /// <summary>The violations in a finished file; none: it may be called PDF/A-2b.</summary>
    public static IReadOnlyList<ArchiveFinding> CheckFile(byte[] file, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        try
        {
            var findings = Check(PdfGraph.Read(file, cancellationToken), progress, cancellationToken);
            return HasRightFrame(file) ? findings : findings.Append(new ArchiveFinding(ArchiveIssue.FileFormat, 1)).ToList();
        }
        catch (PdfSyntaxException)
        {
            return new[] { new ArchiveFinding(ArchiveIssue.FileFormat, 1) };
        }
    }

    /// <summary>First and last bytes, and the identifier (6.1.2, 6.1.3).</summary>
    private static bool HasRightFrame(byte[] file)
    {
        var data = file.AsSpan();
        return data.StartsWith("%PDF-1."u8) && data[7] is >= (byte)'0' and <= (byte)'7' && data[8] == '\n' && data[9] == '%'
            && data.Slice(10, 4).IndexOfAnyInRange((byte)0, (byte)127) < 0
            && data.EndsWith("%%EOF\n"u8)
            && PdfFileTable.Read(file).Trailer["/ID"] is PdfArray { Items: [PdfString { Bytes.Length: > 0 }, PdfString { Bytes.Length: > 0 }] };
    }

    internal static IReadOnlyList<ArchiveFinding> Check(PdfGraph graph, IProgress<double>? progress, CancellationToken cancellationToken) => new Pass(graph, progress, cancellationToken).Run();

    // ---------------------------------------------------------------- shared with the conversion

    internal static bool IsAllowedAnnotation(string? kind) => kind is "/Text" or "/Link" or "/FreeText" or "/Line" or "/Square" or "/Circle" or "/Polygon" or "/PolyLine"
        or "/Highlight" or "/Underline" or "/Squiggly" or "/StrikeOut" or "/Stamp" or "/Caret" or "/Ink" or "/Popup" or "/Redact" or "/Watermark" or "/PrinterMark";

    internal static bool IsAllowedAction(PdfGraph graph, PdfDict action) => graph.Name(action["/S"]) switch
    {
        "/GoTo" or "/GoToR" or "/GoToE" or "/Thread" or "/URI" => true,
        "/Named" => graph.Name(action["/N"]) is "/NextPage" or "/PrevPage" or "/FirstPage" or "/LastPage",
        _ => false,
    };

    internal static bool IsBlendMode(string? mode) => mode is "/Normal" or "/Compatible" or "/Multiply" or "/Screen" or "/Overlay" or "/Darken" or "/Lighten" or "/ColorDodge" or "/ColorBurn"
        or "/HardLight" or "/SoftLight" or "/Difference" or "/Exclusion" or "/Hue" or "/Saturation" or "/Color" or "/Luminosity";

    /// <summary>The appearances of the annotations of a page.</summary>
    internal static IEnumerable<PdfObject> Appearances(PdfGraph graph, PdfDict page) =>
        (graph.Array(page["/Annots"])?.Items ?? new()).Select(a => graph.Stream(graph.Dict(graph.Dict(a)?["/AP"])?["/N"])).OfType<PdfObject>();

    private sealed class Pass(PdfGraph graph, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        private readonly ArchiveFindings _findings = new();
        private readonly List<PdfDict> _pages = new();

        public IReadOnlyList<ArchiveFinding> Run()
        {
            if (graph.Dict(graph.Trailer["/Root"]) is not { } catalog || !CollectPages(catalog["/Pages"], new(ReferenceEqualityComparer.Instance), 0))
            {
                return new[] { new ArchiveFinding(ArchiveIssue.Structure, 1) };
            }

            CheckCatalog(catalog);
            CheckMetadata(catalog);
            CheckOutputProfile(catalog);
            CheckLayers(graph.Dict(catalog["/OCProperties"]));
            _pages.ForEach(CheckPage);
            CheckObjects(catalog);
            CheckDrawing();
            return _findings.ToList();
        }

        private bool CollectPages(PdfValue? node, HashSet<PdfDict> seen, int depth)
        {
            if (depth > 64 || graph.Dict(node) is not { } dict || !seen.Add(dict))
            {
                return false;
            }

            if (graph.Array(dict["/Kids"]) is not { } kids)
            {
                _pages.Add(dict);
                return true;
            }

            return kids.Items.TrueForAll(k => CollectPages(k, seen, depth + 1));
        }

        private void Require(bool condition, ArchiveIssue issue)
        {
            if (!condition)
            {
                _findings.Add(issue);
            }
        }

        // ---------------------------------------------------------------- catalog

        /// <summary>6.1.12, 6.4, 6.5, 6.8, 6.10, 6.11.</summary>
        private void CheckCatalog(PdfDict catalog)
        {
            foreach (var key in new[] { "/AA", "/AcroForm", "/Requirements", "/NeedsRendering", "/Perms", "/AF", "/Collection" })
            {
                Require(catalog[key] is null, ArchiveIssue.ForbiddenContent);
            }

            if (graph.Dict(catalog["/Names"]) is { } names)
            {
                Require(names.Entries.TrueForAll(e => e.Key == "/Dests"), ArchiveIssue.ForbiddenContent);
            }
        }

        /// <summary>6.6.2, 6.6.4.</summary>
        private void CheckMetadata(PdfDict catalog)
        {
            var isMarked = graph.Stream(catalog["/Metadata"]) is { Value: PdfDict dict } stream
                && graph.Name(dict["/Type"]) == "/Metadata" && graph.Name(dict["/Subtype"]) == "/XML" && dict["/Filter"] is null
                && XmpPacket.Read(stream.Stream!) is { Part: "2", Conformance: "B", HasMore: false };
            Require(isMarked, ArchiveIssue.Marking);
        }

        /// <summary>6.2.3: exactly one, for PDF/A, with an RGB profile.</summary>
        private void CheckOutputProfile(PdfDict catalog)
        {
            var isRight = graph.Array(catalog["/OutputIntents"]) is { Items: [var only] } && graph.Dict(only) is { } intent
                && graph.Name(intent["/S"]) == "/GTS_PDFA1" && intent["/DestOutputProfileRef"] is null
                && graph.Stream(intent["/DestOutputProfile"]) is { } profile && StreamCodec.Decode(graph, profile) is { } data && IccProfile.Components(data, forOutput: true) == 3;
            Require(isRight, ArchiveIssue.OutputProfile);
        }

        /// <summary>6.9.</summary>
        private void CheckLayers(PdfDict? properties)
        {
            if (properties is null)
            {
                return;
            }

            var layers = (graph.Array(properties["/OCGs"])?.Items ?? new()).OfType<PdfRef>().Select(r => r.Number).ToHashSet();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var settings in new[] { properties["/D"] }.Concat(graph.Array(properties["/Configs"])?.Items ?? new()).Select(graph.Dict).OfType<PdfDict>())
            {
                var isNamed = graph.Resolve(settings["/Name"]) is PdfString { Bytes.Length: > 0 } name && names.Add(PdfText.TextOf(name));
                var order = graph.Array(settings["/Order"]);
                var listed = new HashSet<int>();
                if (order is not null)
                {
                    List(order, listed, 0);
                }

                Require(isNamed && settings["/AS"] is null && (order is null || layers.IsSubsetOf(listed)), ArchiveIssue.ForbiddenContent);
            }
        }

        private void List(PdfArray array, HashSet<int> numbers, int depth)
        {
            foreach (var item in array.Items)
            {
                if (item is PdfRef r)
                {
                    numbers.Add(r.Number);
                }

                if (depth < 32 && graph.Array(item) is { } nested)
                {
                    List(nested, numbers, depth + 1);
                }
            }
        }

        // ---------------------------------------------------------------- pages

        private void CheckPage(PdfDict page)
        {
            Require(page["/AA"] is null && page["/PresSteps"] is null && page["/AF"] is null, ArchiveIssue.ForbiddenContent);
            foreach (var key in new[] { "/MediaBox", "/CropBox", "/BleedBox", "/TrimBox", "/ArtBox" })
            {
                // 6.1.13: 3 to 14400 units
                var box = InheritedBox(page, key);
                var isRight = box is null ? key != "/MediaBox" : graph.Numbers(box, 4) is { } b && Math.Abs(b[2] - b[0]) is >= 3 and <= 14400 && Math.Abs(b[3] - b[1]) is >= 3 and <= 14400;
                Require(isRight, ArchiveIssue.PageSize);
            }

            foreach (var annotation in (graph.Array(page["/Annots"])?.Items ?? new()).Select(graph.Dict))
            {
                Require(annotation is not null && IsRight(annotation), ArchiveIssue.AnnotationRules);
            }
        }

        private PdfValue? InheritedBox(PdfDict page, string key)
        {
            var at = page;
            for (var i = 0; i < 64 && at is not null; i++)
            {
                if (at[key] is { } box)
                {
                    return box;
                }

                at = key is "/MediaBox" or "/CropBox" ? graph.Dict(at["/Parent"]) : null;
            }

            return null;
        }

        /// <summary>6.3.1 to 6.3.3, 6.5.</summary>
        private bool IsRight(PdfDict annotation)
        {
            var kind = graph.Name(annotation["/Subtype"]);
            var flags = graph.Integer(annotation["/F"]);
            if (!IsAllowedAnnotation(kind) || annotation["/AA"] is not null || (flags is null && kind != "/Popup") || (flags is { } f && (f & (1 | 2 | 4 | 32 | 256)) != 4))
            {
                return false;
            }

            if (graph.Dict(annotation["/AP"]) is { } looks)
            {
                return looks.Entries is [{ Key: "/N" }] && graph.Stream(looks["/N"]) is not null;
            }

            return annotation["/AP"] is null && (kind is "/Popup" or "/Link" || (graph.Numbers(annotation["/Rect"], 4) is { } r && r[0] == r[2] && r[1] == r[3]));
        }

        // ---------------------------------------------------------------- objects

        /// <summary>Limits, filters and forbidden entries wherever they stand (6.1.6 to 6.1.13, 6.2.5, 6.2.8, 6.2.9, 6.5.1).</summary>
        private void CheckObjects(PdfDict catalog)
        {
            var reachable = graph.Reachable();
            Require(reachable.Count <= PdfFileTable.MaxObjectNumber, ArchiveIssue.ContentLimits);
            foreach (var number in reachable)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var o = graph.Find(new PdfRef(number, 0));
                if (o is null)
                {
                    continue;
                }

                if (o is { Stream: not null, Value: PdfDict stream })
                {
                    CheckStream(o, stream, catalog);
                }

                CheckValue(o.Value);
            }
        }

        private void CheckValue(PdfValue value)
        {
            switch (value)
            {
                case PdfString s:
                    Require(s.Bytes.Length <= MaxString, ArchiveIssue.ContentLimits);
                    break;
                case PdfName n:
                    CheckName(n.Text);
                    break;
                case PdfRaw raw when raw.Text is not ("true" or "false" or "null"):
                    var number = PdfGraph.ParseNumber(raw.Text);
                    var isWhole = !raw.Text.Contains('.', StringComparison.Ordinal);
                    Require(number is { } n2 && Math.Abs(n2) <= (isWhole ? int.MaxValue : 3.403e38) && (n2 == 0 || Math.Abs(n2) >= 1.175e-38), ArchiveIssue.ContentLimits);
                    break;
                case PdfArray a:
                    a.Items.ForEach(CheckValue);
                    break;
                case PdfDict d:
                    // Every action names its kind; a script is one wherever it hangs.
                    Require(d["/JS"] is null || graph.Dict(d["/JS"]) is { }, ArchiveIssue.ForbiddenContent);
                    if (graph.Name(d["/Type"]) == "/Action" || graph.Name(d["/S"]) is "/JavaScript" or "/Launch" or "/Sound" or "/Movie" or "/Rendition" or "/ImportData" or "/ResetForm" or "/SubmitForm" or "/Hide" or "/SetOCGState" or "/Trans" or "/GoTo3DView" or "/URI" or "/Named")
                    {
                        Require(IsAllowedAction(graph, d), ArchiveIssue.ForbiddenContent);
                    }

                    Require(d["/EF"] is null || (d["/F"] is null && d["/UF"] is null), ArchiveIssue.ForbiddenContent);
                    d.Entries.ForEach(e =>
                    {
                        CheckName(e.Key);
                        CheckValue(e.Value);
                    });
                    break;
            }
        }

        private void CheckName(string name) => Require(name.Length <= MaxName || PdfGraph.Decode(name).Length <= MaxName, ArchiveIssue.ContentLimits);

        private void CheckStream(PdfObject o, PdfDict d, PdfDict catalog)
        {
            Require(d["/F"] is null && d["/FFilter"] is null && d["/FDecodeParms"] is null, ArchiveIssue.Structure);
            Require(
                StreamCodec.Filters(graph, d).TrueForAll(f => f is "/ASCIIHexDecode" or "/ASCII85Decode" or "/FlateDecode" or "/RunLengthDecode" or "/CCITTFaxDecode" or "/JBIG2Decode" or "/DCTDecode" or "/JPXDecode"),
                ArchiveIssue.Structure);
            Require(graph.Name(d["/Type"]) != "/Metadata" || ReferenceEquals(o, graph.Stream(catalog["/Metadata"])), ArchiveIssue.ForbiddenContent);
            switch (graph.Name(d["/Subtype"]))
            {
                case "/Form":
                    Require(d["/OPI"] is null && d["/PS"] is null && d["/Ref"] is null && d["/Subtype2"] is null, ArchiveIssue.ForbiddenContent);
                    break;
                case "/PS":
                    Require(false, ArchiveIssue.ForbiddenContent);
                    break;
                case "/Image":
                    CheckPicture(o, d);
                    break;
            }
        }

        private void CheckPicture(PdfObject o, PdfDict d)
        {
            var isMask = graph.IsTrue(d["/ImageMask"]);
            var bits = graph.Integer(d["/BitsPerComponent"]);
            Require(
                d["/Alternates"] is null && d["/OPI"] is null && !graph.IsTrue(d["/Interpolate"])
                && (d["/Intent"] is null || ContentScanner.IsIntent(graph.Name(d["/Intent"])))
                && (isMask ? bits is null or 1 : bits is null or 1 or 2 or 4 or 8 or 16),
                ArchiveIssue.Picture);
            if (StreamCodec.Filters(graph, d) is ["/JPXDecode"])
            {
                Require(Jpeg2000.IsAllowed(o.Stream, graph.Resolve(d["/ColorSpace"]) is not null), ArchiveIssue.Jpeg2000);
            }
        }

        // ---------------------------------------------------------------- drawing

        private void CheckDrawing()
        {
            var scan = new ContentScanner(graph, cancellationToken);
            for (var i = 0; i < _pages.Count; i++)
            {
                var page = _pages[i];
                progress?.Report((double)i / _pages.Count);
                scan.ScanPage(page);
                foreach (var form in Appearances(graph, page))
                {
                    scan.ScanForm(form);
                }

                if (graph.Dict(page["/Group"])?["/CS"] is { } space)
                {
                    scan.ColorSpaces.Add((space, graph.Dict(page["/Resources"])));
                }
            }

            scan.Finish();
            Require(scan.Borrowed.Count == 0, ArchiveIssue.ContentDamaged);
            foreach (var issue in scan.Issues)
            {
                _findings.Add(issue);
            }

            var colors = new ArchiveColors(graph);
            foreach (var (space, resources) in scan.ColorSpaces)
            {
                colors.Judge(space, resources);
            }

            foreach (var issue in colors.Issues)
            {
                _findings.Add(issue);
            }

            foreach (var state in scan.GraphicsStates)
            {
                CheckGraphicsState(state, colors.HasCmykProfile);
            }

            foreach (var (font, use) in scan.Fonts)
            {
                CheckFont(font, use);
            }
        }

        /// <summary>6.2.5, 6.2.6, 6.2.10, 6.2.4.2.</summary>
        private void CheckGraphicsState(PdfDict state, bool hasCmykProfile)
        {
            Require(
                state["/TR"] is null && (state["/TR2"] is null || graph.Name(state["/TR2"]) == "/Default") && state["/HTP"] is null && (state["/HT"] is null || graph.Name(state["/HT"]) == "/Default")
                && (state["/RI"] is null || ContentScanner.IsIntent(graph.Name(state["/RI"])))
                && !(hasCmykProfile && graph.Integer(state["/OPM"]) == 1),
                ArchiveIssue.ForbiddenContent);
            Require(state["/BM"] is null || IsBlendMode(graph.Name(state["/BM"])), ArchiveIssue.Transparency);
        }

        private void CheckFont(ArchiveFont font, FontUse use)
        {
            var name = ArchiveConverter.DisplayName(font.Name);
            Require(font.IsType3 || ArchiveColors.IsUtf8(PdfGraph.Encode(font.Name)), ArchiveIssue.FontEntries);
            var issue = font.Judge(use) switch
            {
                FontProblem.None => (ArchiveIssue?)null,
                FontProblem.NotEmbedded => ArchiveIssue.FontNotEmbedded,
                FontProblem.Damaged => ArchiveIssue.FontDamaged,
                FontProblem.GlyphMissing => ArchiveIssue.GlyphsMissing,
                FontProblem.Widths => ArchiveIssue.FontWidths,
                FontProblem.NotCheckable => ArchiveIssue.FontNotCheckable,
                _ => ArchiveIssue.FontEntries,
            };
            if (issue is { } found)
            {
                _findings.Add(found, name);
            }
        }
    }
}
