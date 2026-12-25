using System.Buffers.Binary;

namespace PdfViewer.Core.Sandbox;

/// <summary>
/// A page as PDFium has drawn it in the print worker: an enhanced metafile (EMF) whose units are the pixels of the printer
/// (decision 174). The worker counts as taken over, so the file is never handed to Windows. <see cref="Read"/> goes through every
/// record once before anything is printed; <see cref="Play"/> goes the same way again and calls the few functions of
/// <see cref="IRecordingTarget"/>. Allowed is only what PDFium's own printer driver uses: paths, solid pens and brushes, rectangular
/// and path clips, uncompressed bitmaps. No escapes, no comments (EMF+), no regions, transforms, text, fonts, color profiles.
/// </summary>
public sealed class PageRecording
{
    /// <summary>Windows computes with 27 bits and a sign; whatever a page draws beyond that lies far outside of any paper.</summary>
    public const int MaxCoordinate = (1 << 27) - 1;

    /// <summary>Pens and brushes at the same time (PDFium: two).</summary>
    public const int MaxSlots = 64;

    /// <summary>Saved states inside each other (PDFium: one per nested form).</summary>
    public const int MaxSavedStates = 4096;

    private const int HeaderSize = 108;
    private const uint Signature = 0x464D4520; // " EMF"
    private const uint Version = 0x10000;
    private const uint WhiteBrush = 0x80000000;
    private const uint BlackPen = 0x80000007;

    private const uint PatternCopy = 0x00F00021;
    private const uint SourceCopy = 0x00CC0020;

    /// <summary>The operation PDFium uses for stencils: the brush where the mask is black, the page where it is white.</summary>
    private const uint StencilCopy = 0x00B8074A;

    /// <summary>PS_GEOMETRIC; PS_USERSTYLE; the ends round, square, flat; the joins round, bevel, miter.</summary>
    private const uint GeometricPen = 0x10000;
    private const uint DashedPen = 7;
    private const int MaxDashes = 16;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _width;
    private readonly int _height;

    private PageRecording(ReadOnlyMemory<byte> data, int width, int height) => (_data, _width, _height) = (data, width, height);

    public int Length => _data.Length;

    /// <summary>
    /// Most bytes a page may take: twice its area as a picture, which is what PDFium makes of a page full of transparency, and room
    /// for drawings; at most 1 GB.
    /// </summary>
    public static long LimitFor(int width, int height) =>
        Math.Min(1L << 30, (256L << 20) + (8L * Math.Clamp(width, 0, MaxCoordinate) * Math.Clamp(height, 0, MaxCoordinate)));

    /// <summary>Checks the whole recording.</summary>
    /// <param name="data">Memory of this process: nobody else may change it afterwards.</param>
    /// <param name="width">Width of the printable area the worker was told, in device pixels.</param>
    /// <param name="height">Its height.</param>
    /// <exception cref="WireFormatException">Anything in it is not exactly as expected.</exception>
    public static PageRecording Read(ReadOnlyMemory<byte> data, int width, int height)
    {
        Walk(data.Span, width, height, null, CancellationToken.None);
        return new PageRecording(data, width, height);
    }

    /// <summary>Draws the page. Dashed lines arrive as single strokes (<see cref="DashingTarget"/>), so all pens are solid. The target's state is as before afterwards, except for its fill and stretch mode and miter limit.</summary>
    public void Play(IRecordingTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        Walk(_data.Span, _width, _height, new DashingTarget(target, _width, _height, cancellationToken), cancellationToken);
    }

    private static void Walk(ReadOnlySpan<byte> data, int width, int height, IRecordingTarget? target, CancellationToken cancellationToken)
    {
        var records = ReadHeader(data);
        var state = new State(target);
        var rest = data;
        for (var index = 0; index < records; index++)
        {
            if (rest.Length < 8)
            {
                throw Bad("record cut off");
            }

            var type = Unsigned(rest, 0);
            var size = Unsigned(rest, 4);
            if (size < 8 || size % 4 != 0 || size > rest.Length)
            {
                throw Bad("record size");
            }

            var record = new Record(rest[..(int)size]);
            rest = rest[(int)size..];
            if (index % 1024 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            // The first records are always the same: header, then the units (one unit = one pixel of the printer).
            switch (index)
            {
                case 0:
                    break; // checked above
                case 1:
                    Expect(type == 17 && record.Is(12) && record.Number(0) == 8, "map mode");
                    break;
                case 2:
                    Expect(type == 9 && record.Is(16) && record.Number(0) == width && record.Number(1) == height, "page size");
                    break;
                case 3:
                    Expect(type == 11 && record.Is(16) && record.Number(0) > 0 && record.Number(1) > 0, "reference size");
                    break;
                case var _ when index == records - 1:
                    Expect(type == 14 && record.Is(20) && record.Number(0) == 0 && record.Number(2) == 20, "end");
                    break;
                default:
                    if (type == 81)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    state.Apply(type, record);
                    break;
            }
        }

        if (!rest.IsEmpty)
        {
            throw Bad("data behind the end");
        }

        state.Finish();
    }

    private static uint ReadHeader(ReadOnlySpan<byte> data)
    {
        if (data.Length < HeaderSize || Unsigned(data, 0) != 1 || Unsigned(data, 4) != HeaderSize)
        {
            throw Bad("header");
        }

        var records = Unsigned(data, 52);
        var ok = Unsigned(data, 40) == Signature && Unsigned(data, 44) == Version
            && Unsigned(data, 48) == (uint)data.Length
            && records >= 5 && records <= data.Length / 8
            && BinaryPrimitives.ReadUInt16LittleEndian(data[56..]) <= MaxSlots + 1
            && BinaryPrimitives.ReadUInt16LittleEndian(data[58..]) == 0
            && Unsigned(data, 60) == 0 && Unsigned(data, 64) == 0 // no description
            && Unsigned(data, 68) == 0 // no palette
            && Unsigned(data, 88) == 0 && Unsigned(data, 92) == 0 && Unsigned(data, 96) == 0; // no pixel format, no OpenGL
        return ok ? records : throw Bad("header");
    }

    private static uint Unsigned(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);

    private static WireFormatException Bad(string what) => new("recording: " + what);

    private static void Expect(bool condition, string what)
    {
        if (!condition)
        {
            throw Bad(what);
        }
    }

    /// <summary>One record; the numbers after type and size count from 0.</summary>
    private readonly ref struct Record(ReadOnlySpan<byte> data)
    {
        public ReadOnlySpan<byte> Data { get; } = data;

        public int Number(int index) => BinaryPrimitives.ReadInt32LittleEndian(Data[(8 + (4 * index))..]);

        public uint Unsigned(int index) => (uint)Number(index);

        public int Coordinate(int index) => Math.Clamp(Number(index), -MaxCoordinate, MaxCoordinate);

        public int Short(int offset) => BinaryPrimitives.ReadInt16LittleEndian(Data[offset..]);

        public bool Is(int size) => Data.Length == size;

        /// <summary>A plain color; the highest byte would select a palette or a color profile.</summary>
        public uint Color(int index)
        {
            var color = Unsigned(index);
            return color <= 0xFFFFFF ? color : throw Bad("color");
        }
    }

    private enum PathState
    {
        None,
        Open,
        Complete,
    }

    /// <summary>What was created, selected and saved so far. Pens and brushes are counted wherever they are in use, also in saved states.</summary>
    private sealed class State(IRecordingTarget? target)
    {
        private readonly bool[] _filled = new bool[MaxSlots + 1];
        private readonly bool[] _isPen = new bool[MaxSlots + 1];
        private readonly int[] _uses = new int[MaxSlots + 1];
        private readonly Stack<(int Pen, int Brush)> _saved = new();
        private PathState _path;
        private int _pen;
        private int _brush;
        private RecordedPoint[] _points = new RecordedPoint[3];

        public void Apply(uint type, Record record)
        {
            switch (type)
            {
                case 27: // MOVETOEX
                    Expect(record.Is(16), "point");
                    target?.MoveTo(record.Coordinate(0), record.Coordinate(1));
                    return;
                case 54: // LINETO
                    Expect(record.Is(16), "point");
                    Expect(_path == PathState.Open || _pen != 0, "no pen");
                    target?.LineTo(record.Coordinate(0), record.Coordinate(1));
                    return;
                case 5: // POLYBEZIERTO
                    ReadCurves(record, wide: true);
                    return;
                case 88: // POLYBEZIERTO16
                    ReadCurves(record, wide: false);
                    return;
                case 61: // CLOSEFIGURE
                    Expect(record.Is(8) && _path == PathState.Open, "figure");
                    target?.CloseFigure();
                    return;
                case 60: // ENDPATH
                    Expect(record.Is(8) && _path == PathState.Open, "path end");
                    _path = PathState.Complete;
                    target?.EndPath();
                    return;
            }

            Expect(_path != PathState.Open, "record inside a path");
            switch (type)
            {
                case 59: // BEGINPATH
                    Expect(record.Is(8), "path");
                    _path = PathState.Open;
                    target?.BeginPath();
                    break;
                case 62: // FILLPATH
                    UsePath(record, 24);
                    target?.FillPath();
                    break;
                case 63: // STROKEANDFILLPATH
                    UsePath(record, 24);
                    Expect(_pen != 0, "no pen");
                    target?.StrokeAndFillPath();
                    break;
                case 64: // STROKEPATH
                    UsePath(record, 24);
                    Expect(_pen != 0, "no pen"); // Windows could not create it, e.g. with more than 16 dashes: refused, never drawn thin and black
                    target?.StrokePath();
                    break;
                case 66: // WIDENPATH
                    UsePath(record, 8);
                    Expect(_pen != 0, "no pen");
                    _path = PathState.Complete;
                    target?.WidenPath();
                    break;
                case 67: // SELECTCLIPPATH, always narrowing (RGN_AND)
                    UsePath(record, 12);
                    Expect(record.Number(0) == 1, "clip mode");
                    target?.ClipToPath();
                    break;
                case 30: // INTERSECTCLIPRECT
                    Expect(record.Is(24), "clip");
                    target?.IntersectClip(record.Coordinate(0), record.Coordinate(1), record.Coordinate(2), record.Coordinate(3));
                    break;
                case 33: // SAVEDC
                    Expect(record.Is(8) && _saved.Count < MaxSavedStates, "saved states");
                    _saved.Push((_pen, _brush));
                    _uses[_pen]++;
                    _uses[_brush]++;
                    target?.SaveState();
                    break;
                case 34: // RESTOREDC, always the last one: never more than was saved here
                    Expect(record.Is(12) && record.Number(0) == -1 && _saved.Count > 0, "saved states");
                    _uses[_pen]--;
                    _uses[_brush]--;
                    (_pen, _brush) = _saved.Pop();
                    target?.RestoreState();
                    break;
                case 19: // SETPOLYFILLMODE
                    Expect(record.Is(12) && record.Number(0) is 1 or 2, "fill mode");
                    target?.SetFillMode(record.Number(0) == 2);
                    break;
                case 21: // SETSTRETCHBLTMODE: COLORONCOLOR or HALFTONE
                    Expect(record.Is(12) && record.Number(0) is 3 or 4, "stretch mode");
                    target?.SetStretchMode(record.Number(0) == 4);
                    break;
                case 58: // SETMITERLIMIT
                    Expect(record.Is(12), "miter limit");
                    target?.SetMiterLimit(Math.Clamp(record.Number(0), 1, 10_000));
                    break;
                case 39: // CREATEBRUSHINDIRECT, solid only
                    Expect(record.Is(24) && record.Number(1) == 0 && record.Number(3) == 0, "brush");
                    var brushColor = record.Color(2);
                    var brushSlot = Fill(record, isPen: false);
                    target?.CreateBrush(brushSlot, brushColor);
                    break;
                case 38: // CREATEPEN, solid only
                    Expect(record.Is(28) && record.Number(1) == 0, "pen");
                    var pen = new RecordedPen(0, Math.Clamp(record.Number(2), 0, MaxCoordinate), record.Color(4), Array.Empty<uint>());
                    var penSlot = Fill(record, isPen: true);
                    target?.CreatePen(penSlot, pen);
                    break;
                case 95: // EXTCREATEPEN
                    var extended = ReadPen(record);
                    var extendedSlot = Fill(record, isPen: true);
                    target?.CreatePen(extendedSlot, extended);
                    break;
                case 37: // SELECTOBJECT
                    Expect(record.Is(12), "object");
                    Select(record);
                    break;
                case 40: // DELETEOBJECT
                    Expect(record.Is(12), "object");
                    var deleted = Filled(record);
                    Expect(_uses[deleted] == 0, "object deleted while in use");
                    _filled[deleted] = false;
                    target?.Delete(deleted);
                    break;
                case 76: // BITBLT without a bitmap: a filled rectangle
                    Expect(
                        record.Is(100) && record.Unsigned(8) == PatternCopy && record.Number(19) == 0 && record.Number(20) == 0 && record.Number(21) == 0 && record.Number(22) == 0,
                        "rectangle");
                    target?.FillRectangle(record.Coordinate(4), record.Coordinate(5), record.Coordinate(6), record.Coordinate(7));
                    break;
                case 81: // STRETCHDIBITS
                    ReadBitmap(record);
                    break;
                default:
                    throw Bad("record not allowed");
            }
        }

        /// <summary>Every state that was saved is restored, no path is left open.</summary>
        public void Finish()
        {
            if (_saved.Count != 0 || _path == PathState.Open)
            {
                throw Bad("incomplete");
            }
        }

        private void UsePath(Record record, int size)
        {
            Expect(record.Is(size) && _path == PathState.Complete, "no path");
            _path = PathState.None;
        }

        private int Fill(Record record, bool isPen)
        {
            var slot = record.Number(0);
            Expect(slot is >= 1 and <= MaxSlots && !_filled[slot], "object number");
            (_filled[slot], _isPen[slot]) = (true, isPen);
            return slot;
        }

        private int Filled(Record record)
        {
            var slot = record.Number(0);
            Expect(slot is >= 1 and <= MaxSlots && _filled[slot], "object number");
            return slot;
        }

        private void Select(Record record)
        {
            switch (record.Unsigned(0))
            {
                case WhiteBrush:
                    Use(ref _brush, 0);
                    target?.SelectDefaultBrush();
                    break;
                case BlackPen:
                    Use(ref _pen, 0);
                    target?.SelectDefaultPen();
                    break;
                default:
                    var slot = Filled(record);
                    Use(ref _isPen[slot] ? ref _pen : ref _brush, slot);
                    target?.Select(slot);
                    break;
            }
        }

        private void Use(ref int selected, int slot)
        {
            _uses[selected]--;
            _uses[slot]++;
            selected = slot;
        }

        private void ReadCurves(Record record, bool wide)
        {
            Expect(_path == PathState.Open && record.Data.Length >= 28, "curve");
            var count = record.Number(4);
            var pointSize = wide ? 8 : 4;
            Expect(count > 0 && count % 3 == 0 && record.Data.Length == 28 + ((long)count * pointSize), "curve points");
            if (target is null)
            {
                return;
            }

            if (_points.Length < count)
            {
                _points = new RecordedPoint[count];
            }

            for (var i = 0; i < count; i++)
            {
                _points[i] = wide ? new RecordedPoint(record.Coordinate(5 + (2 * i)), record.Coordinate(6 + (2 * i))) : new RecordedPoint(record.Short(28 + (4 * i)), record.Short(30 + (4 * i)));
            }

            target.BezierTo(_points.AsSpan(0, count));
        }

        private static RecordedPen ReadPen(Record record)
        {
            Expect(record.Data.Length >= 52, "pen");
            var count = record.Number(10);
            var style = record.Unsigned(5);
            Expect(
                record.Number(2) == 0 && record.Number(4) == 0 // no bitmap
                && count is >= 0 and <= MaxDashes && (record.Is(52 + (4 * count)) || record.Is(56 + (4 * count)))
                && (style & ~0x3F0FU) == GeometricPen && (style & 0xF) == (count == 0 ? 0 : DashedPen)
                && (style & 0xF00) <= 0x200 && (style & 0x3000) <= 0x2000
                && record.Number(7) == 0 && record.Number(9) == 0, // solid brush
                "pen");
            var dashes = count == 0 ? Array.Empty<uint>() : new uint[count];
            for (var i = 0; i < count; i++)
            {
                dashes[i] = Math.Clamp(record.Unsigned(11 + i), 1, MaxCoordinate);
            }

            return new RecordedPen(style, (int)Math.Clamp(record.Unsigned(6), 1, MaxCoordinate), record.Color(8), dashes);
        }

        private void ReadBitmap(Record record)
        {
            const int Start = 80;
            const int InfoSize = 40;
            var data = record.Data;
            Expect(data.Length >= Start + InfoSize, "bitmap");
            var info = data[Start..];
            var (width, height) = (BinaryPrimitives.ReadInt32LittleEndian(info[4..]), BinaryPrimitives.ReadInt32LittleEndian(info[8..]));
            var bits = BinaryPrimitives.ReadUInt16LittleEndian(info[14..]);
            var colors = bits switch
            {
                1 => 2,
                8 => 256,
                24 or 32 => 0,
                _ => throw Bad("bitmap format"),
            };
            var rows = Math.Abs((long)height);
            var stride = (((long)width * bits) + 31) / 32 * 4;
            Expect(
                PageRecording.Unsigned(info, 0) == InfoSize && BinaryPrimitives.ReadUInt16LittleEndian(info[12..]) == 1
                && PageRecording.Unsigned(info, 16) == 0 // not compressed
                && (PageRecording.Unsigned(info, 32) is var used && (used == 0 || used == colors))
                && width is > 0 and <= 1 << 20 && rows is > 0 and <= 1 << 20,
                "bitmap format");
            var bitsStart = Start + InfoSize + (4 * colors);
            Expect(
                record.Number(10) == Start && record.Number(11) == InfoSize + (4 * colors)
                && record.Number(12) == bitsStart && record.Number(13) == stride * rows
                && data.Length - bitsStart - (stride * rows) is >= 0 and < 4
                && record.Number(14) == 0, // the palette holds colors
                "bitmap data");
            var (x, y, w, h) = (record.Number(6), record.Number(7), record.Number(8), record.Number(9));
            Expect(x >= 0 && y >= 0 && w > 0 && h > 0 && (long)x + w <= width && (long)y + h <= rows, "part of the bitmap");
            var isMask = record.Unsigned(15) == StencilCopy;
            Expect(isMask ? bits == 1 : record.Unsigned(15) == SourceCopy, "bitmap operation");
            target?.DrawBitmap(
                new RecordedBitmap(record.Coordinate(4), record.Coordinate(5), record.Coordinate(16), record.Coordinate(17), x, y, w, h, width, height, bits, isMask),
                info.Slice(InfoSize, 4 * colors), data.Slice(bitsStart, (int)(stride * rows)));
        }
    }
}
