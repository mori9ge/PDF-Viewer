using PdfViewer.Core.Security;

namespace PdfViewer.Core.Archive;

/// <summary>
/// Goes through everything that is drawn: page contents, forms, patterns, soft masks, Type 3 glyphs and the appearances of annotations. It
/// notes which fonts show which characters and which color spaces, pictures and graphics states are used, and what in the content itself
/// breaks PDF/A. It changes nothing; the conversion and the check of the finished file use the same scanner.
/// </summary>
internal sealed class ContentScanner(PdfGraph graph, CancellationToken cancellationToken)
{
    private const int MaxDepth = 40;

    /// <summary>ISO 32000-1, table C.1.</summary>
    private const int MaxNesting = 28;

    private static readonly HashSet<string> Operators = new(
        "b B b* B* BDC BI BMC BT BX c cm CS cs d d0 d1 Do DP EMC ET EX f F f* G g gs h i j J K k l m M MP n q Q re RG rg ri s S SC sc SCN scn sh T* Tc Td TD Tf Tj TJ TL Tm Tr Ts Tw Tz v w W W* y ' \"".Split(' '),
        StringComparer.Ordinal);

    private readonly Dictionary<PdfDict, (ArchiveFont Font, FontUse Use, PdfDict? Resources)> _fonts = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<(object Stream, object? Font, bool Hidden, object? Resources)> _done = new();
    private readonly HashSet<(PdfDict, string)> _glyphs = new();
    private int _depth;

    /// <summary>What a stream inherits from where it is drawn.</summary>
    private struct State
    {
        public PdfDict? Font;
        public bool Hidden;
    }

    public IEnumerable<(ArchiveFont Font, FontUse Use)> Fonts => _fonts.Values.Select(f => (f.Font, f.Use));

    /// <summary>Color spaces with the resources in force: a default color space there replaces a device color space.</summary>
    public HashSet<(PdfValue Space, PdfDict? Resources)> ColorSpaces { get; } = new(SpaceComparer.Instance);

    public HashSet<PdfObject> Pictures { get; } = new(ReferenceEqualityComparer.Instance);

    public HashSet<PdfDict> GraphicsStates { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>Forms without resources of their own that refer to some, and the ones they get from where they are drawn (null: several).</summary>
    public Dictionary<PdfDict, PdfDict?> Borrowed { get; } = new(ReferenceEqualityComparer.Instance);

    public HashSet<ArchiveIssue> Issues { get; } = new();

    public void ScanPage(PdfDict page)
    {
        using var content = new MemoryStream();
        var parts = graph.Array(page["/Contents"])?.Items ?? new List<PdfValue> { page["/Contents"] ?? new PdfRaw("null") };
        foreach (var part in parts)
        {
            if (graph.Stream(part) is not { } stream)
            {
                if (graph.Resolve(part) is not null)
                {
                    Issues.Add(ArchiveIssue.ContentDamaged);
                }

                continue;
            }

            content.Write(Decode(stream));
            content.WriteByte((byte)'\n');
        }

        Scan(content.ToArray(), graph.Dict(page["/Resources"]), null, default);
    }

    /// <summary>A form XObject drawn on its own: the appearance of an annotation.</summary>
    public void ScanForm(PdfObject form) => ScanForm(form, null, default);

    /// <summary>The glyphs of Type 3 fonts; they can show text again. Last.</summary>
    public void Finish()
    {
        for (var again = true; again;)
        {
            again = false;
            foreach (var (dict, entry) in _fonts.Where(f => f.Value.Font.IsType3).ToList())
            {
                var procedures = graph.Dict(dict["/CharProcs"]);
                foreach (var code in entry.Use.Visible.Concat(entry.Use.Invisible).ToList())
                {
                    if (entry.Font.GlyphName(code) is { } name && _glyphs.Add((dict, name)) && graph.Stream(procedures?[PdfGraph.Encode(name)]) is { } glyph)
                    {
                        Scan(Decode(glyph), graph.Dict(dict["/Resources"]) ?? entry.Resources, null, default);
                        again = true;
                    }
                }
            }
        }
    }

    private byte[] Decode(PdfObject stream)
    {
        if (StreamCodec.Decode(graph, stream) is { } data)
        {
            return data;
        }

        Issues.Add(ArchiveIssue.ContentDamaged);
        return System.Array.Empty<byte>();
    }

    private void ScanForm(PdfObject form, PdfDict? around, State state)
    {
        var dict = (PdfDict)form.Value;
        var own = graph.Dict(dict["/Resources"]);
        var resources = own ?? around;
        if (!_done.Add((form, state.Font, state.Hidden, resources)))
        {
            return;
        }

        if (graph.Dict(dict["/Group"]) is { } group && group["/CS"] is { } space)
        {
            Use(space, resources);
        }

        Scan(Decode(form), resources, own is null ? dict : null, state);
    }

    /// <param name="borrower">The dictionary of a stream that has no resources of its own.</param>
    private void Scan(byte[] content, PdfDict? resources, PdfDict? borrower, State state)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_depth >= MaxDepth)
        {
            Issues.Add(ArchiveIssue.ContentLimits);
            return;
        }

        _depth++;
        try
        {
            new Run(this, new ContentTokenizer(content), resources, borrower, state).Go();
        }
        finally
        {
            _depth--;
        }
    }

    private void Use(PdfValue space, PdfDict? resources) => ColorSpaces.Add((space, resources));

    private void UseFont(PdfDict font, PdfDict? resources, ReadOnlySpan<byte> text, bool hidden)
    {
        if (!_fonts.TryGetValue(font, out var entry))
        {
            _fonts.Add(font, entry = (new ArchiveFont(graph, font), new FontUse(), resources));
        }

        entry.Font.Read(text, hidden ? entry.Use.Invisible : entry.Use.Visible);
    }

    /// <summary>One content stream.</summary>
    private sealed class Run(ContentScanner owner, ContentTokenizer tokens, PdfDict? resources, PdfDict? borrower, State state)
    {
        private readonly List<ContentToken> _operands = new();
        private readonly Stack<State> _saved = new();
        private int _count;

        private PdfGraph Graph => owner.Graph;

        public void Go()
        {
            while (true)
            {
                var token = tokens.Next();
                switch (token.Kind)
                {
                    case ContentTokenKind.End:
                        return;
                    case ContentTokenKind.Invalid:
                        owner.Issues.Add(ArchiveIssue.ContentDamaged);
                        break;
                    case ContentTokenKind.Word when token.Text is not ("true" or "false" or "null"):
                        if ((++_count & 0xFFF) == 0)
                        {
                            owner.Check();
                        }

                        Execute(token.Text);
                        _operands.Clear();
                        break;
                    default:
                        Inspect(token);
                        _operands.Add(token);
                        break;
                }
            }
        }

        private void Inspect(ContentToken token)
        {
            if (token.IsOddHex)
            {
                owner.Issues.Add(ArchiveIssue.ContentDamaged);
            }

            if (token.Bytes?.Length > 32767 || (token.Kind == ContentTokenKind.Name && token.Text.Length > 128) || (token.Kind == ContentTokenKind.Number && Math.Abs(token.Number) > int.MaxValue))
            {
                owner.Issues.Add(ArchiveIssue.ContentLimits);
            }
        }

        private string? LastName => _operands.Count > 0 && _operands[^1].Kind == ContentTokenKind.Name ? _operands[^1].Text : null;

        /// <summary>A named resource. Notes that a stream without resources needs those of its surroundings.</summary>
        private PdfValue? Resource(string category, string? name)
        {
            if (name is null)
            {
                owner.Issues.Add(ArchiveIssue.ContentDamaged);
                return null;
            }

            if (borrower is not null)
            {
                owner.Borrowed[borrower] = owner.Borrowed.TryGetValue(borrower, out var known) && !ReferenceEquals(known, resources) ? null : resources;
            }

            var value = Graph.Dict(resources?[category])?[name];
            if (Graph.Resolve(value) is null)
            {
                owner.Issues.Add(ArchiveIssue.ContentDamaged);
                return null;
            }

            return value;
        }

        private void Execute(string name)
        {
            switch (name)
            {
                case "q":
                    _saved.Push(state);
                    if (_saved.Count > MaxNesting)
                    {
                        owner.Issues.Add(ArchiveIssue.ContentLimits);
                    }

                    break;
                case "Q":
                    if (_saved.TryPop(out var saved))
                    {
                        state = saved;
                    }

                    break;
                case "Tf":
                    var fontName = _operands.Count >= 2 && _operands[^2].Kind == ContentTokenKind.Name ? _operands[^2].Text : null;
                    state.Font = Graph.Dict(Resource("/Font", fontName));
                    break;
                case "Tr":
                    state.Hidden = _operands.Count > 0 && _operands[^1].Number is 3;
                    break;
                case "Tj" or "'" or "\"" or "TJ":
                    ShowText();
                    break;
                case "gs":
                    if (Graph.Dict(Resource("/ExtGState", LastName)) is { } graphics)
                    {
                        UseState(graphics);
                    }

                    break;
                case "Do":
                    Draw(Resource("/XObject", LastName));
                    break;
                case "g" or "G":
                    owner.Use(new PdfName("/DeviceGray"), resources);
                    break;
                case "rg" or "RG":
                    owner.Use(new PdfName("/DeviceRGB"), resources);
                    break;
                case "k" or "K":
                    owner.Use(new PdfName("/DeviceCMYK"), resources);
                    break;
                case "cs" or "CS":
                    UseSpace(LastName);
                    break;
                case "scn" or "SCN" when LastName is { } pattern:
                    UsePattern(Resource("/Pattern", pattern));
                    break;
                case "sh":
                    UseShading(Graph.Dict(Resource("/Shading", LastName)));
                    break;
                case "ri" when !IsIntent(LastName):
                    owner.Issues.Add(ArchiveIssue.ContentDamaged);
                    break;
                case "BI":
                    ReadInlinePicture();
                    break;
                default:
                    if (!Operators.Contains(name))
                    {
                        owner.Issues.Add(ArchiveIssue.ContentDamaged);
                    }

                    break;
            }
        }

        private void ShowText()
        {
            foreach (var operand in _operands)
            {
                if (operand.Bytes is not { Length: > 0 } text)
                {
                    continue;
                }

                if (state.Font is null)
                {
                    owner.Issues.Add(ArchiveIssue.ContentDamaged);
                    return;
                }

                owner.UseFont(state.Font, resources, text, state.Hidden);
            }
        }

        private void UseSpace(string? name)
        {
            if (name is "/DeviceGray" or "/DeviceRGB" or "/DeviceCMYK" or "/Pattern")
            {
                owner.Use(new PdfName(name), resources);
            }
            else if (Resource("/ColorSpace", name) is { } space)
            {
                owner.Use(space, resources);
            }
        }

        private void UseState(PdfDict graphics)
        {
            owner.GraphicsStates.Add(graphics);
            if (Graph.Array(graphics["/Font"]) is { Items.Count: > 0 } font)
            {
                state.Font = Graph.Dict(font.Items[0]);
            }

            if (Graph.Dict(graphics["/SMask"]) is { } mask && Graph.Stream(mask["/G"]) is { } group)
            {
                owner.ScanForm(group, resources, default);
            }
        }

        private void Draw(PdfValue? value)
        {
            if (value is null)
            {
                return;
            }

            if (Graph.Stream(value) is not { } stream)
            {
                owner.Issues.Add(ArchiveIssue.ContentDamaged);
                return;
            }

            var dict = (PdfDict)stream.Value;
            switch (Graph.Name(dict["/Subtype"]))
            {
                case "/Form":
                    owner.ScanForm(stream, resources, state);
                    break;
                case "/Image":
                    UsePicture(stream);
                    break;
                default:
                    owner.Issues.Add(ArchiveIssue.ForbiddenContent);
                    break;
            }
        }

        private void UsePicture(PdfObject picture)
        {
            var dict = (PdfDict)picture.Value;
            if (dict["/ColorSpace"] is { } space && !Graph.IsTrue(dict["/ImageMask"]))
            {
                owner.Use(space, resources);
            }

            if (!owner.Pictures.Add(picture))
            {
                return;
            }

            foreach (var key in new[] { "/SMask", "/Mask" })
            {
                if (Graph.Stream(dict[key]) is { } mask)
                {
                    UsePicture(mask);
                }
            }
        }

        private void UsePattern(PdfValue? value)
        {
            if (Graph.Dict(value) is not { } pattern)
            {
                return;
            }

            if (Graph.Integer(pattern["/PatternType"]) == 2)
            {
                UseShading(Graph.Dict(pattern["/Shading"]));
                if (Graph.Dict(pattern["/ExtGState"]) is { } graphics)
                {
                    owner.GraphicsStates.Add(graphics);
                }
            }
            else if (Graph.Stream(value) is { } tiles)
            {
                owner.ScanForm(tiles, resources, default);
            }
        }

        private void UseShading(PdfDict? shading)
        {
            if (shading?["/ColorSpace"] is { } space)
            {
                owner.Use(space, resources);
            }
        }

        /// <summary>From BI to EI; the data lies between ID and a white space before EI.</summary>
        private void ReadInlinePicture()
        {
            var entries = new Dictionary<string, List<ContentToken>>(StringComparer.Ordinal);
            var values = new List<ContentToken>();
            var nested = 0;
            for (var token = tokens.Next(); token.Text != "ID" || token.Kind != ContentTokenKind.Word; token = tokens.Next())
            {
                if (token.Kind == ContentTokenKind.End)
                {
                    owner.Issues.Add(ArchiveIssue.ContentDamaged);
                    return;
                }

                Inspect(token);
                nested += token.Kind is ContentTokenKind.ArrayStart or ContentTokenKind.DictStart ? 1 : token.Kind is ContentTokenKind.ArrayEnd or ContentTokenKind.DictEnd ? -1 : 0;
                if (token.Kind == ContentTokenKind.Name && nested == 0 && values.Count == 0)
                {
                    values = new List<ContentToken>();
                    entries[token.Text] = values;
                    var value = tokens.Next();
                    var open = 0;
                    do
                    {
                        Inspect(value);
                        open += value.Kind is ContentTokenKind.ArrayStart or ContentTokenKind.DictStart ? 1 : value.Kind is ContentTokenKind.ArrayEnd or ContentTokenKind.DictEnd ? -1 : 0;
                        values.Add(value);
                        value = open > 0 ? tokens.Next() : value;
                    }
                    while (open > 0 && value.Kind != ContentTokenKind.End);
                    values = new List<ContentToken>();
                }
            }

            List<ContentToken>? Entry(string name, string shortName) => entries.GetValueOrDefault(name) ?? entries.GetValueOrDefault(shortName);
            var filters = (Entry("/Filter", "/F") ?? new List<ContentToken>()).Where(t => t.Kind == ContentTokenKind.Name).Select(t => t.Text).ToList();
            if (filters.Exists(f => f is not ("/ASCIIHexDecode" or "/AHx" or "/ASCII85Decode" or "/A85" or "/FlateDecode" or "/Fl" or "/RunLengthDecode" or "/RL" or "/CCITTFaxDecode" or "/CCF" or "/DCTDecode" or "/DCT"))
                || Entry("/Interpolate", "/I") is [{ Text: "true" }]
                || (Entry("/Intent", "/Intent") is [var intent] && !IsIntent(intent.Text)))
            {
                owner.Issues.Add(ArchiveIssue.Picture);
            }

            var space = Entry("/ColorSpace", "/CS");
            foreach (var name in (space ?? new List<ContentToken>()).Where(t => t.Kind == ContentTokenKind.Name).Select(t => t.Text))
            {
                switch (name)
                {
                    case "/G" or "/DeviceGray" or "/CalGray":
                        owner.Use(new PdfName("/DeviceGray"), resources);
                        break;
                    case "/RGB" or "/DeviceRGB" or "/CalRGB":
                        owner.Use(new PdfName("/DeviceRGB"), resources);
                        break;
                    case "/CMYK" or "/DeviceCMYK":
                        owner.Use(new PdfName("/DeviceCMYK"), resources);
                        break;
                    case "/I" or "/Indexed":
                        break;
                    default:
                        UseSpace(name);
                        break;
                }
            }

            SkipInlineData();
        }

        private void SkipInlineData()
        {
            var data = tokens.Data;
            for (var at = tokens.Position + 1; at + 2 < data.Length + 1; at++)
            {
                if (at + 1 < data.Length && data[at] == 'E' && data[at + 1] == 'I' && PdfParser.IsWhite(data[at - 1]) && (at + 2 >= data.Length || PdfParser.IsWhite(data[at + 2])) && LooksLikeContent(data, at + 2))
                {
                    tokens.Position = at + 2;
                    return;
                }
            }

            owner.Issues.Add(ArchiveIssue.ContentDamaged);
            tokens.Position = data.Length;
        }

        /// <summary>"EI" can also occur in the data: what follows the real one is text.</summary>
        private static bool LooksLikeContent(byte[] data, int at)
        {
            for (var i = at; i < Math.Min(data.Length, at + 12); i++)
            {
                if (data[i] is > 126 or (< 32 and not (0 or 9 or 10 or 12 or 13)))
                {
                    return false;
                }
            }

            return true;
        }
    }

    public static bool IsIntent(string? name) => name is "/RelativeColorimetric" or "/AbsoluteColorimetric" or "/Perceptual" or "/Saturation";

    private PdfGraph Graph => graph;

    private void Check() => cancellationToken.ThrowIfCancellationRequested();

    /// <summary>Names by their text, everything else by identity.</summary>
    private sealed class SpaceComparer : IEqualityComparer<(PdfValue Space, PdfDict? Resources)>
    {
        public static readonly SpaceComparer Instance = new();

        public bool Equals((PdfValue Space, PdfDict? Resources) x, (PdfValue Space, PdfDict? Resources) y) =>
            ReferenceEquals(x.Resources, y.Resources) && (ReferenceEquals(x.Space, y.Space) || (x.Space, y.Space) switch
            {
                (PdfName a, PdfName b) => a.Text == b.Text,
                (PdfRef a, PdfRef b) => a.Number == b.Number,
                _ => false,
            });

        public int GetHashCode((PdfValue Space, PdfDict? Resources) value) => value.Space switch
        {
            PdfName n => n.Text.GetHashCode(StringComparison.Ordinal),
            PdfRef r => r.Number,
            _ => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value.Space),
        };
    }
}
