namespace PdfViewer.Core.Sandbox;

/// <summary>Where a page goes on a sheet, in device pixels of the printer. The app computes all of it (decision 175).</summary>
/// <param name="SurfaceWidth">Width of the printable area.</param>
/// <param name="SurfaceHeight">Its height.</param>
/// <param name="X">Left edge of the page; may be negative (margins of the printer).</param>
/// <param name="Y">Top edge of the page.</param>
/// <param name="Width">Width of the page.</param>
/// <param name="Height">Height of the page.</param>
/// <param name="ClipX">Left edge of the part that is printed.</param>
/// <param name="ClipY">Top edge of the part that is printed.</param>
/// <param name="ClipWidth">Width of the part that is printed.</param>
/// <param name="ClipHeight">Height of the part that is printed.</param>
/// <param name="QuarterTurns">Clockwise turns by 90°, 0 to 3.</param>
public readonly record struct PrintTarget(
    int SurfaceWidth, int SurfaceHeight, int X, int Y, int Width, int Height, int ClipX, int ClipY, int ClipWidth, int ClipHeight, int QuarterTurns)
{
    /// <summary>Largest printable area: about 13 m at 2400 dpi.</summary>
    public const int MaxSurface = 1 << 20;
}

/// <summary>
/// Puts the pages of a print job together and keeps them in the worker (decision 175); the sources were sent before, as for
/// <see cref="AssembleRequest"/>. Progress on the way; the answer is the number of pages.
/// </summary>
public sealed record PreparePrintRequest(AssembleRequest Pages) : WorkerRequest(WorkPriority.Visible)
{
    public override WorkerMessage Kind => WorkerMessage.PreparePrint;

    protected override void WriteBody(WireWriter writer) => Pages.WritePages(writer);
}

/// <summary>
/// Draws a page as vectors: the recording (<see cref="PageRecording"/>) comes in parts (<see cref="WorkerMessage.Output"/>) before the
/// empty answer.
/// </summary>
/// <param name="Page">0-based page of the prepared print.</param>
/// <param name="Target">Where it goes.</param>
/// <param name="Annotations">Draw annotations with the print flag.</param>
/// <param name="MaxBytes">A larger recording is not sent; the answer is <see cref="WorkerError.TooLarge"/>.</param>
public sealed record PrintPageRequest(int Page, PrintTarget Target, bool Annotations, long MaxBytes) : WorkerRequest(WorkPriority.Visible)
{
    public override WorkerMessage Kind => WorkerMessage.PrintPage;

    protected override void WriteBody(WireWriter writer) => writer
        .Number(Page).Number(Target.SurfaceWidth).Number(Target.SurfaceHeight).Number(Target.X).Number(Target.Y).Number(Target.Width).Number(Target.Height)
        .Number(Target.ClipX).Number(Target.ClipY).Number(Target.ClipWidth).Number(Target.ClipHeight).Number(Target.QuarterTurns).Flag(Annotations).LongNumber(MaxBytes);

    internal static PrintPageRequest ReadBody(ref WireReader reader)
    {
        const int Far = PageRecording.MaxCoordinate;
        var page = reader.Number(0, int.MaxValue, "page");
        var target = new PrintTarget(
            reader.Number(1, PrintTarget.MaxSurface, "surface"), reader.Number(1, PrintTarget.MaxSurface, "surface"),
            reader.Number(-Far, Far, "position"), reader.Number(-Far, Far, "position"), reader.Number(1, Far, "size"), reader.Number(1, Far, "size"),
            reader.Number(-Far, Far, "clip"), reader.Number(-Far, Far, "clip"), reader.Number(0, Far, "clip"), reader.Number(0, Far, "clip"),
            reader.Number(0, 3, "turns"));
        var annotations = reader.Flag();
        var maxBytes = reader.LongNumber();
        return maxBytes > 0 ? new PrintPageRequest(page, target, annotations, maxBytes) : throw new WireFormatException("no room for the page");
    }
}

/// <summary>
/// Renders some rows of a page into a shared buffer (BGRA, white background, no gaps between the rows): "Als Bild drucken". The app
/// chooses the size of the bands.
/// </summary>
/// <param name="Page">0-based page of the prepared print.</param>
/// <param name="Width">Pixels of the whole page, after the rotation.</param>
/// <param name="Height">Pixels of the whole page, after the rotation.</param>
/// <param name="QuarterTurns">Clockwise turns by 90°, 0 to 3.</param>
/// <param name="Top">First row.</param>
/// <param name="Rows">Number of rows.</param>
/// <param name="Annotations">Draw annotations with the print flag.</param>
/// <param name="Grayscale">Gray levels only.</param>
/// <param name="BufferHandle">The buffer, as the worker knows it.</param>
/// <param name="BufferBytes">Its size.</param>
public sealed record PrintBandRequest(int Page, int Width, int Height, int QuarterTurns, int Top, int Rows, bool Annotations, bool Grayscale, long BufferHandle, long BufferBytes)
    : WorkerRequest(WorkPriority.Visible)
{
    public override WorkerMessage Kind => WorkerMessage.PrintBand;

    /// <summary>What the rows take.</summary>
    public static long BytesFor(int width, int rows) => 4L * width * rows;

    protected override void WriteBody(WireWriter writer) => writer
        .Number(Page).Number(Width).Number(Height).Number(QuarterTurns).Number(Top).Number(Rows).Flag(Annotations).Flag(Grayscale).LongNumber(BufferHandle).LongNumber(BufferBytes);

    internal static PrintBandRequest ReadBody(ref WireReader reader)
    {
        const int Far = PageRecording.MaxCoordinate;
        var request = new PrintBandRequest(
            reader.Number(0, int.MaxValue, "page"), reader.Number(1, Far, "width"), reader.Number(1, Far, "height"), reader.Number(0, 3, "turns"),
            reader.Number(0, Far, "first row"), reader.Number(1, Far, "rows"), reader.Flag(), reader.Flag(), reader.LongNumber(), reader.LongNumber());
        return request.BufferBytes is > 0 and <= WireLimits.MaxBitmapBytes && BytesFor(request.Width, request.Rows) <= request.BufferBytes && (long)request.Top + request.Rows <= request.Height
            ? request
            : throw new WireFormatException("band does not fit into its buffer");
    }
}

/// <summary>
/// Collects a page while it arrives from the print worker: never more than the app has agreed to. One buffer serves all pages of a job, so
/// printing leaves no large garbage behind, whose collection would stop the user interface.
/// </summary>
public sealed class RecordingBuffer
{
    private byte[] _data = Array.Empty<byte>();
    private long _limit;
    private int _length;

    /// <summary>The next page; what was there before is gone.</summary>
    public void Begin(long limit) => (_limit, _length) = (limit, 0);

    /// <exception cref="WireFormatException">Nothing in the part, or too much.</exception>
    public void Add(ReadOnlySpan<byte> part)
    {
        if (part.IsEmpty || part.Length > _limit - _length)
        {
            throw new WireFormatException(part.IsEmpty ? "empty output" : "output too large");
        }

        if (_length + part.Length > _data.Length)
        {
            Array.Resize(ref _data, (int)Math.Min(Math.Min(_limit, Array.MaxLength), Math.Max(Math.Max(_length + (long)part.Length, 1 << 20), 2L * _data.Length)));
        }

        part.CopyTo(_data.AsSpan(_length));
        _length += part.Length;
    }

    /// <summary>Everything that arrived, until the next <see cref="Begin"/>.</summary>
    public ReadOnlyMemory<byte> Content => _data.AsMemory(0, _length);
}
