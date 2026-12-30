using System.Globalization;
using System.Text;
using PdfViewer.Core.Security;

namespace PdfViewer.Core.Archive;

/// <summary>Annotations and form fields (ISO 19005-2, 6.3 and 6.4).</summary>
public sealed partial class ArchiveConverter
{
    private const int FlagInvisible = 1;
    private const int FlagHidden = 2;
    private const int FlagPrint = 4;
    private const int FlagNoView = 32;
    private const int FlagToggleNoView = 256;

    /// <summary>Annotations that are no longer in the file, by object number.</summary>
    private readonly HashSet<int> _gone = new();

    private void CleanAnnotations(PdfDict page)
    {
        if (_graph.Array(page["/Annots"]) is not { } annotations)
        {
            page.Remove("/Annots");
            return;
        }

        var kept = new List<PdfValue>();
        var burnt = new List<(PdfRef Form, string Matrix)>();
        foreach (var item in annotations.Items)
        {
            if (_graph.Dict(item) is not { } annotation)
            {
                continue;
            }

            if (Keeps(annotation))
            {
                CleanAnnotation(annotation);
                kept.Add(item);
                continue;
            }

            if (_graph.Name(annotation["/Subtype"]) != "/FileAttachment" && Appearance(annotation) is { } look && IsShown(annotation))
            {
                if (look.Value is PdfDict form && form["/Resources"] is null && _graph.Dict(_graph.Dict(_catalog["/AcroForm"])?["/DR"]) is { } shared)
                {
                    form.Set("/Resources", shared);
                }

                if (Placement(annotation, (PdfDict)look.Value) is { } matrix)
                {
                    burnt.Add((new PdfRef(look.Number, 0), matrix));
                }
            }

            if (item is PdfRef r)
            {
                _gone.Add(r.Number);
            }
        }

        if (kept.Count > 0)
        {
            page.Set("/Annots", new PdfArray(kept));
        }
        else
        {
            page.Remove("/Annots");
        }

        Burn(page, burnt);
    }

    /// <summary>False for form fields and for kinds PDF/A does not know; what they look like becomes part of the page.</summary>
    private bool Keeps(PdfDict annotation)
    {
        var kind = _graph.Name(annotation["/Subtype"]);
        if (kind == "/Widget")
        {
            var isSignature = _graph.Name(Inherited(annotation, "/FT")) == "/Sig";
            if (!isSignature)
            {
                _findings.Add(ArchiveIssue.FormFields);
            }
            else if (_graph.Dict(Inherited(annotation, "/V")) is not null)
            {
                _findings.Add(ArchiveIssue.Signatures);
            }

            return false;
        }

        if (ArchiveChecker.IsAllowedAnnotation(kind))
        {
            return true;
        }

        _findings.Add(kind == "/FileAttachment" ? ArchiveIssue.Attachments : ArchiveIssue.Multimedia);
        return false;
    }

    /// <summary>A value of a field, or of the fields above it.</summary>
    private PdfValue? Inherited(PdfDict field, string key)
    {
        var at = field;
        for (var i = 0; i < 32; i++)
        {
            if (at[key] is { } value)
            {
                return value;
            }

            if (_graph.Dict(at["/Parent"]) is not { } parent)
            {
                return null;
            }

            at = parent;
        }

        return null;
    }

    private bool IsShown(PdfDict annotation) => ((_graph.Integer(annotation["/F"]) ?? 0) & (FlagHidden | FlagNoView)) == 0;

    private void CleanAnnotation(PdfDict annotation)
    {
        var kind = _graph.Name(annotation["/Subtype"]);
        if (annotation.Remove("/AA"))
        {
            _findings.Add(ArchiveIssue.Actions);
        }

        CleanAction(annotation, "/A");
        CleanAction(annotation, "/PA");
        annotation.Remove("/AF");
        var flags = _graph.Integer(annotation["/F"]) ?? 0;
        var isShown = IsShown(annotation);
        annotation.Set("/F", PdfGraph.Raw((flags & ~(FlagInvisible | FlagHidden | FlagNoView | FlagToggleNoView)) | FlagPrint));
        if (kind == "/Popup")
        {
            annotation.Remove("/AP");
            return;
        }

        // Answers and states of a comment are always hidden: viewers show them with it, never on the page.
        var isAnswer = kind == "/Text" && annotation["/IRT"] is not null;
        var look = isShown ? Appearance(annotation) : null;
        annotation.Remove("/AP");
        annotation.Remove("/AS");
        if (look is not null)
        {
            annotation.Set("/AP", PdfGraph.NewDict(("/N", new PdfRef(look.Number, 0))));
            if ((flags & FlagPrint) == 0 && kind != "/Link")
            {
                _findings.Add(ArchiveIssue.AnnotationsPrinted);
            }

            return;
        }

        if (kind == "/Link")
        {
            return; // needs none; the border is drawn by the viewer
        }

        if (kind == "/Text" && isShown && !isAnswer)
        {
            annotation.Set("/AP", PdfGraph.NewDict(("/N", NoteLook())));
            return;
        }

        if (!isAnswer)
        {
            _findings.Add(isShown ? ArchiveIssue.AnnotationsWithoutLook : ArchiveIssue.HiddenAnnotations);
        }

        annotation.Set("/AP", PdfGraph.NewDict(("/N", _empty ??= Form("0 0 1 1", string.Empty))));
    }

    private PdfRef? _empty;
    private PdfRef? _note;

    /// <summary>A sheet of paper with lines, for notes whose sign every viewer drew for itself.</summary>
    private PdfRef NoteLook() => _note ??= Form("0 0 20 20", "1 0.93 0.55 rg 0.35 G 1 w 2.5 2.5 15 15 re B 5.5 13 m 14.5 13 l 5.5 10 m 14.5 10 l 5.5 7 m 11.5 7 l S");

    private PdfRef Form(string box, string content) => _graph.AddStream(
        PdfGraph.NewDict(
            ("/Type", new PdfName("/XObject")),
            ("/Subtype", new PdfName("/Form")),
            ("/BBox", new PdfArray(box.Split(' ').Select(v => (PdfValue)new PdfRaw(v)).ToList())),
            ("/Resources", PdfGraph.NewDict())),
        Encoding.ASCII.GetBytes(content));

    /// <summary>The normal appearance in the current state, or null.</summary>
    private PdfObject? Appearance(PdfDict annotation)
    {
        var normal = _graph.Dict(annotation["/AP"])?["/N"];
        if (_graph.Stream(normal) is null && _graph.Dict(normal) is { } states)
        {
            normal = _graph.Name(annotation["/AS"]) is { } state ? states[state] : null;
        }

        if (_graph.Stream(normal) is not { } look)
        {
            return null;
        }

        var form = (PdfDict)look.Value;
        form.Set("/Type", new PdfName("/XObject"));
        form.Set("/Subtype", new PdfName("/Form"));
        return _graph.Numbers(form["/BBox"], 4) is null ? null : look;
    }

    /// <summary>The matrix that puts an appearance into the rectangle of its annotation (ISO 32000-1, 12.5.5), or null if nothing is to be seen.</summary>
    private string? Placement(PdfDict annotation, PdfDict form)
    {
        if (_graph.Numbers(annotation["/Rect"], 4) is not { } rect || _graph.Numbers(form["/BBox"], 4) is not { } box)
        {
            return null;
        }

        var m = _graph.Numbers(form["/Matrix"], 6) ?? new double[] { 1, 0, 0, 1, 0, 0 };
        var corners = new[] { (box[0], box[1]), (box[2], box[1]), (box[0], box[3]), (box[2], box[3]) }
            .Select(p => (X: (m[0] * p.Item1) + (m[2] * p.Item2) + m[4], Y: (m[1] * p.Item1) + (m[3] * p.Item2) + m[5])).ToArray();
        var (left, bottom, right, top) = (corners.Min(p => p.X), corners.Min(p => p.Y), corners.Max(p => p.X), corners.Max(p => p.Y));
        var (x, y) = (Math.Min(rect[0], rect[2]), Math.Min(rect[1], rect[3]));
        var (width, height) = (Math.Abs(rect[2] - rect[0]), Math.Abs(rect[3] - rect[1]));
        if (right - left <= 0 || top - bottom <= 0 || width <= 0 || height <= 0)
        {
            return null;
        }

        var (sx, sy) = (width / (right - left), height / (top - bottom));
        return string.Create(CultureInfo.InvariantCulture, $"{sx:0.######} 0 0 {sy:0.######} {x - (left * sx):0.####} {y - (bottom * sy):0.####} cm");
    }

    /// <summary>Draws forms on top of the page, whatever state its own content leaves behind.</summary>
    private void Burn(PdfDict page, List<(PdfRef Form, string Matrix)> forms)
    {
        if (forms.Count == 0)
        {
            return;
        }

        var resources = _graph.Dict(page["/Resources"])!;
        var objects = new PdfDict(_graph.Dict(resources["/XObject"])?.Entries.ToList() ?? new());
        resources.Set("/XObject", objects);
        var own = _graph.Array(page["/Contents"])?.Items ?? (_graph.Stream(page["/Contents"]) is null ? new List<PdfValue>() : new List<PdfValue> { page["/Contents"]! });
        var end = new StringBuilder("\n");
        for (var i = 0; i <= OpenStates(own); i++)
        {
            end.Append("Q ");
        }

        foreach (var (form, matrix) in forms)
        {
            var name = "/PvField1";
            for (var i = 2; objects[name] is not null; i++)
            {
                name = string.Create(CultureInfo.InvariantCulture, $"/PvField{i}");
            }

            objects.Set(name, form);
            end.Append("\nq ").Append(matrix).Append(' ').Append(name).Append(" Do Q");
        }

        page.Set("/Contents", new PdfArray(own
            .Prepend(_graph.AddStream(PdfGraph.NewDict(), "q\n"u8.ToArray()))
            .Append(_graph.AddStream(PdfGraph.NewDict(), Encoding.ASCII.GetBytes(end.ToString())))
            .ToList()));
    }

    /// <summary>How many "q" of a page have no "Q".</summary>
    private int OpenStates(List<PdfValue> contents)
    {
        var open = 0;
        foreach (var stream in contents.Select(c => _graph.Stream(c)).OfType<PdfObject>())
        {
            var tokens = new ContentTokenizer(StreamCodec.Decode(_graph, stream) ?? System.Array.Empty<byte>());
            for (var token = tokens.Next(); token.Kind != ContentTokenKind.End; token = tokens.Next())
            {
                open = token is { Kind: ContentTokenKind.Word, Text: "q" } ? open + 1 : token is { Kind: ContentTokenKind.Word, Text: "Q" } ? Math.Max(0, open - 1) : open;
            }
        }

        return open;
    }

    /// <summary>The form is part of the pages now; nothing may still refer to its fields.</summary>
    private void RemoveForm()
    {
        _catalog.Remove("/AcroForm");
        if (_gone.Count == 0)
        {
            return;
        }

        foreach (var number in _graph.Reachable())
        {
            Forget(_graph.Find(new PdfRef(number, 0))!.Value);
        }
    }

    private void Forget(PdfValue value)
    {
        switch (value)
        {
            case PdfArray a:
                a.Items.RemoveAll(IsGone);
                a.Items.ForEach(Forget);
                break;
            case PdfDict d:
                d.Entries.RemoveAll(e => IsGone(e.Value));
                d.Entries.ForEach(e => Forget(e.Value));
                break;
        }
    }

    /// <summary>A removed annotation, or the place of one in the structure of the document.</summary>
    private bool IsGone(PdfValue value) => (value is PdfRef r && _gone.Contains(r.Number))
        || (_graph.Resolve(value) is PdfDict d && d["/Obj"] is PdfRef o && _gone.Contains(o.Number) && _graph.Name(d["/Type"]) == "/OBJR");
}
