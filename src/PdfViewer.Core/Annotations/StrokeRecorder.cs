namespace PdfViewer.Core.Annotations;

/// <summary>
/// Records one freehand stroke in page coordinates: collects the pointer positions of a drag, then
/// <see cref="Finish"/> clips them at the page edge (a stroke belongs to the page it started on and never spills over),
/// reduces the points (Ramer-Douglas-Peucker) and returns the strokes of the resulting <see cref="InkAnnotation"/>.
/// A press without movement yields a single dot.
/// </summary>
public sealed class StrokeRecorder
{
    private readonly List<PointD> _points = new();

    /// <param name="pageBox">The page in page coordinates (0, 0, width, height at rotation 0).</param>
    /// <param name="tolerance">Point reduction tolerance in points (e.g. half a screen pixel at the current zoom).</param>
    public StrokeRecorder(RectD pageBox, double tolerance)
    {
        PageBox = pageBox;
        Tolerance = Math.Max(0, tolerance);
    }

    public RectD PageBox { get; }

    public double Tolerance { get; }

    /// <summary>Recorded raw points (page coordinates, possibly outside the page).</summary>
    public IReadOnlyList<PointD> Points => _points;

    public void Add(PointD point)
    {
        if (_points.Count == 0 || InkGeometry.Distance(_points[^1], point) > 1e-6)
        {
            _points.Add(point);
        }
    }

    /// <summary>
    /// The finished strokes: clipped at the page edge (each inside run becomes a stroke), reduced. A stroke without
    /// movement becomes a dot (two points 0.01 pt apart, so PDF viewers draw it); nothing if it lies outside the page.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<PointD>> Finish()
    {
        if (_points.Count == 0)
        {
            return Array.Empty<IReadOnlyList<PointD>>();
        }

        if (_points.Count == 1)
        {
            var p = _points[0];
            return PageBox.Contains(p) ? new[] { Dot(p) } : Array.Empty<IReadOnlyList<PointD>>();
        }

        var result = new List<IReadOnlyList<PointD>>();
        foreach (var run in InkGeometry.Clip(_points, PageBox))
        {
            var simplified = InkGeometry.Simplify(run, Tolerance);
            result.Add(simplified.Count >= 2 ? simplified : Dot(simplified[0]));
        }

        return result;
    }

    private static PointD[] Dot(PointD p) => new[] { p, new PointD(p.X + 0.01, p.Y) };
}
