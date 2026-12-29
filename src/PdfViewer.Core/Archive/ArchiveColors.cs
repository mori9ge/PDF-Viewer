using System.Text;
using PdfViewer.Core.Security;

namespace PdfViewer.Core.Archive;

/// <summary>Judges color spaces (ISO 19005-2, 6.2.4) in a file with an RGB output profile.</summary>
internal sealed class ArchiveColors(PdfGraph graph)
{
    private readonly Dictionary<PdfObject, int> _profiles = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, string> _spotColors = new(StringComparer.Ordinal);

    /// <summary>CMYK with a profile occurs: then overprinting must not use mode 1 (6.2.4.2).</summary>
    public bool HasCmykProfile { get; private set; }

    public HashSet<ArchiveIssue> Issues { get; } = new();

    /// <summary>The components of the profile in an ICC based color space, 0 if it is not allowed.</summary>
    public int ProfileComponents(PdfObject stream)
    {
        if (!_profiles.TryGetValue(stream, out var components))
        {
            components = StreamCodec.Decode(graph, stream) is { } data ? IccProfile.Components(data) : 0;
            _profiles.Add(stream, components);
        }

        return components;
    }

    public void Judge(PdfValue space, PdfDict? resources, int depth = 0)
    {
        if (depth > 8)
        {
            Issues.Add(ArchiveIssue.ColorSpace);
            return;
        }

        switch (graph.Resolve(space))
        {
            case PdfName { Text: "/DeviceGray" or "/DeviceRGB" or "/DeviceCMYK" } device:
                if (graph.Dict(resources?["/ColorSpace"])?["/Default" + device.Text[7..]] is { } standard && depth == 0)
                {
                    Judge(standard, null, 1);
                }
                else if (device.Text == "/DeviceCMYK")
                {
                    Issues.Add(ArchiveIssue.ColorSpace);
                }

                break;
            case PdfName { Text: "/Pattern" }:
                break;
            case PdfArray { Items.Count: > 0 } array:
                JudgeArray(array, resources, depth);
                break;
            default:
                Issues.Add(ArchiveIssue.ColorSpace);
                break;
        }
    }

    private void JudgeArray(PdfArray array, PdfDict? resources, int depth)
    {
        var items = array.Items;
        switch (graph.Name(items[0]))
        {
            case "/DeviceGray" or "/DeviceRGB" or "/DeviceCMYK" or "/Pattern" when items.Count == 1:
                Judge(items[0], resources, depth);
                break;
            case "/CalGray" or "/CalRGB" or "/Lab" when items.Count >= 2 && graph.Dict(items[1]) is not null:
                break;
            case "/ICCBased" when items.Count >= 2 && graph.Stream(items[1]) is { } profile:
                var components = ProfileComponents(profile);
                if (components == 0 || graph.Integer(((PdfDict)profile.Value)["/N"]) != components)
                {
                    Issues.Add(ArchiveIssue.ColorSpace);
                }

                HasCmykProfile |= components == 4;
                break;
            case "/Indexed" when items.Count >= 4:
            case "/Pattern" when items.Count >= 2:
                Judge(items[1], resources, depth + 1);
                break;
            case "/Separation" when items.Count >= 4 && graph.Name(items[1]) is { } name:
                JudgeSpotColor(name, items[2], items[3]);
                Judge(items[2], resources, depth + 1);
                break;
            case "/DeviceN" when items.Count >= 4 && graph.Array(items[1]) is { } names:
                JudgeDeviceN(names, graph.Dict(items.ElementAtOrDefault(4)), resources, depth);
                Judge(items[2], resources, depth + 1);
                break;
            default:
                Issues.Add(ArchiveIssue.ColorSpace);
                break;
        }
    }

    private void JudgeDeviceN(PdfArray names, PdfDict? attributes, PdfDict? resources, int depth)
    {
        if (names.Items.Count is 0 or > 32)
        {
            Issues.Add(ArchiveIssue.ContentLimits);
        }

        var colorants = graph.Dict(attributes?["/Colorants"]);
        var process = graph.Dict(attributes?["/Process"]);
        var components = (graph.Array(process?["/Components"])?.Items ?? new List<PdfValue>()).ConvertAll(graph.Name);
        foreach (var name in names.Items.ConvertAll(graph.Name))
        {
            CheckName(name);
            if (name is null or "/None" or "/Cyan" or "/Magenta" or "/Yellow" or "/Black" || components.Contains(name))
            {
                continue;
            }

            if (colorants?[name] is { } spot)
            {
                Judge(spot, resources, depth + 1);
            }
            else
            {
                Issues.Add(ArchiveIssue.SpotColors);
            }
        }

        if (process?["/ColorSpace"] is { } space)
        {
            Judge(space, resources, depth + 1);
        }
    }

    /// <summary>All uses of a spot color must mean the same (6.2.4.4).</summary>
    private void JudgeSpotColor(string name, PdfValue alternate, PdfValue transform)
    {
        CheckName(name);
        var meaning = Fingerprint(alternate) + "|" + Fingerprint(transform);
        if (_spotColors.TryGetValue(name, out var known) && known != meaning)
        {
            Issues.Add(ArchiveIssue.SpotColors);
        }

        _spotColors.TryAdd(name, meaning);
    }

    private void CheckName(string? name)
    {
        if (name is not null && !IsUtf8(name))
        {
            Issues.Add(ArchiveIssue.ColorSpace);
        }
    }

    /// <summary>The names of fonts and colorants must be UTF-8 (6.1.8).</summary>
    public static bool IsUtf8(string name)
    {
        try
        {
            StrictUtf8.GetCharCount(Encoding.Latin1.GetBytes(PdfGraph.Decode(name)));
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>The value with everything it refers to, as text: equal exactly for equal content.</summary>
    public string Fingerprint(PdfValue? value)
    {
        var sb = new StringBuilder();
        Append(sb, value, 0);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.Unicode.GetBytes(sb.ToString())));
    }

    private void Append(StringBuilder sb, PdfValue? value, int depth)
    {
        if (depth > 16)
        {
            sb.Append('?');
            return;
        }

        var stream = graph.Stream(value);
        switch (graph.Resolve(value))
        {
            case PdfArray a:
                sb.Append('[');
                foreach (var item in a.Items)
                {
                    Append(sb, item, depth + 1);
                    sb.Append(' ');
                }

                sb.Append(']');
                break;
            case PdfDict d:
                sb.Append("<<");
                foreach (var (key, entry) in d.Entries.Where(e => e.Key != "/Length").OrderBy(e => e.Key, StringComparer.Ordinal))
                {
                    sb.Append(key).Append(' ');
                    Append(sb, entry, depth + 1);
                }

                sb.Append(">>");
                if (stream is not null)
                {
                    sb.Append(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream.Stream!)));
                }

                break;
            case PdfRaw raw when PdfGraph.ParseNumber(raw.Text) is { } number:
                sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"{number}");
                break;
            case { } other:
                PdfWriter.Write(sb, other);
                break;
        }
    }
}
