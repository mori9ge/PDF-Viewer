namespace PdfViewer.Core.Printing;

/// <summary>
/// Order of the printed sides when the copies are made by the application, because the driver cannot make them
/// (normally the driver makes copies and collates them). Positions refer to the list of sides of one copy; null is an
/// empty side.
/// <list type="bullet">
/// <item>Collated: 1, 2, 3, 1, 2, 3. With duplex and an odd number of sides each copy starts on a new sheet: 1, 2, 3,
/// empty, 1, 2, 3.</item>
/// <item>Not collated: 1, 1, 2, 2, 3, 3. With duplex the copies are made per sheet: (1, 2), (1, 2), (3, empty),
/// (3, empty) – a page is never printed on the back of its own copy.</item>
/// </list>
/// A trailing empty side is dropped.
/// </summary>
public static class PrintCopies
{
    /// <summary>Largest number of copies the dialog accepts.</summary>
    public const int MaxCopies = 999;

    public static IReadOnlyList<int?> Sequence(int sides, int copies, bool collate, bool duplex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sides);
        copies = Math.Clamp(copies, 1, MaxCopies);
        var result = new List<int?>(sides * copies + copies);
        if (sides == 0)
        {
            return result;
        }

        if (collate || copies == 1)
        {
            for (var c = 0; c < copies; c++)
            {
                for (var s = 0; s < sides; s++)
                {
                    result.Add(s);
                }

                if (duplex && sides % 2 == 1)
                {
                    result.Add(null);
                }
            }
        }
        else if (!duplex)
        {
            for (var s = 0; s < sides; s++)
            {
                for (var c = 0; c < copies; c++)
                {
                    result.Add(s);
                }
            }
        }
        else
        {
            for (var s = 0; s < sides; s += 2)
            {
                for (var c = 0; c < copies; c++)
                {
                    result.Add(s);
                    result.Add(s + 1 < sides ? s + 1 : null);
                }
            }
        }

        if (result.Count > 0 && result[^1] is null)
        {
            result.RemoveAt(result.Count - 1);
        }

        return result;
    }

    /// <summary>Sheets of paper for this many printed sides (duplex: two sides per sheet).</summary>
    public static int Sheets(int sides, bool duplex) => duplex ? (sides + 1) / 2 : sides;
}
