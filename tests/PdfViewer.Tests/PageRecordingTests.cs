using System.Buffers.Binary;
using System.Globalization;
using PdfViewer.Core.Sandbox;

namespace PdfViewer.Tests;

/// <summary>
/// A page that comes from the print worker (decision 174): only what PDFium's printer driver uses is accepted, everything is checked
/// before the first call, and whatever a worker taken over by a malicious file sends ends in <see cref="WireFormatException"/>.
/// </summary>
public sealed class PageRecordingTests
{
    private const int Width = 4961;
    private const int Height = 7016;

    // ---------------------------------------------------------------- what is accepted

    [Fact]
    public void Every_allowed_record_becomes_exactly_one_call()
    {
        var calls = Play(Everything().Build());
        Assert.Equal(
            new[]
            {
                "save", "clip 0 0 4961 7016", "stretch smooth", "stretch nearest", "miter 10", "fill winding", "brush 1 0000FF", "select 1", "begin", "move 10 20", "line 30 -40",
                "curve 1,2 3,4 5,6", "curve 100000,2 3,4 5,6 7,8 9,10 11,12", "close", "end", "fill", "default brush", "delete 1", "pen 2 geometric 74240 26 00FF00", "select 2", "begin", "move 1 1", "line 2 2",
                "end", "stroke", "begin", "end", "widen", "clip path", "fill even-odd", "pen 1 0 1 FF0000", "select 1", "begin", "end", "stroke and fill", "default pen", "delete 1", "delete 2",
                "rectangle 5 6 70 80", "bitmap 24 bits 2x-2 at 10 20 30 40, palette 0, bits 16", "bitmap 8 bits 3x1 at 10 20 30 40, palette 1024, bits 4",
                "stencil 1 bits 9x-2 at 10 20 30 40, palette 8, bits 8", "bitmap 32 bits 1x1 at 10 20 30 40, palette 0, bits 4", "restore",
            },
            calls);
    }

    [Fact]
    public void Numbers_beyond_what_Windows_computes_with_are_cut()
    {
        var calls = Play(new Emf().Add(27, int.MaxValue, int.MinValue).Add(30, int.MinValue, 0, int.MaxValue, 5).Build());
        Assert.Equal(new[] { "move 134217727 -134217727", "clip -134217727 0 134217727 5" }, calls);
    }

    [Fact]
    public void An_empty_page_is_a_page()
    {
        Assert.Empty(Play(new Emf().Build()));
        Assert.Equal(108 + 12 + 16 + 16 + 20, PageRecording.Read(new Emf().Build(), Width, Height).Length);
    }

    // ---------------------------------------------------------------- what is refused

    [Fact]
    public void Everything_that_is_not_on_the_list_is_refused()
    {
        var allowed = new uint[] { 5, 19, 21, 27, 30, 33, 34, 37, 38, 39, 40, 54, 58, 59, 60, 61, 62, 63, 64, 66, 67, 76, 81, 88, 95 };
        for (uint type = 0; type < 300; type++)
        {
            foreach (var numbers in new[] { 0, 1, 2, 4, 23, 40 })
            {
                if (!allowed.Contains(type))
                {
                    Refused(new Emf().Add(type, new int[numbers]));
                }
            }
        }

        // By name what must never get through: comments (EMF+, spool data), escapes, text, fonts, regions, transforms, color profiles, file names.
        foreach (var type in new uint[] { 70, 105, 106, 83, 84, 108, 82, 75, 35, 36, 98, 99, 100, 121, 0x40000000, uint.MaxValue })
        {
            Refused(new Emf().Add(type, new int[30]));
        }
    }

    [Fact]
    public void The_header_must_fit_the_data()
    {
        var good = Everything().Build();
        PageRecording.Read(good, Width, Height);
        foreach (var (offset, value) in new[] { (0, 2), (4, 100), (40, 0), (44, 0x10001), (48, good.Length - 4), (48, int.MaxValue), (52, 4), (52, int.MaxValue), (56, 0xFFFF), (56, 0x10003), (60, 1), (64, 108), (68, 1), (88, 40), (92, 108), (96, 1) })
        {
            RefusedBytes(With(good, offset, value));
        }

        RefusedBytes(Array.Empty<byte>());
        RefusedBytes(new byte[108]);
        Assert.Throws<WireFormatException>(() => PageRecording.Read(good, Width - 1, Height));
        Assert.Throws<WireFormatException>(() => PageRecording.Read(good, Width, Height + 1));
    }

    [Fact]
    public void The_units_come_first_and_never_change()
    {
        Refused(new Emf().Add(17, 8));
        Refused(new Emf().Add(17, 1));
        Refused(new Emf().Add(9, Width, Height));
        Refused(new Emf().Add(11, 1920, 1080));
        Refused(new Emf().Add(10, 0, 0));
        Refused(new Emf().Add(12, 0, 0));
        var data = new Emf().Build();
        RefusedBytes(With(data, 108 + 8, 1)); // MM_TEXT
        RefusedBytes(With(data, 120 + 8, Width + 1));
        RefusedBytes(With(data, 136 + 8, 0));
    }

    [Fact]
    public void The_end_is_the_end()
    {
        var data = new Emf().Build();
        RefusedBytes(With(data, data.Length - 12, 1)); // palette entries
        RefusedBytes(With(data, data.Length - 4, 24));
        Refused(new Emf().Add(14, 0, 16, 20)); // one in the middle
        RefusedBytes(With(data.Concat(new byte[8]).ToArray(), 48, data.Length + 8));
    }

    [Fact]
    public void Pens_and_brushes_are_only_used_while_they_exist()
    {
        Refused(new Emf().Add(37, 1));
        Refused(new Emf().Add(40, 1));
        Refused(new Emf().Add(39, 0, 0, 0, 0));
        Refused(new Emf().Add(39, -1, 0, 0, 0));
        Refused(new Emf().Add(39, PageRecording.MaxSlots + 1, 0, 0, 0));
        Refused(new Emf().Add(39, 1, 0, 0, 0).Add(39, 1, 0, 0, 0)); // the first one would never be deleted
        Refused(new Emf().Add(39, 1, 0, 0, 0).Add(37, 1).Add(40, 1)); // selected
        Refused(new Emf().Add(39, 1, 0, 0, 0).Add(37, 1).Add(33).Add(37, unchecked((int)0x80000000)).Add(40, 1).Add(34, -1)); // selected in a saved state
        Refused(new Emf().Add(37, unchecked((int)0x8000000D))); // a font
        Refused(new Emf().Add(37, unchecked((int)0x80000001))); // another brush of Windows
        Assert.Equal(
            new[] { "brush 1 000000", "select 1", "save", "default brush", "restore", "default brush", "delete 1" },
            Play(new Emf().Add(39, 1, 0, 0, 0).Add(37, 1).Add(33).Add(37, unchecked((int)0x80000000)).Add(34, -1).Add(37, unchecked((int)0x80000000)).Add(40, 1).Build()));
    }

    [Fact]
    public void Only_plain_pens_and_brushes_are_created()
    {
        Refused(new Emf().Add(39, 1, 3, 0, 0)); // pattern
        Refused(new Emf().Add(39, 1, 0, 0, 1)); // hatch
        Refused(new Emf().Add(39, 1, 0, 0x01000000, 0)); // palette index as a color
        Refused(new Emf().Add(38, 1, 1, 1, 0, 0)); // dashes of Windows
        foreach (var (index, value) in new[] { (2, 40), (4, 4), (5, 0x10001), (5, 0x00000), (5, 0x10300), (5, 0x13000), (5, 0x20000), (5, 0x10010), (7, 5), (8, -1), (9, 1), (10, 1), (10, -1), (10, 17), (10, int.MaxValue) })
        {
            var pen = new[] { 1, 56, 0, 56, 0, 0x10000, 5, 0, 0xFF, 0, 0, 0 };
            Play(new Emf().Add(95, pen).Build());
            pen[index] = value;
            Refused(new Emf().Add(95, pen));
        }
    }

    [Fact]
    public void Paths_are_opened_closed_and_used_in_this_order()
    {
        // Without a pen of its own nothing is stroked: Windows did not create the pen (more than 16 dashes), and it would be thin and black.
        foreach (var type in new uint[] { 63, 64 })
        {
            Refused(new Emf().Add(59).Add(60).Add(type, 0, 0, 0, 0));
        }

        Refused(new Emf().Add(59).Add(60).Add(66));
        Refused(new Emf().Add(27, 1, 1).Add(54, 5, 5));

        foreach (var type in new uint[] { 60, 61 })
        {
            Refused(new Emf().Add(type));
        }

        foreach (var type in new uint[] { 62, 63, 64 })
        {
            Refused(new Emf().Add(type, 0, 0, 0, 0));
            Refused(new Emf().Add(59).Add(60).Add(type, 0, 0, 0, 0).Add(type, 0, 0, 0, 0)); // used twice
        }

        Refused(new Emf().Add(66));
        Refused(new Emf().Add(67, 1));
        Refused(new Emf().Add(59)); // never ended
        Refused(new Emf().Add(59).Add(59));
        Refused(new Emf().Add(59).Add(33).Add(34, -1).Add(60));
        Refused(new Emf().Add(88, 0, 0, 0, 0, 3, 0, 0, 0)); // outside of a path
        foreach (var mode in new[] { 0, 2, 5 })
        {
            Refused(new Emf().Add(59).Add(60).Add(67, mode)); // a clip only ever becomes smaller
        }

        foreach (var points in new[] { -3, 0, 1, 2, 4, 6, int.MaxValue / 3 * 3 })
        {
            Refused(new Emf().Add(59).Add(88, 0, 0, 0, 0, points, 1, 2, 3).Add(60));
        }
    }

    [Fact]
    public void Nothing_is_restored_that_was_not_saved_here()
    {
        Refused(new Emf().Add(34, -1));
        Refused(new Emf().Add(33).Add(34, -2));
        Refused(new Emf().Add(33).Add(34, 1));
        Refused(new Emf().Add(33));
        Refused(new Emf().Add(33).Add(34, -1).Add(34, -1));
        var deep = new Emf();
        for (var i = 0; i <= PageRecording.MaxSavedStates; i++)
        {
            deep.Add(33);
        }

        Refused(deep);
    }

    [Fact]
    public void Bitmaps_must_be_complete_and_nothing_but_pixels()
    {
        PageRecording.Read(new Emf().Bitmap(2, -2, 24).Build(), Width, Height);

        // Numbers after type and size: offsets and lengths, usage, operation, part of the bitmap.
        foreach (var (index, value) in new[]
                 {
                     (6, -1), (6, 1), (7, 1), (7, int.MaxValue), (8, 0), (8, 3), (8, int.MaxValue), (9, -2), (9, 3), (10, 0), (10, 84), (11, 44), (11, -1), (12, 80), (12, int.MaxValue),
                     (13, 12), (13, 20), (13, int.MaxValue), (14, 1), (15, 0), (15, 0x00F00021), (15, 0x00B8074A),
                 })
        {
            Refused(new Emf().Bitmap(2, -2, 24, edit: r => BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(8 + (4 * index)), value)));
        }

        // Its header: size, width, height, planes and bits, compression (JPEG, PNG, RLE, fields), colors.
        foreach (var (offset, value) in new[]
                 {
                     (0, 108), (0, 12), (4, 0), (4, -2), (4, 3), (4, int.MaxValue), (8, 0), (8, 3), (8, int.MinValue), (12, 0x180002), (12, 0x100001), (12, 0x40001), (12, 1), (12, 0x400001),
                     (16, 1), (16, 3), (16, 4), (16, 5), (32, 1), (32, -1),
                 })
        {
            Refused(new Emf().Bitmap(2, -2, 24, edit: r => BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(80 + offset), value)));
        }

        Refused(new Emf().Bitmap(2, -2, 24, extra: 4)); // bytes nobody looks at
        Refused(new Emf().Add(81, new int[17]));
        Refused(new Emf().Add(76, 0, 0, 0, 0, 1, 2, 3, 4, 0x00F00021, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 100, 40, 0, 0)); // with a bitmap
        Refused(new Emf().Add(76, 0, 0, 0, 0, 1, 2, 3, 4, 0x00CC0020, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)); // from the screen
    }

    [Fact]
    public void Modes_are_only_the_known_ones()
    {
        foreach (var value in new[] { 0, 3, -1 })
        {
            Refused(new Emf().Add(19, value));
        }

        foreach (var value in new[] { 0, 1, 2, 5 })
        {
            Refused(new Emf().Add(21, value));
        }

        Assert.Equal(new[] { "miter 1", "miter 10000" }, Play(new Emf().Add(58, -5).Add(58, int.MaxValue).Build()));
    }

    // ---------------------------------------------------------------- dashed lines

    /// <summary>What a dashed pen draws: only solid strokes reach the printer, because some drivers forget all but the first dash.</summary>
    [Theory]
    [InlineData("8 4 2 4", "0,0 30,0", "0,0 8,0|12,0 14,0|18,0 26,0")]
    [InlineData("5", "0,0 20,0", "0,0 5,0|10,0 15,0")]
    [InlineData("4 2 1", "0,0 14,0", "0,0 4,0|6,0 7,0|11,0 13,0")]
    [InlineData("10 5", "0,0 8,0 8,20", "0,0 8,0 8,2|8,7 8,17")] // around a corner in one stroke
    [InlineData("10 5", "0,0 20,0 20,10 0,10 close", "0,0 10,0|15,0 20,0 20,5|20,10 10,10|5,10 0,10 0,5")]
    [InlineData("10 5", "0,0 12,0 move 0,50 12,50", "0,0 10,0|0,50 10,50")] // every figure begins anew
    [InlineData("10 5", "7,7 7,7", "")]
    public void Dashes_are_single_strokes(string dashes, string path, string expected)
    {
        var lengths = dashes.Split(' ').Select(int.Parse).ToArray();
        var emf = Dashed(lengths).Add(59);
        var move = true;
        foreach (var step in path.Split(' '))
        {
            if (step == "close")
            {
                emf.Add(61);
            }
            else if (step != "move")
            {
                var point = step.Split(',').Select(int.Parse).ToArray();
                emf.Add(move ? 27u : 54u, point);
            }

            move = step == "move";
        }

        Assert.Equal(expected, Strokes(emf.Add(60).Add(64, 0, 0, 0, 0)));
    }

    [Fact]
    public void A_dashed_line_far_beyond_the_page_costs_no_more_than_the_page_is_wide()
    {
        var calls = Play(Dashed(3, 3).Add(59).Add(27, -PageRecording.MaxCoordinate, 50).Add(54, PageRecording.MaxCoordinate, 50).Add(27, 0, -5000).Add(54, Width, -5000).Add(60).Add(64, 0, 0, 0, 0).Build());
        var lines = calls.Where(c => c.StartsWith("line", StringComparison.Ordinal)).Select(c => int.Parse(c.Split(' ')[1], CultureInfo.InvariantCulture)).ToList();
        Assert.InRange(lines.Count, Width / 6, (Width + 400) / 6);
        Assert.True(lines.Min() > -200 && lines.Max() < Width + 200);
        Assert.Equal(calls.Count(c => c == "begin"), calls.Count(c => c == "stroke"));
        Assert.Contains(lines, x => (x + PageRecording.MaxCoordinate) % 6 == 3); // the pattern still counts from the start of the line
    }

    [Fact]
    public void Dashes_follow_a_curve_and_lines_outside_of_paths()
    {
        var circle = Dashed(20, 10).Add(59).Add(27, 1000, 0).Add(5, 0, 0, 0, 0, 3, 1000, 552, 552, 1000, 0, 1000).Add(60).Add(64, 0, 0, 0, 0);
        var points = Play(circle.Build()).Where(c => c.StartsWith("line", StringComparison.Ordinal) || c.StartsWith("move", StringComparison.Ordinal)).Select(c => c.Split(' ')).ToList();
        Assert.All(points, p => Assert.InRange(Math.Sqrt(Math.Pow(int.Parse(p[1], CultureInfo.InvariantCulture), 2) + Math.Pow(int.Parse(p[2], CultureInfo.InvariantCulture), 2)), 998, 1002));
        Assert.InRange(points.Count(p => p[0] == "move"), 51, 54); // a quarter of a circle: 1571 long, 30 per dash and gap

        Assert.Equal("5,5 15,5|20,5 25,5", Strokes(Dashed(10, 5).Add(27, 5, 5).Add(54, 25, 5)));
    }

    /// <summary>Whatever a dashed path is used for: the next line outside of a path is drawn, dashed or solid, not kept back with the path.</summary>
    [Theory]
    [InlineData(62)] // FILLPATH
    [InlineData(63)] // STROKEANDFILLPATH
    [InlineData(64)] // STROKEPATH
    [InlineData(67)] // SELECTCLIPPATH
    public void A_line_after_a_dashed_path_is_not_lost(int use)
    {
        var path = new Func<Emf>(() =>
        {
            var emf = Dashed(10, 5).Add(59).Add(27, 0, 0).Add(54, 12, 0).Add(60);
            return use == 67 ? emf.Add(67, 1) : emf.Add((uint)use, 0, 0, 0, 0);
        });
        Assert.Equal(new[] { "move 5 5", "begin", "move 5 5", "line 15 5", "move 20 5", "line 25 5", "end", "stroke", "move 25 5" }, Play(path().Add(27, 5, 5).Add(54, 25, 5).Build())[^9..]);
        Assert.Equal(new[] { "move 5 5", "line 25 5" }, Play(path().Add(38, 2, 0, 1, 0, 0).Add(37, 2).Add(27, 5, 5).Add(54, 25, 5).Build())[^2..]);
    }

    [Fact]
    public void Filling_and_clipping_with_a_dashed_pen_use_the_right_path()
    {
        var path = new Func<Emf>(() => Dashed(10, 5).Add(59).Add(27, 0, 0).Add(54, 12, 0).Add(61).Add(60));
        Assert.Equal(new[] { "begin", "move 0 0", "line 12 0", "close", "end", "fill" }, Play(path().Add(62, 0, 0, 0, 0).Build()).Skip(2));
        Assert.Equal(new[] { "begin", "move 0 0", "line 12 0", "close", "end", "clip path" }, Play(path().Add(67, 1).Build()).Skip(2));
        Assert.Equal(new[] { "begin", "move 0 0", "line 10 0", "move 9 0", "line 0 0", "end", "widen", "clip path" }, Play(path().Add(66).Add(67, 1).Build()).Skip(2));
        var both = Play(path().Add(63, 0, 0, 0, 0).Build()).Skip(2).ToList();
        Assert.Equal(new[] { "begin", "move 0 0", "line 12 0", "close", "end", "fill", "begin", "move 0 0", "line 10 0", "move 9 0", "line 0 0", "end", "stroke" }, both);
        Assert.Equal(new[] { "save", "default pen", "restore", "begin", "move 0 0", "line 10 0", "end", "stroke" }, Play(Dashed(10, 5).Add(33).Add(37, unchecked((int)0x80000007)).Add(34, -1).Add(59).Add(27, 0, 0).Add(54, 12, 0).Add(60).Add(64, 0, 0, 0, 0).Build()).Skip(2));
    }

    /// <summary>A dashed pen, one pixel wide, selected.</summary>
    private static Emf Dashed(params int[] lengths) =>
        new Emf().Add(95, new[] { 1, 0, 0, 0, 0, 0x10207, 1, 0, 0, 0, lengths.Length }.Concat(lengths).Append(0).ToArray()).Add(37, 1);

    /// <summary>The strokes as "x,y x,y|x,y x,y".</summary>
    private static string Strokes(Emf emf)
    {
        var strokes = new List<string>();
        foreach (var parts in Play(emf.Build()).Select(c => c.Split(' ')))
        {
            if (parts[0] == "move")
            {
                strokes.Add($"{parts[1]},{parts[2]}");
            }
            else if (parts[0] == "line")
            {
                strokes[^1] += $" {parts[1]},{parts[2]}";
            }
        }

        return string.Join('|', strokes.Where(s => s.Contains(' ', StringComparison.Ordinal)));
    }

    // ---------------------------------------------------------------- cut off, changed, random

    [Fact]
    public void Cut_off_anywhere_it_is_refused()
    {
        var data = Everything().Build();
        for (var length = 0; length < data.Length; length++)
        {
            RefusedBytes(data[..length]);
            if (length >= 108)
            {
                RefusedBytes(With(data[..length], 48, length)); // also if its header admits it
            }
        }
    }

    [Fact]
    public void Changed_and_random_recordings_are_drawn_by_the_rules_or_refused()
    {
        var data = Everything().Build();
        var random = new Random(20261225);
        var accepted = 0;
        for (var round = 0; round < 60_000; round++)
        {
            var changed = (byte[])data.Clone();
            for (var i = random.Next(1, 4); i > 0; i--)
            {
                var at = random.Next(changed.Length / 4) * 4;
                BinaryPrimitives.WriteInt32LittleEndian(changed.AsSpan(at), random.Next(5) switch { 0 => 0, 1 => -1, 2 => int.MaxValue, 3 => random.Next(130), _ => random.Next() });
            }

            PageRecording recording;
            try
            {
                recording = PageRecording.Read(changed, Width, Height);
            }
            catch (WireFormatException)
            {
                continue;
            }

            // Accepted: then it plays without an error, and the target sees no call that breaks its rules.
            accepted++;
            recording.Play(new Recorder(), CancellationToken.None);
        }

        Assert.InRange(accepted, 1, 59_999);
        for (var round = 0; round < 2_000; round++)
        {
            var noise = new byte[random.Next(400)];
            random.NextBytes(noise);
            RefusedBytes(noise);
        }
    }

    [Fact]
    public void Playing_stops_when_it_is_canceled()
    {
        var recording = PageRecording.Read(Everything().Build(), Width, Height);
        Assert.ThrowsAny<OperationCanceledException>(() => recording.Play(new Recorder(), new CancellationToken(canceled: true)));
    }

    [Fact]
    public void The_size_of_a_page_is_limited_by_the_paper()
    {
        Assert.True(PageRecording.LimitFor(Width, Height) > 2L * Width * Height * 4);
        Assert.Equal(1L << 30, PageRecording.LimitFor(int.MaxValue, int.MaxValue));
        Assert.Equal(256L << 20, PageRecording.LimitFor(-1, 5));
    }

    // ---------------------------------------------------------------- helpers

    private static Emf Everything() => new Emf()
        .Add(33).Add(30, 0, 0, Width, Height).Add(21, 4).Add(21, 3).Add(58, 10).Add(19, 2)
        .Add(39, 1, 0, 0xFF, 0).Add(37, 1).Add(59).Add(27, 10, 20).Add(54, 30, -40)
        .Add(88, 0, 0, 0, 0, 3, 1 | (2 << 16), 3 | (4 << 16), 5 | (6 << 16)).Add(5, 0, 0, 0, 0, 6, 100_000, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12).Add(61).Add(60).Add(62, 0, 0, 0, 0)
        .Add(37, unchecked((int)0x80000000)).Add(40, 1)
        .Add(95, 2, 64, 0, 64, 0, 74247, 26, 0, 0xFF00, 0, 2, 100, 50, 0).Add(37, 2).Add(59).Add(27, 1, 1).Add(54, 2, 2).Add(60).Add(64, 0, 0, 0, 0)
        .Add(59).Add(60).Add(66).Add(67, 1).Add(19, 1)
        .Add(38, 1, 0, 1, 0, 0xFF0000).Add(37, 1).Add(59).Add(60).Add(63, 0, 0, 0, 0).Add(37, unchecked((int)0x80000007)).Add(40, 1).Add(40, 2)
        .Add(76, 0, 0, 0, 0, 5, 6, 70, 80, 0x00F00021, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)
        .Bitmap(2, -2, 24).Bitmap(3, 1, 8).Bitmap(9, -2, 1, operation: 0x00B8074A).Bitmap(1, 1, 32)
        .Add(34, -1);

    private static List<string> Play(byte[] data)
    {
        var recorder = new Recorder();
        PageRecording.Read(data, Width, Height).Play(recorder, CancellationToken.None);
        return recorder.Calls;
    }

    private static void Refused(Emf emf) => RefusedBytes(emf.Build());

    private static void RefusedBytes(byte[] data) => Assert.Throws<WireFormatException>(() => PageRecording.Read(data, Width, Height));

    private static byte[] With(byte[] data, int offset, int value)
    {
        var copy = (byte[])data.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(offset), value);
        return copy;
    }

    /// <summary>Builds a recording as the worker sends it.</summary>
    private sealed class Emf
    {
        private readonly List<byte[]> _records = new();

        public Emf Add(uint type, params int[] numbers)
        {
            var record = new byte[8 + (4 * numbers.Length)];
            BinaryPrimitives.WriteUInt32LittleEndian(record, type);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(4), record.Length);
            Buffer.BlockCopy(numbers, 0, record, 8, 4 * numbers.Length);
            _records.Add(record);
            return this;
        }

        public Emf Bitmap(int width, int height, int bits, int operation = 0x00CC0020, int extra = 0, Action<byte[]>? edit = null)
        {
            var palette = bits switch { 1 => 2, 8 => 256, _ => 0 };
            var size = ((width * bits) + 31) / 32 * 4 * Math.Abs(height);
            var info = 40 + (4 * palette);
            var numbers = new int[(80 - 8 + info + size + extra) / 4];
            new[] { 0, 0, 0, 0, 10, 20, 0, 0, width, Math.Abs(height), 80, info, 80 + info, size, 0, operation, 30, 40, 40, width, height, 1 | (bits << 16) }.CopyTo(numbers, 0);
            Add(81, numbers);
            edit?.Invoke(_records[^1]);
            return this;
        }

        public byte[] Build()
        {
            var units = new Emf().Add(17, 8).Add(9, Width, Height).Add(11, 1920, 1080)._records;
            var end = new Emf().Add(14, 0, 16, 20)._records;
            var body = units.Concat(_records).Concat(end).ToList();
            var header = new byte[108];
            foreach (var (offset, value) in new[] { (0, 1), (4, 108), (40, 0x464D4520), (44, 0x10000), (48, 108 + body.Sum(r => r.Length)), (52, 1 + body.Count), (56, 3), (72, 1920), (76, 1080) })
            {
                BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(offset), value);
            }

            return body.Prepend(header).SelectMany(r => r).ToArray();
        }
    }

    /// <summary>Writes down the calls and checks the promises of <see cref="IRecordingTarget"/>.</summary>
    private sealed class Recorder : IRecordingTarget
    {
        private readonly HashSet<int> _slots = new();
        private int _depth;

        public List<string> Calls { get; } = new();

        private void Add(FormattableString call) => Calls.Add(call.ToString(CultureInfo.InvariantCulture));

        public void SaveState()
        {
            _depth++;
            Add($"save");
        }

        public void RestoreState()
        {
            Assert.True(--_depth >= 0);
            Add($"restore");
        }

        public void IntersectClip(int left, int top, int right, int bottom) => Add($"clip {left} {top} {right} {bottom}");

        public void SetFillMode(bool winding) => Add($"fill {(winding ? "winding" : "even-odd")}");

        public void SetStretchMode(bool smooth) => Add($"stretch {(smooth ? "smooth" : "nearest")}");

        public void SetMiterLimit(int limit) => Add($"miter {limit}");

        public void CreateBrush(int slot, uint color)
        {
            Assert.True(_slots.Add(slot));
            Add($"brush {slot} {color:X6}");
        }

        public void CreatePen(int slot, RecordedPen pen)
        {
            Assert.True(_slots.Add(slot) && pen.Dashes.Count == 0 && (pen.Style & 0xF) == 0 && pen.Color <= 0xFFFFFF);
            Add($"pen {slot} {(pen.Style == 0 ? "0" : "geometric " + pen.Style)} {pen.Width} {pen.Color:X6}");
        }

        public void Select(int slot)
        {
            Assert.Contains(slot, _slots);
            Add($"select {slot}");
        }

        public void SelectDefaultBrush() => Add($"default brush");

        public void SelectDefaultPen() => Add($"default pen");

        public void Delete(int slot)
        {
            Assert.True(_slots.Remove(slot));
            Add($"delete {slot}");
        }

        public void BeginPath() => Add($"begin");

        public void EndPath() => Add($"end");

        public void CloseFigure() => Add($"close");

        public void MoveTo(int x, int y) => Add($"move {x} {y}");

        public void LineTo(int x, int y) => Add($"line {x} {y}");

        public void BezierTo(ReadOnlySpan<RecordedPoint> points)
        {
            Assert.Equal(0, points.Length % 3);
            Add($"curve {string.Join(' ', points.ToArray().Select(p => $"{p.X},{p.Y}"))}");
        }

        public void FillPath() => Add($"fill");

        public void StrokePath() => Add($"stroke");

        public void StrokeAndFillPath() => Add($"stroke and fill");

        public void WidenPath() => Add($"widen");

        public void ClipToPath() => Add($"clip path");

        public void FillRectangle(int x, int y, int width, int height) => Add($"rectangle {x} {y} {width} {height}");

        public void DrawBitmap(in RecordedBitmap bitmap, ReadOnlySpan<byte> palette, ReadOnlySpan<byte> bits)
        {
            var b = bitmap;
            Assert.True(b.SourceX >= 0 && b.SourceY >= 0 && b.SourceX + b.SourceWidth <= b.PixelWidth && b.SourceY + b.SourceHeight <= Math.Abs(b.PixelHeight));
            Assert.Equal(((b.PixelWidth * b.BitsPerPixel) + 31) / 32 * 4 * Math.Abs(b.PixelHeight), bits.Length);
            Assert.Equal(b.BitsPerPixel switch { 1 => 8, 8 => 1024, _ => 0 }, palette.Length);
            Add($"{(b.IsMask ? "stencil" : "bitmap")} {b.BitsPerPixel} bits {b.PixelWidth}x{b.PixelHeight} at {b.X} {b.Y} {b.Width} {b.Height}, palette {palette.Length}, bits {bits.Length}");
        }
    }
}
