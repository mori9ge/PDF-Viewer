using PdfViewer.Core;

namespace PdfViewer.Pdfium;

/// <summary>Affine 2D transformation x' = A·x + C·y + E, y' = B·x + D·y + F (PDF matrix order a b c d e f).</summary>
internal readonly record struct Affine(double A, double B, double C, double D, double E, double F)
{
    public (double X, double Y) Transform(double x, double y) => ((A * x) + (C * y) + E, (B * x) + (D * y) + F);

    public PointD Transform(PointD p)
    {
        var (x, y) = Transform(p.X, p.Y);
        return new PointD(x, y);
    }

    public RectD TransformRect(double left, double top, double right, double bottom)
    {
        var (x1, y1) = Transform(left, top);
        var (x2, y2) = Transform(right, bottom);
        return RectD.FromLtrb(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));
    }

    /// <summary>The inverse transformation (the matrices used here are never singular).</summary>
    public Affine Invert()
    {
        var det = (A * D) - (B * C);
        if (Math.Abs(det) < 1e-12)
        {
            throw new InvalidOperationException("Singular page matrix.");
        }

        var a = D / det;
        var b = -B / det;
        var c = -C / det;
        var d = A / det;
        return new Affine(a, b, c, d, -((a * E) + (c * F)), -((b * E) + (d * F)));
    }
}
