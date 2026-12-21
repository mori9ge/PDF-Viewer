using System.Text.RegularExpressions;

namespace PdfViewer.Core.Text;

/// <summary>A word of a scanned page as <see cref="SectionSignRules"/> sees it: text and box in the reading frame.</summary>
/// <param name="Text">Characters of the word without spaces.</param>
/// <param name="U0">Start along the reading direction.</param>
/// <param name="V0">Upper edge.</param>
/// <param name="U1">End along the reading direction.</param>
/// <param name="V1">Lower edge.</param>
/// <param name="IsInkBox">
/// The box encloses the printed ink (Windows OCR). Then the height tells a "§", which reaches below the baseline, from
/// a letter or digit. False for the boxes of a text layer, which only follow the font.
/// </param>
public readonly record struct SectionWord(string Text, double U0, double V0, double U1, double V1, bool IsInkBox = false)
{
    public double Height => V1 - V0;

    public double CenterV => (V0 + V1) / 2;
}

/// <summary>A correction: <paramref name="Length"/> characters of a word from <paramref name="Start"/> become <paramref name="Replacement"/>.</summary>
/// <param name="Word">Index of the word in the list given to <see cref="SectionSignRules.Find"/>.</param>
/// <param name="Start">First wrong character of the word.</param>
/// <param name="Length">Number of wrong characters.</param>
/// <param name="Replacement">Correct characters, never more than <paramref name="Length"/>.</param>
public readonly record struct SectionSignFix(int Word, int Start, int Length, string Replacement)
{
    public string Apply(string text) => string.Concat(text.AsSpan(0, Start), Replacement, text.AsSpan(Start + Length));
}

/// <summary>
/// Finds misread section signs in the words of a scanned page (decision 159; pure logic).
/// <para>
/// Windows OCR never delivers "§": depending on the font it reads "S"/"SS", "5"/"55" or nothing at all, other scanner
/// software also "$", "g", "6" or "8" (measurements: decision 158). All of these occur as real text, too ("SS 2026", "S. 12",
/// "5 433"), so a word is only corrected if it stands directly before a section number and one of these holds:
/// </para>
/// <list type="bullet">
/// <item>The reference says so: after the number (or a list of numbers) come "Abs.", "Satz", "Nr.", "ff." or the
/// abbreviation of a law ("BGB"). How much is needed depends on the misreading, see <see cref="IsSign"/>.</item>
/// <item>The ink says so: the box of the OCR word reaches clearly below the baseline like a "§"; "S", "5" and "8" do
/// not. Conversely a box standing on the baseline rules the correction out unless a law follows.</item>
/// </list>
/// Numbers that read like years (1900–2099) always need the reference. In doubt nothing is replaced.
/// </summary>
public static partial class SectionSignRules
{
    /// <summary>Stands for ink before a number that the OCR did not read (see <see cref="UnreadSignFinder"/>).</summary>
    public const char Unread = (char)0xFFFD;

    /// <summary>Words farther apart than this multiple of the word height do not belong together.</summary>
    private const double MaxGap = 1.5;

    /// <summary>The same for the misreadings "5", "6" and "8": a wider gap is a table column.</summary>
    private const double MaxDigitGap = 0.9;

    /// <summary>Longest reference looked at after the number, in words.</summary>
    private const int MaxReferenceWords = 14;

    /// <summary>Ink below the baseline, as a share of the digit height, from which on a word is a "§" (measured: 0.10 to 0.42).</summary>
    private const double MinDescent = 0.08;

    /// <summary>Up to this share an "S" stands on the baseline (measured for real letters: at most 0.04).</summary>
    private const double MaxLevelLetter = 0.05;

    /// <summary>The same for a "5" or "8"; stricter, since the "§" of Segoe UI reaches only 0.03 to 0.05 below.</summary>
    private const double MaxLevelDigit = 0.02;

    /// <summary>One sign is at most this wide, as a multiple of the digit height (measured: "§" up to 0.79, "§§" from 0.9).</summary>
    private const double MaxSingleWidth = 0.84;

    private const string OpeningPunctuation = "([{„“\"»«‚‘'";
    private const string TrailingPunctuation = ".,;:)]}“”\"«»‘’'!?";

    private static readonly HashSet<string> Laws = new(StringComparer.OrdinalIgnoreCase)
    {
        "AGB-DDR", "AGBG", "AGG", "AktG", "AMG", "AO", "ArbGG", "ArbSchG", "ArbZG", "AsylG", "AufenthG", "AÜG", "BauGB", "BauNVO", "BBG", "BBiG", "BDSG",
        "BeamtStG", "BeurkG", "BetrVG", "BGB", "BGB-InfoV", "BImSchG", "BNatSchG", "BRAO", "BtMG", "BUrlG", "BVerfGG", "BVerwGG", "BWG", "DSGVO", "DS-GVO",
        "EBRG", "EGBGB", "EGHGB", "EGStGB", "EGZPO", "EMRK", "EnWG", "ErbbauRG", "ErbStG", "EStDV", "EStG", "FamFG", "FamGKG", "FGO", "FStrG", "GastG",
        "GBO", "GenG", "GeschmMG", "GewO", "GewStG", "GG", "GKG", "GmbHG", "GNotKG", "GrEStG", "GVG", "GWB", "GwG", "HandwO", "HGB", "HOAI", "HSchG",
        "HwO", "IfSG", "InsO", "InvG", "JGG", "JuSchG", "KAGB", "KSchG", "KStG", "KUG", "KunstUrhG", "KWG", "LPartG", "LuftVG", "MarkenG", "MiLoG",
        "MuSchG", "NachwG", "NotO", "OWiG", "PartGG", "PatG", "PBefG", "PflVG", "PolG", "ProdHaftG", "PStG", "RDG", "RVG", "SchwarzArbG", "SGB", "SGG",
        "StGB", "StPO", "StVG", "StVO", "StVZO", "StVollzG", "TierSchG", "TKG", "TMG", "TTDSG", "TVG", "TzBfG", "UKlaG", "UmwG", "UrhG", "UStDV", "UStG",
        "UWG", "VAG", "VerlG", "VersG", "VgV", "VOB/B", "VVG", "VwGO", "VwKostG", "VwVfG", "VwVG", "VwZG", "WaffG", "WEG", "WHG", "WpHG", "WRV", "ZPO", "ZVG",
    };

    /// <summary>Parts of a section, always followed by a number or letter ("Abs. 2", "Satz 1", "lit. a").</summary>
    private static readonly HashSet<string> Parts = new(StringComparer.OrdinalIgnoreCase)
    {
        "Abs", "Absatz", "Absätze", "Absatzes", "Unterabs", "UAbs", "Satz", "Sätze", "Satzes", "Nr", "Nrn", "Nummer", "Alt", "Alternative", "Var", "Variante",
        "Hs", "Halbs", "Halbsatz", "Ziff", "Ziffer", "lit", "Buchst", "Buchstabe",
    };

    private static readonly HashSet<string> Conjunctions = new(StringComparer.OrdinalIgnoreCase) { "und", "u", "oder", "bis", "sowie", "bzw", "-", "–", "/" };

    /// <summary>Words whose number may be a "5" or "8": a digit after them is no section sign.</summary>
    private static readonly HashSet<string> NumberLeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "S", "Seite", "Seiten", "Art", "Artikel", "Rn", "Rdnr", "Rdn", "Rz", "Kap", "Kapitel", "Teil", "Band", "Bd", "Heft", "H", "Buch", "Tab", "Tabelle", "Abb",
        "Abbildung", "Fall", "Punkt", "Punkte", "Anm", "Fn", "Az", "Nr", "Klasse", "Aufl", "Auflage", "Tz", "SGB",
    };

    /// <summary>All corrections for the words of a page, in any order; words on one line are found by their position.</summary>
    public static List<SectionSignFix> Find(IReadOnlyList<SectionWord> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var fixes = new List<SectionSignFix>();
        for (var i = 0; i < words.Count; i++)
        {
            if (ParseSign(words[i].Text) is not { } sign)
            {
                continue;
            }

            var isSign = sign.Kind == SignKind.Section;
            var next = sign.Glued ? i : NextOf(words, i);
            if (!isSign && next >= 0 && IsSign(words, i, sign, next))
            {
                fixes.Add(new SectionSignFix(i, sign.Start, sign.Length, SignCount(words, i, sign, next) == 1 ? "§" : "§§"));
                isSign = true;
            }

            // "§ I" is "§ 1": sections have no Roman numbers ("§ 433 I" is a paragraph and stays).
            if (isSign && !sign.Glued && next >= 0 && IsMisreadOne(words[next].Text))
            {
                fixes.Add(new SectionSignFix(next, 0, 1, "1"));
            }
        }

        return fixes;
    }

    /// <summary>
    /// Whether the text of an OCR word can be a misread section sign: then a "§" that the text layer of the file has at the
    /// same place is the better reading.
    /// </summary>
    public static bool CanBeSign(string text) => ParseSign(text) is { Glued: false };

    /// <summary>Whether the text consists only of one or two section signs.</summary>
    public static bool IsSectionSign(string text) => text is "§" or "§§";

    /// <summary>The decision for one candidate directly before the number in word <paramref name="next"/> (see class remarks).</summary>
    private static bool IsSign(IReadOnlyList<SectionWord> words, int index, Sign sign, int next)
    {
        var numberText = sign.Glued ? words[index].Text[(sign.Start + sign.Length)..] : words[next].Text;
        if (sign.Kind is SignKind.Dollar or SignKind.G)
        {
            // Rare as real text in a scan ("263 $", "250 g Mehl"): the number alone decides, unless an amount stands before it.
            return numberText.Length > 0 && char.IsAsciiDigit(numberText[0])
                && (!EndsWithDigit(words, PreviousOf(words, index)) || (ParseNumber(numberText) is { } n && ReadReference(words, next, n, sign) is var r && (r.HasLaw || r.HasPart)));
        }

        if (ParseNumber(numberText) is not { } number)
        {
            // "§ 1" is also read as "S I": then the rest must be a complete reference ("S I Satz 2").
            return IsMisreadOne(numberText) && sign.Kind is SignKind.S or SignKind.Unread && ReadReference(words, next, new Number(1, false, false, false), sign) is { HasPart: true };
        }

        var reference = ReadReference(words, next, number, sign);
        if (number.IsYear)
        {
            // "SS 2026" is a term, § 2026 BGB exists as well: only a reference decides, not the shape.
            return reference.HasDirectPart || (reference.HasFollowing && reference.HasLaw);
        }

        var shape = ShapeOf(words, index, next, sign);
        switch (sign.Kind)
        {
            case SignKind.S:
                if (shape == Shape.Descends)
                {
                    return true;
                }

                if (shape == Shape.Level)
                {
                    return reference.HasLaw; // "S 12 Abs. 2" may be a page whose dot the OCR lost
                }

                var lowerCase = char.IsLower(words[index].Text[sign.Start]);
                if (lowerCase && IsNumberLike(words, PreviousOf(words, index)))
                {
                    return false; // "10 s 3"
                }

                return reference.HasLaw || reference.HasPart || (reference.HasFollowing && sign.Length > 1 && !lowerCase);
            case SignKind.Unread:
                return shape == Shape.Descends || reference.HasLaw || reference.HasPart || reference.HasFollowing;
            default:
                return shape != Shape.Level && (reference.HasLaw || reference.HasPart || reference.HasFollowing) && MayStandBeforeDigitSign(words, index, next);
        }
    }

    /// <summary>
    /// A "5" or "8" is only a section sign after a word of the same line that is neither a number nor announces one
    /// ("Rn. 5"), and with a normal word space behind it. At the start of a line it may be a margin number.
    /// </summary>
    private static bool MayStandBeforeDigitSign(IReadOnlyList<SectionWord> words, int index, int next)
    {
        var previous = PreviousOf(words, index);
        if (previous < 0 || !OnSameLine(words[index], words[next]) || words[next].U0 - words[index].U1 > MaxDigitGap * words[index].Height)
        {
            return false;
        }

        var text = words[previous].Text;
        var core = Core(text);
        if (IsNumberLike(words, previous) || text.Contains('§', StringComparison.Ordinal) || NumberLeaders.Contains(core) || Parts.Contains(core))
        {
            return false;
        }

        return !Conjunctions.Contains(core) || !IsNumberLike(words, PreviousOf(words, previous)); // "3 und 5 8"
    }

    private static bool IsNumberLike(IReadOnlyList<SectionWord> words, int index) =>
        index >= 0 && Core(words[index].Text) is { Length: > 0 } core && char.IsAsciiDigit(core[0]);

    private static bool EndsWithDigit(IReadOnlyList<SectionWord> words, int index) => index >= 0 && char.IsAsciiDigit(words[index].Text[^1]);

    /// <summary>
    /// Reads what follows the section number: more numbers ("280, 281", "433 und 434"), paragraphs ("Abs. 2 S. 1",
    /// "I 1"), "ff." and finally the law. Stops at the first word that does not belong to a reference.
    /// </summary>
    private static Reference ReadReference(IReadOnlyList<SectionWord> words, int index, Number number, Sign sign)
    {
        var reference = new Reference { HasFollowing = number.HasFollowing };
        var state = number.EndsList ? State.AfterComma : State.AfterNumber;
        if (number.EndsSentence)
        {
            return reference;
        }

        for (var step = 0; step < MaxReferenceWords; step++)
        {
            index = NextOf(words, index);
            if (index < 0)
            {
                break;
            }

            var text = words[index].Text;
            var core = Core(text);
            if (IsLaw(core))
            {
                reference.HasLaw = true;
                break;
            }

            var following = NextOf(words, index);
            var value = following >= 0 ? Core(words[following].Text) : string.Empty;
            if (Parts.Contains(core) && IsPartValue(value))
            {
                reference.HasPart = true;
                reference.HasDirectPart |= step == 0;
                index = following;
                state = EndState(words[following].Text);
            }
            else if (reference.HasPart && text is "S." or "S" && IsPartValue(value))
            {
                index = following; // "Abs. 2 S. 1": here "S." is "Satz"
                state = EndState(words[following].Text);
            }
            else if (core is "ff" or "f" && state != State.AfterConjunction)
            {
                reference.HasFollowing = true;
                state = text.EndsWith(',') ? State.AfterComma : State.AfterNumber;
            }
            else if (text is "fl" or "ft" or "fr" or "f/" or "fl." or "ft.")
            {
                state = State.AfterNumber; // misread "ff.": no evidence, but the law may follow
            }
            else if (Conjunctions.Contains(core) || Conjunctions.Contains(text))
            {
                state = State.AfterConjunction;
            }
            else if (state == State.AfterNumber && IsRoman(core))
            {
                state = State.AfterRoman; // "§ 433 I BGB"
            }
            else if (state != State.AfterNumber && ParseNumber(text) is { } more)
            {
                reference.HasFollowing |= more.HasFollowing;
                if (more.EndsSentence)
                {
                    break;
                }

                state = more.EndsList ? State.AfterComma : State.AfterNumber;
            }
            else if (state is State.AfterComma or State.AfterConjunction && !number.IsYear && ParseSign(text) is { Glued: false } other
                && other.Kind == sign.Kind && following >= 0 && ParseNumber(words[following].Text) is not null)
            {
                continue; // "S 433 und S 434 BGB": the same misreading again
            }
            else
            {
                break;
            }

            if (state == State.End)
            {
                break;
            }
        }

        return reference;
    }

    private static State EndState(string text) => text[^1] switch
    {
        ',' => State.AfterComma,
        '.' or ';' or ':' or ')' => State.End,
        _ => State.AfterNumber,
    };

    private static bool IsLaw(string core) => Laws.Contains(core) && (core.Length > 2 || core is "GG" or "AO");

    private static bool IsPartValue(string core) =>
        core.Length > 0 && (char.IsAsciiDigit(core[0]) || (core.Length == 1 && char.IsAsciiLetter(core[0])) || IsRoman(core));

    private static bool IsRoman(string core) => core.Length is > 0 and <= 5 && core.All(c => c is 'I' or 'V' or 'X');

    private static bool IsMisreadOne(string text) => MisreadOnePattern().IsMatch(text);

    private static string Core(string text) => text.Trim((OpeningPunctuation + TrailingPunctuation).ToCharArray());

    /// <summary>The candidate a word is (after opening punctuation), or null.</summary>
    private static Sign? ParseSign(string text)
    {
        var start = 0;
        while (start < text.Length && OpeningPunctuation.Contains(text[start], StringComparison.Ordinal))
        {
            start++;
        }

        if (start == text.Length)
        {
            return null;
        }

        var c = text[start];
        var length = 1;
        while (start + length < text.Length && text[start + length] == c)
        {
            length++;
        }

        var glued = start + length < text.Length;
        SignKind? kind = c switch
        {
            '§' when length <= 2 && !glued => SignKind.Section,
            '$' when length <= 2 => SignKind.Dollar,
            'g' when length <= 2 && !glued => SignKind.G, // "g2" stays
            'S' when length <= (glued ? 2 : 4) => SignKind.S,
            's' when length <= 4 && !glued => SignKind.S,
            Unread when length <= 2 && !glued => SignKind.Unread,
            '5' or '6' or '8' when length <= 2 && !glued => SignKind.Digit,
            _ => null,
        };
        return kind is { } k && (!glued || char.IsAsciiDigit(text[start + length])) ? new Sign(k, start, length, glued) : null;
    }

    /// <summary>A section number: "433", "263a", "12-15", "929ff."; not "000" or "4711 11".</summary>
    private static Number? ParseNumber(string text)
    {
        var m = NumberPattern().Match(text);
        if (!m.Success)
        {
            return null;
        }

        var value = int.Parse(m.Groups["n"].ValueSpan, System.Globalization.CultureInfo.InvariantCulture);
        var isYear = value is >= 1900 and < 2100 && !m.Groups["a"].Success;
        var end = m.Groups["end"].ValueSpan;
        var following = m.Groups["ff"].Success;
        var sentence = end.Length > 0 && end[^1] != ',' && !(following && end is ".");
        return new Number(value, isYear, following, sentence) { EndsList = end.Length > 0 && end[^1] == ',' };
    }

    /// <summary>
    /// Whether the word's ink reaches below the baseline. The baseline comes from the nearest words without descending
    /// letters on both sides, so a slightly skewed scan cancels out.
    /// </summary>
    private static Shape ShapeOf(IReadOnlyList<SectionWord> words, int index, int next, Sign sign)
    {
        var word = words[index];
        if (!word.IsInkBox || sign.Glued || !words[next].IsInkBox || !OnSameLine(word, words[next]))
        {
            return Shape.Unknown;
        }

        var after = Baseline(words, index, NextOf);
        var before = Baseline(words, index, PreviousOf);
        if ((after ?? before) is not { } baseline)
        {
            return Shape.Unknown;
        }

        if (after is { } a && before is { } b)
        {
            baseline = (a + b) / 2;
        }

        var descent = (word.V1 - baseline) / Math.Max(1e-3, Math.Min(word.Height, words[next].Height));
        return descent >= MinDescent ? Shape.Descends
            : descent <= (sign.Kind == SignKind.Digit ? MaxLevelDigit : MaxLevelLetter) ? Shape.Level
            : Shape.Unknown;
    }

    private static double? Baseline(IReadOnlyList<SectionWord> words, int index, Func<IReadOnlyList<SectionWord>, int, int> step)
    {
        var line = words[index];
        for (var k = 0; k < 4; k++)
        {
            index = step(words, index);
            if (index < 0 || !words[index].IsInkBox || !OnSameLine(line, words[index]))
            {
                return null;
            }

            if (LevelWordPattern().IsMatch(words[index].Text))
            {
                return words[index].V1;
            }
        }

        return null;
    }

    /// <summary>One or two signs: by the width of the ink if known ("SS" is also read for a single "§"), else by the letters.</summary>
    private static int SignCount(IReadOnlyList<SectionWord> words, int index, Sign sign, int next)
    {
        var word = words[index];
        if (sign.Length == 1)
        {
            return 1;
        }

        return sign.Kind is SignKind.S && word.IsInkBox && !sign.Glued && word.U1 - word.U0 <= MaxSingleWidth * words[next].Height ? 1 : 2;
    }

    private static bool OnSameLine(SectionWord a, SectionWord b) => a.CenterV >= b.V0 && a.CenterV <= b.V1;

    /// <summary>The next word on the line, or the first word of the line below if the word ends its line; -1 if there is none.</summary>
    private static int NextOf(IReadOnlyList<SectionWord> words, int index)
    {
        var word = words[index];
        var height = Math.Max(word.Height, 1);
        var best = -1;
        for (var i = 0; i < words.Count; i++)
        {
            var n = words[i];
            if (i != index && n.U0 >= word.U1 - (0.2 * height) && n.U0 - word.U1 <= MaxGap * height && OnSameLine(word, n) && (best < 0 || n.U0 < words[best].U0))
            {
                best = i;
            }
        }

        return best >= 0 ? best : FirstOfNextLine(words, index);
    }

    private static int PreviousOf(IReadOnlyList<SectionWord> words, int index)
    {
        if (index < 0)
        {
            return -1;
        }

        var word = words[index];
        var height = Math.Max(word.Height, 1);
        var best = -1;
        for (var i = 0; i < words.Count; i++)
        {
            var p = words[i];
            if (i != index && p.U1 <= word.U0 + (0.2 * height) && word.U0 - p.U1 <= MaxGap * height && OnSameLine(word, p) && (best < 0 || p.U1 > words[best].U1))
            {
                best = i;
            }
        }

        return best;
    }

    /// <summary>
    /// First word of the line below, if the word ends a line of running text: the lines start at about the same place and
    /// follow each other closely.
    /// </summary>
    private static int FirstOfNextLine(IReadOnlyList<SectionWord> words, int index)
    {
        var first = index;
        for (var p = PreviousOf(words, first); p >= 0; p = PreviousOf(words, first))
        {
            first = p;
        }

        var start = words[first].U0;
        var word = words[index];
        var height = Math.Max(word.Height, 1);
        if (word.U1 - start < 10 * height)
        {
            return -1; // a label or table cell, not a full line
        }

        var best = -1;
        for (var i = 0; i < words.Count; i++)
        {
            var n = words[i];
            var down = n.CenterV - word.CenterV;
            if (down > 0.6 * height && down <= 2.6 * height && Math.Abs(n.U0 - start) <= 3 * height && !OnSameLine(word, n)
                && (best < 0 || n.CenterV < words[best].CenterV - (0.5 * height) || (Math.Abs(n.CenterV - words[best].CenterV) <= 0.5 * height && n.U0 < words[best].U0)))
            {
                best = i;
            }
        }

        return best;
    }

    [GeneratedRegex(@"^(?<n>[1-9][0-9]{0,3})(?<a>[a-eg-z])?(?:[-–/][1-9][0-9]{0,3}[a-z]?)?(?<ff>ff?)?(?<end>[.,;:)\]]*)$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"^[Il|][.,;:)]*$", RegexOptions.CultureInvariant)]
    private static partial Regex MisreadOnePattern();

    /// <summary>Words that stand on the baseline: no descending letters, no punctuation below it.</summary>
    [GeneratedRegex(@"^[0-9A-IK-PR-Za-fhiklmnorstuvwxzäöüßÄÖÜ.]+$", RegexOptions.CultureInvariant)]
    private static partial Regex LevelWordPattern();

    private enum SignKind
    {
        Section,
        Dollar,
        G,
        S,
        Digit,
        Unread,
    }

    private enum Shape
    {
        Unknown,
        Level,
        Descends,
    }

    private enum State
    {
        AfterNumber,
        AfterRoman,
        AfterComma,
        AfterConjunction,
        End,
    }

    private readonly record struct Sign(SignKind Kind, int Start, int Length, bool Glued);

    private readonly record struct Number(int Value, bool IsYear, bool HasFollowing, bool EndsSentence)
    {
        public bool EndsList { get; init; }
    }

    private struct Reference
    {
        /// <summary>"Abs.", "Satz", "Nr." … with a value.</summary>
        public bool HasPart { get; set; }

        /// <summary>The same directly after the first number.</summary>
        public bool HasDirectPart { get; set; }

        /// <summary>"f." or "ff.".</summary>
        public bool HasFollowing { get; set; }

        /// <summary>The abbreviation of a law ends the reference.</summary>
        public bool HasLaw { get; set; }
    }
}
