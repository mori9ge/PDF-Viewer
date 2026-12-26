namespace PdfViewer.Core.Sandbox;

/// <summary>
/// Draws dashed lines as single strokes (decision 174). Windows has dashed pens, but printer drivers built on XPS, "Microsoft Print to
/// PDF" among them, only keep the first dash and gap: a dash-dot line would lose its dots. So <see cref="PageRecording.Play"/> puts this in front
/// of every target; behind it all pens are solid. Curves are followed with a quarter of a pixel, corners keep their join, every dash
/// gets the ends of the pen. Parts far outside of the page are skipped, so a dashed line of any length costs no more than the page is wide.
/// </summary>
internal sealed class DashingTarget(IRecordingTarget target, int width, int height, CancellationToken cancellationToken) : IRecordingTarget
{
    /// <summary>Dashes in one path before it is drawn and the next one begins.</summary>
    private const int DashesPerPath = 1000;

    private const double Flatness = 0.25;

    private enum Step
    {
        Move,
        Line,
        Close,
    }

    private readonly RecordedPen?[] _pens = new RecordedPen?[PageRecording.MaxSlots + 1];
    private readonly Stack<int> _saved = new();
    private readonly List<(Step Step, RecordedPoint Point)> _straight = new();
    private readonly List<Action> _original = new();
    private int _pen;
    private bool _buffering;
    private RecordedPoint _position;

    /// <summary>The selected pen, if it is dashed.</summary>
    private RecordedPen? Dashed => _pens[_pen] is { Dashes.Count: > 0 } pen ? pen : null;

    public void CreatePen(int slot, RecordedPen pen)
    {
        const uint styleBits = 0xF;
        _pens[slot] = pen;
        target.CreatePen(slot, pen.Dashes.Count == 0 ? pen : pen with { Style = pen.Style & ~styleBits, Dashes = Array.Empty<uint>() });
    }

    public void CreateBrush(int slot, uint color)
    {
        _pens[slot] = null;
        target.CreateBrush(slot, color);
    }

    public void Select(int slot)
    {
        if (_pens[slot] is not null)
        {
            _pen = slot;
        }

        target.Select(slot);
    }

    public void SelectDefaultPen()
    {
        _pen = 0;
        target.SelectDefaultPen();
    }

    public void Delete(int slot)
    {
        _pens[slot] = null;
        target.Delete(slot);
    }

    public void SaveState()
    {
        _saved.Push(_pen);
        target.SaveState();
    }

    public void RestoreState()
    {
        _pen = _saved.Pop();
        target.RestoreState();
    }

    // ---------------------------------------------------------------- paths

    public void BeginPath()
    {
        _buffering = Dashed is not null;
        _straight.Clear();
        _original.Clear();
        if (!_buffering)
        {
            target.BeginPath();
        }
    }

    public void EndPath()
    {
        if (!_buffering)
        {
            target.EndPath();
        }
    }

    public void MoveTo(int x, int y)
    {
        _position = new RecordedPoint(x, y);
        if (_buffering)
        {
            _straight.Add((Step.Move, _position));
            _original.Add(() => target.MoveTo(x, y));
        }
        else
        {
            target.MoveTo(x, y);
        }
    }

    public void LineTo(int x, int y)
    {
        var end = new RecordedPoint(x, y);
        if (_buffering)
        {
            _straight.Add((Step.Line, end));
            _original.Add(() => target.LineTo(x, y));
        }
        else if (Dashed is { } pen)
        {
            // A line of its own, outside of a path.
            _straight.Clear();
            _straight.Add((Step.Move, _position));
            _straight.Add((Step.Line, end));
            DrawDashes(pen, stroke: true);
            target.MoveTo(x, y);
        }
        else
        {
            target.LineTo(x, y);
        }

        _position = end;
    }

    public void BezierTo(ReadOnlySpan<RecordedPoint> points)
    {
        if (!_buffering)
        {
            target.BezierTo(points);
            _position = points[^1];
            return;
        }

        var copy = points.ToArray();
        _original.Add(() => target.BezierTo(copy));
        for (var i = 0; i + 2 < copy.Length; i += 3)
        {
            Follow(_position, copy[i], copy[i + 1], copy[i + 2]);
            _position = copy[i + 2];
        }
    }

    public void CloseFigure()
    {
        if (_buffering)
        {
            _straight.Add((Step.Close, default));
            _original.Add(target.CloseFigure);
        }
        else
        {
            target.CloseFigure();
        }
    }

    public void StrokePath()
    {
        if (_buffering && Dashed is { } pen)
        {
            DrawDashes(pen, stroke: true);
            _buffering = false; // drawn: a line outside of a path may follow
            return;
        }

        Original();
        target.StrokePath();
    }

    public void StrokeAndFillPath()
    {
        if (_buffering && Dashed is { } pen)
        {
            Original();
            target.FillPath();
            DrawDashes(pen, stroke: true);
            return;
        }

        Original();
        target.StrokeAndFillPath();
    }

    public void WidenPath()
    {
        if (_buffering && Dashed is { } pen)
        {
            DrawDashes(pen, stroke: false);
            _buffering = false; // the path is with the target now
        }
        else
        {
            Original();
        }

        target.WidenPath();
    }

    public void FillPath()
    {
        Original();
        target.FillPath();
    }

    public void ClipToPath()
    {
        Original();
        target.ClipToPath();
    }

    /// <summary>The path as it was recorded, if it was kept back.</summary>
    private void Original()
    {
        if (_buffering)
        {
            target.BeginPath();
            _original.ForEach(draw => draw());
            target.EndPath();
            _buffering = false;
        }
    }

    /// <summary>Straight pieces close enough to a curve.</summary>
    private void Follow(RecordedPoint a, RecordedPoint b, RecordedPoint c, RecordedPoint d)
    {
        var bend = Math.Max(
            Math.Max(Math.Abs(a.X - (2.0 * b.X) + c.X), Math.Abs(a.Y - (2.0 * b.Y) + c.Y)),
            Math.Max(Math.Abs(b.X - (2.0 * c.X) + d.X), Math.Abs(b.Y - (2.0 * c.Y) + d.Y)));
        var count = (int)Math.Clamp(Math.Ceiling(Math.Sqrt(0.75 * bend * Math.Sqrt(2) / Flatness)), 1, 1000);
        for (var i = 1; i <= count; i++)
        {
            var t = (double)i / count;
            var s = 1 - t;
            var (p, q, r, u) = (s * s * s, 3 * s * s * t, 3 * s * t * t, t * t * t);
            _straight.Add((Step.Line, new RecordedPoint((int)Math.Round((p * a.X) + (q * b.X) + (r * c.X) + (u * d.X)), (int)Math.Round((p * a.Y) + (q * b.Y) + (r * c.Y) + (u * d.Y)))));
        }
    }

    // ---------------------------------------------------------------- dashes

    private void DrawDashes(RecordedPen pen, bool stroke)
    {
        // An odd number of lengths takes two rounds: then dash and gap have changed places.
        var lengths = pen.Dashes.Count % 2 == 0 ? pen.Dashes : pen.Dashes.Concat(pen.Dashes).ToArray();
        var round = lengths.Sum(l => (double)l);
        var margin = 10.0 * pen.Width + 100;
        var (index, left) = (0, (double)lengths[0]);
        var (inPath, inDash, dashes) = (false, false, 0);
        RecordedPoint start = default, position = default;
        foreach (var (step, point) in _straight)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (step == Step.Move)
            {
                (start, position, index, left, inDash) = (point, point, 0, lengths[0], false);
                continue;
            }

            var end = step == Step.Close ? start : point;
            Along(position, end);
            position = end;
        }

        if (inPath || !stroke)
        {
            Finish();
        }

        void Along(RecordedPoint a, RecordedPoint b)
        {
            var (dx, dy) = ((double)b.X - a.X, (double)b.Y - a.Y);
            var length = Math.Sqrt((dx * dx) + (dy * dy));
            if (length == 0)
            {
                return;
            }

            var (from, to) = Visible(a, dx, dy, margin);
            if (from > 0)
            {
                inDash = false;
                Skip(Math.Min(from, 1) * length);
            }

            var at = Math.Min(from, 1) * length;
            var stop = Math.Min(to, 1) * length;
            while (at < stop)
            {
                if (index % 2 == 0 && !inDash)
                {
                    if (dashes++ % DashesPerPath == 0 && stroke && inPath)
                    {
                        Finish();
                    }

                    if (!inPath)
                    {
                        target.BeginPath();
                        inPath = true;
                    }

                    var first = At(at);
                    target.MoveTo(first.X, first.Y);
                    inDash = true;
                }

                var part = Math.Min(left, stop - at);
                at += part;
                left -= part;
                if (index % 2 == 0)
                {
                    var last = At(at);
                    target.LineTo(last.X, last.Y);
                }

                if (left <= 0)
                {
                    index = (index + 1) % lengths.Count;
                    left = lengths[index];
                    inDash = false;
                }
            }

            if (stop < length)
            {
                inDash = false;
                Skip(length - Math.Max(stop, at));
            }

            RecordedPoint At(double distance) => new((int)Math.Round(a.X + (dx * distance / length)), (int)Math.Round(a.Y + (dy * distance / length)));
        }

        void Skip(double distance)
        {
            distance %= round;
            while (distance >= left)
            {
                distance -= left;
                index = (index + 1) % lengths.Count;
                left = lengths[index];
            }

            left -= distance;
        }

        void Finish()
        {
            if (!inPath)
            {
                target.BeginPath(); // nothing visible: an empty clip
            }

            target.EndPath();
            inPath = false;
            if (stroke)
            {
                target.StrokePath();
            }
        }
    }

    /// <summary>The part of a line (0 to 1) within the page and a margin around it; from 1 to 1: nothing of it.</summary>
    private (double From, double To) Visible(RecordedPoint start, double dx, double dy, double margin)
    {
        var (from, to) = (0.0, 1.0);
        return Cut(-dx, start.X + margin) && Cut(dx, width + margin - start.X) && Cut(-dy, start.Y + margin) && Cut(dy, height + margin - start.Y) ? (from, to) : (1, 1);

        bool Cut(double direction, double distance)
        {
            if (direction == 0)
            {
                return distance >= 0;
            }

            var t = distance / direction;
            (from, to) = direction < 0 ? (Math.Max(from, t), to) : (from, Math.Min(to, t));
            return from < to;
        }
    }

    // ---------------------------------------------------------------- unchanged

    public void IntersectClip(int left, int top, int right, int bottom) => target.IntersectClip(left, top, right, bottom);

    public void SetFillMode(bool winding) => target.SetFillMode(winding);

    public void SetStretchMode(bool smooth) => target.SetStretchMode(smooth);

    public void SetMiterLimit(int limit) => target.SetMiterLimit(limit);

    public void SelectDefaultBrush() => target.SelectDefaultBrush();

    public void FillRectangle(int x, int y, int width, int height) => target.FillRectangle(x, y, width, height);

    public void DrawBitmap(in RecordedBitmap bitmap, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> bits) => target.DrawBitmap(bitmap, palette, bits);
}
