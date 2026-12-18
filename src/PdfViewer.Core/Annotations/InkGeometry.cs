namespace PdfViewer.Core.Annotations;

/// <summary>
/// Geometry for freehand strokes and highlights: point reduction (Ramer-Douglas-Peucker), clipping at the page edge,
/// distance to a polyline (hit test), smoothing samples, and merging selection rectangles into one rectangle per line.
/// Pure functions on page coordinates.
/// </summary>
public static class InkGeometry
{
    /// <summary>Distance from <paramref name="p"/> to the polyline (a single point counts as a dot).</summary>
    public static double DistanceToPolyline(PointD p, IReadOnlyList<PointD> points)
    {
        if (points.Count == 0)
        {
            return double.PositiveInfinity;
        }

        if (points.Count == 1)
        {
            return Distance(p, points[0]);
        }

        var best = double.PositiveInfinity;
        for (var i = 1; i < points.Count; i++)
        {
            best = Math.Min(best, DistanceToSegment(p, points[i - 1], points[i]));
        }

        return best;
    }

    public static double DistanceToSegment(PointD p, PointD a, PointD b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var lengthSquared = (dx * dx) + (dy * dy);
        if (lengthSquared <= 0)
        {
            return Distance(p, a);
        }

        var t = Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / lengthSquared, 0, 1);
        return Distance(p, new PointD(a.X + (t * dx), a.Y + (t * dy)));
    }

    public static double Distance(PointD a, PointD b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    /// <summary>
    /// Ramer-Douglas-Peucker: drops points that deviate less than <paramref name="tolerance"/> from the simplified line.
    /// First and last point are always kept; consecutive duplicates are removed.
    /// </summary>
    public static IReadOnlyList<PointD> Simplify(IReadOnlyList<PointD> points, double tolerance)
    {
        var unique = new List<PointD>(points.Count);
        foreach (var p in points)
        {
            if (unique.Count == 0 || Distance(unique[^1], p) > 1e-9)
            {
                unique.Add(p);
            }
        }

        if (unique.Count <= 2 || tolerance <= 0)
        {
            return unique;
        }

        var keep = new bool[unique.Count];
        keep[0] = keep[^1] = true;
        var stack = new Stack<(int First, int Last)>();
        stack.Push((0, unique.Count - 1));
        while (stack.Count > 0)
        {
            var (first, last) = stack.Pop();
            var maxDistance = 0.0;
            var index = -1;
            for (var i = first + 1; i < last; i++)
            {
                var d = DistanceToSegment(unique[i], unique[first], unique[last]);
                if (d > maxDistance)
                {
                    maxDistance = d;
                    index = i;
                }
            }

            if (index >= 0 && maxDistance > tolerance)
            {
                keep[index] = true;
                stack.Push((first, index));
                stack.Push((index, last));
            }
        }

        return unique.Where((_, i) => keep[i]).ToList();
    }

    /// <summary>
    /// Clips a polyline to <paramref name="box"/>. Parts outside are cut off (segments crossing the edge end exactly on
    /// it); every inside run becomes its own polyline, so a stroke never spills over the page edge.
    /// </summary>
    public static List<List<PointD>> Clip(IReadOnlyList<PointD> points, RectD box)
    {
        var runs = new List<List<PointD>>();
        if (points.Count == 0)
        {
            return runs;
        }

        if (points.Count == 1)
        {
            if (box.Contains(points[0]))
            {
                runs.Add(new List<PointD> { points[0] });
            }

            return runs;
        }

        List<PointD>? current = null;
        for (var i = 1; i < points.Count; i++)
        {
            if (!ClipSegment(points[i - 1], points[i], box, out var a, out var b))
            {
                current = null;
                continue;
            }

            if (current is null || Distance(current[^1], a) > 1e-9)
            {
                current = new List<PointD> { a };
                runs.Add(current);
            }

            current.Add(b);
        }

        return runs;
    }

    /// <summary>Liang-Barsky clipping of one segment; false if it lies completely outside.</summary>
    public static bool ClipSegment(PointD p0, PointD p1, RectD box, out PointD a, out PointD b)
    {
        double t0 = 0, t1 = 1;
        var dx = p1.X - p0.X;
        var dy = p1.Y - p0.Y;
        a = p0;
        b = p1;

        bool Edge(double p, double q)
        {
            if (p == 0)
            {
                return q >= 0;
            }

            var r = q / p;
            if (p < 0)
            {
                if (r > t1)
                {
                    return false;
                }

                t0 = Math.Max(t0, r);
            }
            else
            {
                if (r < t0)
                {
                    return false;
                }

                t1 = Math.Min(t1, r);
            }

            return true;
        }

        if (!Edge(-dx, p0.X - box.Left) || !Edge(dx, box.Right - p0.X) || !Edge(-dy, p0.Y - box.Top) || !Edge(dy, box.Bottom - p0.Y))
        {
            return false;
        }

        a = new PointD(p0.X + (t0 * dx), p0.Y + (t0 * dy));
        b = new PointD(p0.X + (t1 * dx), p0.Y + (t1 * dy));
        return true;
    }

    /// <summary>
    /// Points along the smooth curve used for display: quadratic Bézier segments from midpoint to midpoint with the
    /// recorded points as control points (no visible corners). Used to write the same smooth shape into the PDF's
    /// /InkList, which viewers draw as straight segments.
    /// </summary>
    public static List<PointD> SmoothSamples(IReadOnlyList<PointD> points, int samplesPerSegment = 6)
    {
        var result = new List<PointD>();
        if (points.Count < 3)
        {
            result.AddRange(points);
            return result;
        }

        result.Add(points[0]);
        var start = points[0];
        for (var i = 1; i < points.Count - 1; i++)
        {
            var control = points[i];
            var end = i == points.Count - 2 ? points[^1] : Mid(points[i], points[i + 1]);
            for (var s = 1; s <= samplesPerSegment; s++)
            {
                var t = (double)s / samplesPerSegment;
                var u = 1 - t;
                result.Add(new PointD(
                    (u * u * start.X) + (2 * u * t * control.X) + (t * t * end.X),
                    (u * u * start.Y) + (2 * u * t * control.Y) + (t * t * end.Y)));
            }

            start = end;
        }

        return result;
    }

    public static PointD Mid(PointD a, PointD b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    /// <summary>Most points kept per stroke read from a file (drawing and hit testing stay cheap).</summary>
    public const int MaxImportedPoints = 4000;

    /// <summary>Tolerance for reducing strokes read from a file: far below what is visible (0.05 pt ≈ 0.02 mm).</summary>
    public const double ImportTolerance = 0.05;

    /// <summary>
    /// Reduces a stroke read from a PDF (its /InkList, often densely sampled) without visible change: Ramer-Douglas-Peucker
    /// with <see cref="ImportTolerance"/>, raised step by step only if more than <see cref="MaxImportedPoints"/> remain.
    /// Also repairs files whose strokes were blown up by earlier versions.
    /// </summary>
    public static IReadOnlyList<PointD> ReduceImported(IReadOnlyList<PointD> points)
    {
        var tolerance = ImportTolerance;
        var reduced = Simplify(points, tolerance);
        while (reduced.Count > MaxImportedPoints && tolerance < 5)
        {
            tolerance *= 2;
            reduced = Simplify(reduced, tolerance);
        }

        return reduced;
    }

    /// <summary>
    /// Merges selection rectangles into one rectangle per line: rectangles that overlap across the line direction by at
    /// least half of the smaller line height belong to the same line. Lines run horizontally, or vertically when most
    /// rectangles are clearly taller than wide (text that runs up or down the page). Result ordered top to bottom.
    /// </summary>
    public static List<RectD> MergeLines(IEnumerable<RectD> rects)
    {
        var input = rects.Where(r => !r.IsEmpty).ToList();
        var vertical = input.Count(r => r.Height > 1.5 * r.Width) * 2 > input.Count;
        var lines = new List<RectD>();
        foreach (var r in input.OrderBy(r => r.Top).ThenBy(r => r.Left))
        {
            var merged = false;
            for (var i = 0; i < lines.Count; i++)
            {
                var overlap = vertical
                    ? Math.Min(lines[i].Right, r.Right) - Math.Max(lines[i].Left, r.Left)
                    : Math.Min(lines[i].Bottom, r.Bottom) - Math.Max(lines[i].Top, r.Top);
                var thickness = vertical ? Math.Min(lines[i].Width, r.Width) : Math.Min(lines[i].Height, r.Height);
                if (overlap >= 0.5 * thickness)
                {
                    lines[i] = lines[i].Union(r);
                    merged = true;
                    break;
                }
            }

            if (!merged)
            {
                lines.Add(r);
            }
        }

        return lines.OrderBy(l => l.Top).ToList();
    }
}
