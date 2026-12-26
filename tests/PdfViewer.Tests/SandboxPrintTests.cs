using PdfViewer.Core.Sandbox;

namespace PdfViewer.Tests;

/// <summary>Printing through a worker (decisions 175, 176): its messages, what the app accepts of a page, time limits and texts.</summary>
public sealed class SandboxPrintTests
{
    private static readonly PrintTarget Target = new(4961, 7016, -120, -100, 5000, 7100, 0, 0, 2480, 3508, 3);

    private static readonly PreparePrintRequest Prepare = new(new AssembleRequest(new[] { new AssemblyPage(0, 5, 270, -1), new AssemblyPage(1, 0, 0, 2) }, 1, true));

    private static readonly PrintPageRequest Page = new(4, Target, true, 1L << 28);

    private static readonly PrintBandRequest Band = new(4, 2480, 3508, 1, 845, 845, true, false, 0x5678, 8L << 20);

    private static byte[] Body(WorkerRequest request)
    {
        using var writer = request.Write(3);
        return writer.Finish()[WireFrame.HeaderSize..].ToArray();
    }

    [Fact]
    public void Requests_arrive_unchanged()
    {
        Assert.Equal(Page, WorkerRequest.Read(WorkerMessage.PrintPage, Body(Page)));
        Assert.Equal(Band, WorkerRequest.Read(WorkerMessage.PrintBand, Body(Band)));
        var pages = Assert.IsType<PreparePrintRequest>(WorkerRequest.Read(WorkerMessage.PreparePrint, Body(Prepare))).Pages;
        Assert.Equal(Prepare.Pages.Pages, pages.Pages);
        Assert.Equal((1, true), (pages.BaseSource, pages.FlattenForms));
    }

    [Fact]
    public void Broken_requests_are_refused_and_nothing_else_happens()
    {
        var random = new Random(20261225);
        foreach (var request in new WorkerRequest[] { Prepare, Page, Band })
        {
            var body = Body(request);
            for (var length = 0; length < body.Length; length++)
            {
                Assert.Throws<WireFormatException>(() => WorkerRequest.Read(request.Kind, body.AsSpan(0, length)));
            }

            Assert.Throws<WireFormatException>(() => WorkerRequest.Read(request.Kind, body.Append((byte)0).ToArray()));
            for (var round = 0; round < 6000; round++)
            {
                var changed = (byte[])body.Clone();
                changed[random.Next(changed.Length)] = (byte)random.Next(256);
                changed[random.Next(changed.Length)] = 0xFF;
                Assert.True(Record.Exception(() => WorkerRequest.Read(request.Kind, changed)) is null or WireFormatException);
            }
        }
    }

    [Fact]
    public void The_worker_refuses_pages_and_bands_that_make_no_sense()
    {
        foreach (var page in new[]
                 {
                     Page with { Page = -1 }, Page with { MaxBytes = 0 }, Page with { Target = Target with { SurfaceWidth = 0 } }, Page with { Target = Target with { SurfaceHeight = PrintTarget.MaxSurface + 1 } },
                     Page with { Target = Target with { Width = 0 } }, Page with { Target = Target with { X = int.MinValue } }, Page with { Target = Target with { ClipWidth = -1 } }, Page with { Target = Target with { QuarterTurns = 4 } },
                 })
        {
            Assert.Throws<WireFormatException>(() => WorkerRequest.Read(WorkerMessage.PrintPage, Body(page)));
        }

        foreach (var band in new[]
                 {
                     Band with { Rows = 846 }, // one row more than the buffer holds
                     Band with { Top = 2664 }, // beyond the last row
                     Band with { Top = -1 }, Band with { Rows = 0 }, Band with { Width = int.MaxValue }, Band with { BufferBytes = WireLimits.MaxBitmapBytes + 1 }, Band with { BufferBytes = -1 },
                 })
        {
            Assert.Throws<WireFormatException>(() => WorkerRequest.Read(WorkerMessage.PrintBand, Body(band)));
        }
    }

    [Fact]
    public void Only_the_app_sends_print_requests()
    {
        foreach (var kind in new[] { WorkerMessage.PreparePrint, WorkerMessage.PrintPage, WorkerMessage.PrintBand })
        {
            Assert.True(WireLimits.FromApp(kind) > 0);
            Assert.Equal(-1, WireLimits.FromWorker(kind));
        }

        Assert.Equal(4, WireLimits.ProtocolVersion);
    }

    [Fact]
    public void A_page_is_collected_up_to_its_limit()
    {
        var data = Enumerable.Range(0, 700_000).Select(i => (byte)(i * 7)).ToArray();
        var buffer = new RecordingBuffer();
        buffer.Begin(data.Length);
        foreach (var part in data.Chunk(WireLimits.MaxOutputChunk))
        {
            buffer.Add(part);
        }

        Assert.Throws<WireFormatException>(() => buffer.Add(new byte[1]));
        Assert.Throws<WireFormatException>(() => buffer.Add(ReadOnlySpan<byte>.Empty));
        Assert.Equal(data, buffer.Content.ToArray());

        // The next page: nothing of the one before, and its own limit.
        buffer.Begin(10);
        Assert.True(buffer.Content.IsEmpty);
        Assert.Throws<WireFormatException>(() => buffer.Add(new byte[11]));
        buffer.Add(new byte[] { 1, 2 });
        Assert.Equal(new byte[] { 1, 2 }, buffer.Content.ToArray());
        Assert.Throws<WireFormatException>(() => new RecordingBuffer().Add(new byte[1]));
    }

    [Fact]
    public void Only_the_time_the_worker_draws_counts()
    {
        var dog = new WorkerWatchdog();
        dog.OnSent(1, WorkerMessage.PrintPage, TimeSpan.Zero);
        Assert.False(Expired(dog, 0, 179));
        dog.OnAnswered(1, TimeSpan.FromSeconds(179));

        // The driver takes ten minutes for the page: nothing is asked of the worker meanwhile.
        Assert.False(Expired(dog, 180, 780));
        dog.OnSent(2, WorkerMessage.PrintBand, TimeSpan.FromSeconds(780));
        Assert.False(Expired(dog, 781, 959));
        Assert.True(Expired(dog, 960, 962));
        Assert.Equal(WorkerWatchdog.AssembleLimit, WorkerWatchdog.LimitFor(WorkerMessage.PreparePrint));

        static bool Expired(WorkerWatchdog dog, int from, int to) => Enumerable.Range(from, to - from + 1).Any(t => dog.IsExpired(TimeSpan.FromSeconds(t)));
    }

    [Fact]
    public void Every_failure_says_that_nothing_was_changed_and_it_can_be_repeated()
    {
        foreach (var failure in Enum.GetValues<WorkerFailure>())
        {
            Assert.EndsWith("Ihr Dokument ist unverändert. Sie können es erneut versuchen.", WorkerFailureText.PrintFailed(failure), StringComparison.Ordinal);
        }
    }
}
