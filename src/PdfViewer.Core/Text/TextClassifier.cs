namespace PdfViewer.Core.Text;

/// <summary>Result of <see cref="TextClassifier.Classify"/>.</summary>
/// <param name="Classes">Classification per character (characters without box: <see cref="CharClassification.Body"/>).</param>
/// <param name="Buckets">
/// Orientation bucket per character: -1 without box or generated; 0..3 for 0/90/180/270°; 4..7 for other angles
/// (4 + nearest quadrant).
/// </param>
/// <param name="MainBucket">Bucket of the main stream (the axis orientation with the most characters).</param>
internal readonly record struct ClassificationResult(CharClassification[] Classes, int[] Buckets, int MainBucket);

/// <summary>
/// Classifies characters (pure logic, testable with synthetic data):
/// <list type="number">
/// <item>Orientation bucket from the angle (0/90/180/270 within <see cref="TextLayoutOptions.AngleTolerance"/>, else
/// "other"). Without angle information the page orientation detected from neighbouring characters is used.</item>
/// <item>The axis bucket with the most characters is the main stream; characters of other buckets are
/// <see cref="CharClassification.Rotated"/>.</item>
/// <item>Characters far larger than the main-stream median (font size or box height) are
/// <see cref="CharClassification.Decorative"/>.</item>
/// <item>A character drawn again with the same code at nearly the same box is a
/// <see cref="CharClassification.Duplicate"/> (the later one in content order).</item>
/// </list>
/// </summary>
internal static class TextClassifier
{
    public const int OtherAngleOffset = 4;

    public static ClassificationResult Classify(string text, CharBox[] boxes, CharMetrics[] metrics, TextLayoutOptions options)
    {
        var n = text.Length;
        var buckets = new int[n];
        var classes = new CharClassification[n];
        int? detected = null;
        Span<int> counts = stackalloc int[8];
        for (var i = 0; i < n; i++)
        {
            if (!boxes[i].HasBox || metrics[i].IsGenerated)
            {
                buckets[i] = -1;
                continue;
            }

            if (metrics[i].HasAngle)
            {
                buckets[i] = BucketOf(metrics[i].Angle, options.AngleTolerance);
            }
            else
            {
                detected ??= (int)TextLayoutBuilder.DetectOrientation(boxes) / 90;
                buckets[i] = detected.Value;
            }

            counts[buckets[i]]++;
        }

        var main = MainBucket(counts);
        for (var i = 0; i < n; i++)
        {
            if (buckets[i] >= 0 && buckets[i] != main)
            {
                classes[i] = CharClassification.Rotated;
            }
        }

        MarkDecorative(text, boxes, metrics, buckets, main, classes, options);
        MarkDuplicates(text, boxes, buckets, classes, options);
        return new ClassificationResult(classes, buckets, main);
    }

    /// <summary>Orientation of a bucket's reading frame (other angles use the nearest quadrant).</summary>
    public static TextOrientation OrientationOf(int bucket) => (TextOrientation)((bucket % OtherAngleOffset) * 90);

    public static int BucketOf(double angle, double tolerance)
    {
        // Exactly between two quadrants rounds up: a watermark rising at 315° gets the normal (0°) reading frame.
        var quadrant = (int)Math.Round(angle / 90.0, MidpointRounding.AwayFromZero);
        var deviation = Math.Abs(angle - (quadrant * 90.0));
        quadrant = ((quadrant % 4) + 4) % 4;
        return deviation <= tolerance ? quadrant : OtherAngleOffset + quadrant;
    }

    private static int MainBucket(ReadOnlySpan<int> counts)
    {
        var best = -1;
        for (var b = 0; b < OtherAngleOffset; b++)
        {
            if (counts[b] > 0 && (best < 0 || counts[b] > counts[best]))
            {
                best = b;
            }
        }

        if (best >= 0)
        {
            return best;
        }

        // Only text at odd angles: the largest of those buckets is the main stream.
        for (var b = OtherAngleOffset; b < counts.Length; b++)
        {
            if (counts[b] > 0 && (best < 0 || counts[b] > counts[best]))
            {
                best = b;
            }
        }

        return Math.Max(0, best);
    }

    private static void MarkDecorative(string text, CharBox[] boxes, CharMetrics[] metrics, int[] buckets, int main, CharClassification[] classes, TextLayoutOptions options)
    {
        var fontSizes = new List<double>();
        var heights = new List<double>();
        var mainOrientation = OrientationOf(main);
        for (var i = 0; i < text.Length; i++)
        {
            if (buckets[i] != main || char.IsWhiteSpace(text[i]))
            {
                continue;
            }

            if (metrics[i].HasFontSize)
            {
                fontSizes.Add(metrics[i].FontSize);
            }

            var (_, v0, _, v1) = ReadingFrame.ToFrame(mainOrientation, boxes[i]);
            if (v1 > v0)
            {
                heights.Add(v1 - v0);
            }
        }

        if (Math.Max(fontSizes.Count, heights.Count) < options.MinCharsForStatistics)
        {
            return;
        }

        var medianFont = Median(fontSizes);
        var medianHeight = Median(heights);
        for (var i = 0; i < text.Length; i++)
        {
            var bucket = buckets[i];
            if (bucket < 0 || char.IsWhiteSpace(text[i]))
            {
                continue;
            }

            var otherAngle = bucket >= OtherAngleOffset;
            var factor = otherAngle ? options.DecorativeSizeFactorOtherAngle : options.DecorativeSizeFactor;
            var fontRatio = metrics[i].HasFontSize && medianFont > 0 ? metrics[i].FontSize / medianFont : 0;
            var boxRatio = 0.0;
            if (medianHeight > 0)
            {
                var b = boxes[i];
                double extent;
                if (otherAngle)
                {
                    // A rotated glyph's axis-aligned box grows in both directions; the smaller side is the conservative size.
                    extent = Math.Min(b.Width, b.Height);
                }
                else
                {
                    var (_, v0, _, v1) = ReadingFrame.ToFrame(OrientationOf(bucket), b);
                    extent = v1 - v0;
                }

                boxRatio = extent / medianHeight;
            }

            if (fontRatio > factor || boxRatio > factor)
            {
                classes[i] = CharClassification.Decorative;
            }
        }
    }

    private static void MarkDuplicates(string text, CharBox[] boxes, int[] buckets, CharClassification[] classes, TextLayoutOptions options)
    {
        var candidates = new List<int>();
        for (var i = 0; i < text.Length; i++)
        {
            // Spaces with a real box count as well: pseudo-bold draws them twice, too.
            if (buckets[i] >= 0 && !classes[i].IsExcluded() && boxes[i].Width > 0 && boxes[i].Height > 0)
            {
                candidates.Add(i);
            }
        }

        // Same character, sorted by left edge: only near neighbours in this order can overlap. Equal characters at the same
        // left edge are taken in content order (the former comparison left them in any order; the later drawing is the
        // duplicate either way).
        KeySort.SortGrouped(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(candidates), i => text[i], i => boxes[i].Left);

        for (var k = 0; k < candidates.Count; k++)
        {
            var i = candidates[k];
            if (classes[i] == CharClassification.Duplicate)
            {
                continue;
            }

            var bi = boxes[i];
            for (var m = k + 1; m < candidates.Count; m++)
            {
                var j = candidates[m];
                var bj = boxes[j];
                if (text[j] != text[i] || bj.Left > bi.Right)
                {
                    break;
                }

                if (classes[j] == CharClassification.Duplicate || buckets[j] != buckets[i])
                {
                    continue;
                }

                var overlap = bi.ToRect().Intersect(bj.ToRect());
                var smaller = Math.Min(bi.Width * bi.Height, bj.Width * bj.Height);
                if (!overlap.IsEmpty && overlap.Width * overlap.Height >= options.DuplicateOverlapRatio * smaller)
                {
                    // The later drawing is the duplicate; the first one stays the original.
                    var duplicate = Math.Max(i, j);
                    classes[duplicate] = CharClassification.Duplicate;
                    if (duplicate == i)
                    {
                        break;
                    }
                }
            }
        }
    }

    private static double Median(List<double> values)
    {
        if (values.Count == 0)
        {
            return 0;
        }

        values.Sort();
        var mid = values.Count / 2;
        return values.Count % 2 == 1 ? values[mid] : (values[mid - 1] + values[mid]) / 2;
    }
}
