using System.Buffers.Binary;
using System.Text;

namespace PdfViewer.Core.Archive;

/// <summary>
/// ICC color profiles (ISO 15076-1): what a PDF/A check needs to know about one, and the two the program writes itself. Both are computed
/// here from published numbers and from what PDFium shows, so no profile of somebody else is shipped (decision 189).
/// </summary>
internal static class IccProfile
{
    /// <summary>Steps along each ink of the CMYK profile. PDFium's own conversion has the same nodes.</summary>
    public const int CmykSteps = 9;

    /// <summary>The number of colors <see cref="CreateCmyk"/> takes: every combination of the steps, black changing fastest.</summary>
    public const int CmykColors = CmykSteps * CmykSteps * CmykSteps * CmykSteps;

    /// <summary>The number of color components, or 0 if PDF/A-2 does not allow the profile (ISO 19005-2, 6.2.4.2).</summary>
    public static int Components(ReadOnlySpan<byte> profile, bool forOutput = false)
    {
        if (profile.Length < 132 || !profile.Slice(36, 4).SequenceEqual("acsp"u8) || profile[8] is < 2 or > 4 || BinaryPrimitives.ReadUInt32BigEndian(profile) > profile.Length)
        {
            return 0;
        }

        var kind = Encoding.Latin1.GetString(profile.Slice(12, 4));
        if (kind is not ("prtr" or "mntr") && (forOutput || kind is not ("scnr" or "spac")))
        {
            return 0;
        }

        return Encoding.Latin1.GetString(profile.Slice(16, 4)) switch
        {
            "GRAY" => 1,
            "RGB " => 3,
            "Lab " when !forOutput => 3,
            "CMYK" => 4,
            _ => 0,
        };
    }

    // ---------------------------------------------------------------- sRGB

    /// <summary>sRGB (IEC 61966-2-1) as a display profile, version 2: primaries adapted to D50 and the exact tone curve.</summary>
    public static byte[] CreateSrgb()
    {
        var curve = new byte[12 + (2 * 1024)];
        "curv"u8.CopyTo(curve);
        BinaryPrimitives.WriteInt32BigEndian(curve.AsSpan(8), 1024);
        for (var i = 0; i < 1024; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(curve.AsSpan(12 + (2 * i)), (ushort)Math.Round(ToLinear(i / 1023.0) * 65535));
        }

        return Assemble("mntr", "RGB ", "XYZ ", new (string, byte[])[]
        {
            ("desc", Description("sRGB (PDF-Viewer)")),
            ("cprt", Text("No copyright, use freely")),
            ("wtpt", Xyz(0.9505, 1, 1.0891)),
            ("rXYZ", Xyz(RedX[0], RedX[1], RedX[2])),
            ("gXYZ", Xyz(GreenX[0], GreenX[1], GreenX[2])),
            ("bXYZ", Xyz(BlueX[0], BlueX[1], BlueX[2])),
            ("rTRC", curve),
            ("gTRC", curve),
            ("bTRC", curve),
        });
    }

    // The sRGB primaries, adapted from D65 to D50 (Bradford).
    private static readonly double[] RedX = { 0.43607, 0.22249, 0.01392 };
    private static readonly double[] GreenX = { 0.38515, 0.71687, 0.09708 };
    private static readonly double[] BlueX = { 0.14307, 0.06061, 0.71410 };
    private static readonly double[] White = { 0.9642, 1, 0.8249 };

    private static double ToLinear(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);

    // ---------------------------------------------------------------- CMYK

    /// <summary>
    /// A CMYK input profile that gives every ink combination the color PDFium shows for it. Data in "DeviceCMYK" says nothing about its
    /// color; with this profile it keeps the look it has in this program.
    /// </summary>
    /// <param name="srgb">Red, green, blue (0-255) of the <see cref="CmykColors"/> combinations.</param>
    public static byte[] CreateCmyk(ReadOnlySpan<byte> srgb)
    {
        if (srgb.Length != 3 * CmykColors)
        {
            throw new ArgumentException("Falsche Anzahl Farben.", nameof(srgb));
        }

        // lut16Type: matrix (unused), linear input curves, the table, linear output curves.
        var table = new byte[52 + (2 * 2 * 4) + (6 * CmykColors) + (2 * 2 * 3)];
        "mft2"u8.CopyTo(table);
        table[8] = 4;
        table[9] = 3;
        table[10] = CmykSteps;
        foreach (var i in new[] { 0, 4, 8 })
        {
            BinaryPrimitives.WriteInt32BigEndian(table.AsSpan(12 + (4 * i)), 65536);
        }

        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(48), 2);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(50), 2);
        var at = 52;
        void Put(double value)
        {
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(at), (ushort)Math.Clamp(Math.Round(value), 0, 65535));
            at += 2;
        }

        for (var i = 0; i < 4; i++)
        {
            Put(0);
            Put(65535);
        }

        for (var i = 0; i < CmykColors; i++)
        {
            var (l, a, b) = ToLab(srgb[3 * i], srgb[(3 * i) + 1], srgb[(3 * i) + 2]);
            Put(l / 100 * 0xFF00); // the 16-bit form of Lab in version 2 profiles
            Put((a + 128) * 256);
            Put((b + 128) * 256);
        }

        for (var i = 0; i < 3; i++)
        {
            Put(0);
            Put(65535);
        }

        return Assemble("scnr", "CMYK", "Lab ", new (string, byte[])[]
        {
            ("desc", Description("CMYK as shown by PDF-Viewer")),
            ("cprt", Text("No copyright, use freely")),
            ("wtpt", Xyz(White[0], White[1], White[2])),
            ("A2B0", table),
        });
    }

    private static (double L, double A, double B) ToLab(byte red, byte green, byte blue)
    {
        var (r, g, b) = (ToLinear(red / 255.0), ToLinear(green / 255.0), ToLinear(blue / 255.0));
        double F(int i)
        {
            var t = ((r * RedX[i]) + (g * GreenX[i]) + (b * BlueX[i])) / (RedX[i] + GreenX[i] + BlueX[i]);
            return t > 216.0 / 24389 ? Math.Cbrt(t) : ((24389.0 / 27 * t) + 16) / 116;
        }

        var (x, y, z) = (F(0), F(1), F(2));
        return ((116 * y) - 16, 500 * (x - y), 200 * (y - z));
    }

    // ---------------------------------------------------------------- format

    private static byte[] Xyz(double x, double y, double z)
    {
        var result = new byte[20];
        "XYZ "u8.CopyTo(result);
        var at = 8;
        foreach (var value in new[] { x, y, z })
        {
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(at), (int)Math.Round(value * 65536));
            at += 4;
        }

        return result;
    }

    private static byte[] Text(string text)
    {
        var result = new byte[9 + text.Length];
        "text"u8.CopyTo(result);
        Encoding.ASCII.GetBytes(text, result.AsSpan(8));
        return result;
    }

    /// <summary>textDescriptionType: the ASCII text; the Unicode and the Macintosh form stay empty.</summary>
    private static byte[] Description(string text)
    {
        var result = new byte[12 + text.Length + 1 + 8 + 3 + 67];
        "desc"u8.CopyTo(result);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(8), text.Length + 1);
        Encoding.ASCII.GetBytes(text, result.AsSpan(12));
        return result;
    }

    private static byte[] Assemble(string kind, string space, string connection, (string Tag, byte[] Data)[] tags)
    {
        var offset = 132 + (12 * tags.Length);
        var entries = new List<(string Tag, int Offset, byte[] Data)>();
        foreach (var (tag, data) in tags)
        {
            // The three curves are one and the same.
            var same = entries.Find(e => ReferenceEquals(e.Data, data));
            entries.Add((tag, same.Data is null ? offset : same.Offset, data));
            offset += same.Data is null ? (data.Length + 3) / 4 * 4 : 0;
        }

        var result = new byte[offset];
        BinaryPrimitives.WriteInt32BigEndian(result, offset);
        result[8] = 2;
        result[9] = 0x10;
        Encoding.ASCII.GetBytes(kind + space + connection, result.AsSpan(12));
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(24), 2026); // a fixed date: the profile never changes
        result[27] = 1;
        result[29] = 1;

        "acsp"u8.CopyTo(result.AsSpan(36));
        Xyz(White[0], White[1], White[2]).AsSpan(8).CopyTo(result.AsSpan(68));
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(128), tags.Length);
        for (var i = 0; i < entries.Count; i++)
        {
            var at = 132 + (12 * i);
            Encoding.ASCII.GetBytes(entries[i].Tag, result.AsSpan(at));
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(at + 4), entries[i].Offset);
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(at + 8), entries[i].Data.Length);
            entries[i].Data.CopyTo(result, entries[i].Offset);
        }

        return result;
    }
}
