using System.Globalization;

namespace PdfViewer.Core.Printing;

/// <summary>What happens to pages that a range names more than once.</summary>
public enum DuplicateMode
{
    /// <summary>In input order, duplicates printed again ("1-3, 2" prints 1, 2, 3, 2). The default.</summary>
    Keep,

    /// <summary>Every page once, in ascending order ("3, 1-2, 2" prints 1, 2, 3).</summary>
    Merge,
}

/// <summary>Result of <see cref="PrintRangeParser.Parse"/>: 1-based page numbers, or an error with its position.</summary>
/// <param name="Pages">1-based page numbers in print order (empty on error).</param>
/// <param name="Error">German message for the user, or null.</param>
/// <param name="ErrorPosition">1-based character position of the error in the input (0 if none).</param>
public sealed record PrintRangeResult(IReadOnlyList<int> Pages, string? Error = null, int ErrorPosition = 0)
{
    public bool IsValid => Error is null;

    internal static PrintRangeResult Fail(string message, int position) => new(Array.Empty<int>(), message, position);
}

/// <summary>
/// Parses page ranges as typed in the print dialog: <c>1-3, 5, 8-</c>, <c>-4</c>, <c>2;4</c>. Items are separated by
/// comma or semicolon, spaces anywhere are ignored, a hyphen or en dash joins a range. <c>8-</c> runs to the last page,
/// <c>-4</c> starts at page 1, <c>5-3</c> prints backwards (5, 4, 3). Ranges that run past the last page end there; a page
/// or range start beyond the last page is an error, as is page 0. Errors name the 1-based position in the input.
/// </summary>
public static class PrintRangeParser
{
    public static PrintRangeResult Parse(string? input, int pageCount, DuplicateMode duplicates = DuplicateMode.Keep)
    {
        if (pageCount <= 0)
        {
            return PrintRangeResult.Fail("Das Dokument hat keine Seiten.", 0);
        }

        if (string.IsNullOrWhiteSpace(input))
        {
            return PrintRangeResult.Fail("Bitte Seiten angeben, z. B. 1-3, 5, 8-.", 1);
        }

        var pages = new List<int>();
        var i = 0;
        var itemCount = 0;
        while (i < input.Length)
        {
            SkipSpaces(input, ref i);
            if (i >= input.Length)
            {
                break;
            }

            if (IsSeparator(input[i]))
            {
                i++; // empty item (",," or a leading/trailing separator): tolerated
                continue;
            }

            var itemStart = i;
            var first = ReadNumber(input, ref i, out var firstPosition);
            SkipSpaces(input, ref i);
            var isRange = i < input.Length && IsDash(input[i]);
            int? second = null;
            var secondPosition = 0;
            if (isRange)
            {
                var dashPosition = i;
                i++;
                SkipSpaces(input, ref i);
                second = ReadNumber(input, ref i, out secondPosition);
                SkipSpaces(input, ref i);
                if (first is null && second is null)
                {
                    return PrintRangeResult.Fail($"Ein „-“ allein ist kein Bereich (Position {dashPosition + 1}).", dashPosition + 1);
                }
            }
            else if (first is null)
            {
                return Unexpected(input, i);
            }

            if (i < input.Length && !IsSeparator(input[i]))
            {
                return IsDash(input[i])
                    ? PrintRangeResult.Fail($"Unerwartetes „{input[i]}“ an Position {i + 1}: Ein Bereich hat nur einen Bindestrich.", i + 1)
                    : Unexpected(input, i);
            }

            itemCount++;
            var from = first ?? 1;
            var fromPosition = first is null ? itemStart + 1 : firstPosition;
            if (from == 0 || second == 0)
            {
                var position = from == 0 ? fromPosition : secondPosition;
                return PrintRangeResult.Fail($"Seite 0 gibt es nicht; die erste Seite ist 1 (Position {position}).", position);
            }

            if (from > pageCount)
            {
                return PrintRangeResult.Fail(PageMissing(from, pageCount, fromPosition), fromPosition);
            }

            var to = isRange ? Math.Min(second ?? pageCount, pageCount) : from; // "3-100" and "-12" end at the last page
            var step = to >= from ? 1 : -1;
            for (var p = from; ; p += step)
            {
                pages.Add(p);
                if (p == to)
                {
                    break;
                }
            }
        }

        if (itemCount == 0)
        {
            return PrintRangeResult.Fail("Bitte Seiten angeben, z. B. 1-3, 5, 8-.", 1);
        }

        return new PrintRangeResult(duplicates == DuplicateMode.Merge ? pages.Distinct().Order().ToList() : pages);
    }

    private static string PageMissing(int page, int pageCount, int position) =>
        pageCount == 1
            ? $"Seite {page} gibt es nicht; das Dokument hat nur 1 Seite (Position {position})."
            : $"Seite {page} gibt es nicht; das Dokument hat {pageCount} Seiten (Position {position}).";

    private static PrintRangeResult Unexpected(string input, int index) =>
        PrintRangeResult.Fail($"Ungültiges Zeichen „{input[index]}“ an Position {index + 1}. Erlaubt sind Seitenzahlen, „-“, „,“ und „;“.", index + 1);

    /// <summary>Reads digits; returns null if there are none. Very large numbers become int.MaxValue.</summary>
    private static int? ReadNumber(string input, ref int i, out int position)
    {
        position = i + 1;
        var start = i;
        while (i < input.Length && char.IsAsciiDigit(input[i]))
        {
            i++;
        }

        if (i == start)
        {
            return null;
        }

        return int.TryParse(input.AsSpan(start, i - start), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : int.MaxValue;
    }

    private static void SkipSpaces(string input, ref int i)
    {
        while (i < input.Length && char.IsWhiteSpace(input[i]))
        {
            i++;
        }
    }

    private static bool IsSeparator(char c) => c is ',' or ';';

    private static bool IsDash(char c) => c is '-' or '–' or '—' or '‐' or '‑';
}
