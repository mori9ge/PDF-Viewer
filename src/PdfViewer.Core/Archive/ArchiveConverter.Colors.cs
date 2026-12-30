using System.Globalization;
using System.Text;
using PdfViewer.Core.Security;

namespace PdfViewer.Core.Archive;

/// <summary>Color spaces (ISO 19005-2, 6.2.4): CMYK gets a profile, damaged profiles are replaced, equal spot colors become one.</summary>
public sealed partial class ArchiveConverter
{
    private PdfArray? _cmyk;

    private PdfArray Cmyk => _cmyk ??= PdfGraph.NewArray(
        new PdfName("/ICCBased"),
        _graph.AddStream(PdfGraph.NewDict(("/N", PdfGraph.Raw(4))), IccProfile.CreateCmyk(ShownCmyk())));

    /// <summary>What PDFium shows for the ink combinations of <see cref="IccProfile.CreateCmyk"/>: a sheet with a small square of each.</summary>
    private byte[] ShownCmyk()
    {
        const int Side = IccProfile.CmykSteps * IccProfile.CmykSteps;
        const int Square = 4;
        var content = new StringBuilder();
        for (var i = 0; i < IccProfile.CmykColors; i++)
        {
            var ink = new double[4];
            for (int k = 3, rest = i; k >= 0; k--, rest /= IccProfile.CmykSteps)
            {
                ink[k] = rest % IccProfile.CmykSteps / (IccProfile.CmykSteps - 1.0);
            }

            content.Append(CultureInfo.InvariantCulture, $"{ink[0]} {ink[1]} {ink[2]} {ink[3]} k {i % Side * Square} {(Side - 1 - (i / Side)) * Square} {Square} {Square} re f\n");
        }

        var pixels = _helper.Draw(OnePage(PdfGraph.NewDict(), content.ToString(), Side * Square), Side * Square, Side * Square)
            ?? throw new PdfSyntaxException("Die CMYK-Farben konnten nicht bestimmt werden.");
        var colors = new byte[3 * IccProfile.CmykColors];
        for (var i = 0; i < IccProfile.CmykColors; i++)
        {
            var at = 4 * ((((i / Side * Square) + (Square / 2)) * Side * Square) + (i % Side * Square) + (Square / 2));
            (colors[3 * i], colors[(3 * i) + 1], colors[(3 * i) + 2]) = (pixels[at + 2], pixels[at + 1], pixels[at]);
        }

        return colors;
    }

    private void CleanColorSpaces()
    {
        var colors = new ArchiveColors(_graph);
        foreach (var number in _graph.Reachable())
        {
            _cancellationToken.ThrowIfCancellationRequested();
            VisitColors(_graph.Find(new PdfRef(number, 0))!.Value, colors);
        }
    }

    private void VisitColors(PdfValue value, ArchiveColors colors)
    {
        switch (value)
        {
            case PdfDict d:
                // Wherever this name is a value of an entry, it is a color space.
                for (var i = 0; i < d.Entries.Count; i++)
                {
                    if (d.Entries[i].Value is PdfName { Text: "/DeviceCMYK" })
                    {
                        d.Entries[i] = new(d.Entries[i].Key, Cmyk);
                        _findings.Add(ArchiveIssue.CmykDefined);
                    }
                }

                d.Entries.ToList().ForEach(e => VisitColors(e.Value, colors));
                break;
            case PdfArray { Items.Count: > 0 } a:
                VisitArray(a, colors);
                a.Items.ToList().ForEach(i => VisitColors(i, colors));
                break;
        }
    }

    private void VisitArray(PdfArray a, ArchiveColors colors)
    {
        var items = a.Items;
        var place = _graph.Name(items[0]) switch
        {
            "/Indexed" or "/Pattern" => 1,
            "/Separation" or "/DeviceN" => 2,
            "/DeviceCMYK" when items.Count == 1 => 0,
            _ => -1,
        };
        if (place >= 0 && place < items.Count && _graph.Name(items[place]) == "/DeviceCMYK")
        {
            if (place == 0)
            {
                items.Clear();
                items.AddRange(Cmyk.Items);
            }
            else
            {
                items[place] = Cmyk;
            }

            _findings.Add(ArchiveIssue.CmykDefined);
        }

        if (_graph.Name(items[0]) == "/ICCBased" && items.Count > 1 && _graph.Stream(items[1]) is { } profile)
        {
            var dict = (PdfDict)profile.Value;
            dict.Remove("/Alternate"); // only for readers that do not know profiles
            var stated = _graph.Integer(dict["/N"]);
            if (colors.ProfileComponents(profile) is var components && (components == 0 || components != stated))
            {
                _findings.Add(ArchiveIssue.ColorProfileReplaced);
                if (stated == 4)
                {
                    items.Clear();
                    items.AddRange(Cmyk.Items);
                }
                else
                {
                    // An array with one name is the color space of that name.
                    items.Clear();
                    items.Add(new PdfName(stated == 1 ? "/DeviceGray" : "/DeviceRGB"));
                }
            }
        }

        if (_graph.Name(items[0]) is "/Separation" or "/DeviceN")
        {
            ToUtf8(items);
        }
    }

    /// <summary>Names of spot colors must be UTF-8; the same name gets the same new form everywhere.</summary>
    private void ToUtf8(List<PdfValue> items)
    {
        if (items.Count > 1 && _graph.Name(items[1]) is { } single)
        {
            items[1] = new PdfName(ToUtf8(single));
        }
        else if (items.Count > 1 && _graph.Array(items[1]) is { } names)
        {
            items[1] = new PdfArray(names.Items.ConvertAll(n => _graph.Name(n) is { } name ? new PdfName(ToUtf8(name)) : n));
            if (items.Count > 4 && _graph.Dict(_graph.Dict(items[4])?["/Colorants"]) is { } colorants)
            {
                for (var i = 0; i < colorants.Entries.Count; i++)
                {
                    colorants.Entries[i] = new(ToUtf8(colorants.Entries[i].Key), colorants.Entries[i].Value);
                }
            }
        }
    }

    private static string ToUtf8(string name) =>
        ArchiveColors.IsUtf8(name) ? name : PdfGraph.Encode(Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(PdfGraph.Decode(name))));

    /// <summary>
    /// CMYK in the contents of pages gets its meaning from a default color space in the resources (ISO 32000-1, 8.6.5.6); the contents stay
    /// as they are. Overprinting mode 1 is not allowed together with a profile (6.2.4.2).
    /// </summary>
    private void DefineCmyk(ContentScanner scan)
    {
        foreach (var (space, resources) in scan.ColorSpaces)
        {
            if (space is not PdfName { Text: "/DeviceCMYK" } || resources is null)
            {
                continue;
            }

            var spaces = _graph.Dict(resources["/ColorSpace"]);
            if (spaces?["/DefaultCMYK"] is not null)
            {
                continue;
            }

            resources.Set("/ColorSpace", new PdfDict((spaces?.Entries.ToList() ?? new()).Append(new("/DefaultCMYK", Cmyk)).ToList()));
            _findings.Add(ArchiveIssue.CmykDefined);
        }

        var colors = new ArchiveColors(_graph);
        foreach (var (space, resources) in scan.ColorSpaces)
        {
            colors.Judge(space, resources);
        }

        foreach (var state in scan.GraphicsStates.Where(s => colors.HasCmykProfile && _graph.Integer(s["/OPM"]) == 1))
        {
            state.Remove("/OPM");
            if (_graph.IsTrue(state["/OP"]) || _graph.IsTrue(state["/op"]))
            {
                _findings.Add(ArchiveIssue.Overprinting);
            }
        }
    }
}
