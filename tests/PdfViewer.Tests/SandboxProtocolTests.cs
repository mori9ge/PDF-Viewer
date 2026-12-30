using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Archive;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Links;
using PdfViewer.Core.Sandbox;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>
/// The messages between the app and its PDF worker (decision 165): what is written is read back unchanged, and whatever a worker
/// taken over by a malicious file sends instead is refused with <see cref="WireFormatException"/>, nothing else.
/// </summary>
public sealed class SandboxProtocolTests
{
    private delegate object? Reader(ReadOnlySpan<byte> payload);

    private static byte[] Payload(Action<WireWriter> write)
    {
        using var writer = new WireWriter(WorkerMessage.Done, 1);
        write(writer);
        return writer.Finish()[WireFrame.HeaderSize..].ToArray();
    }

    // ---------------------------------------------------------------- valid messages

    public static TheoryData<WorkerRequest> Requests() => new()
    {
        new PageSizesRequest(),
        new RenderRequest(WorkPriority.Thumbnail, 7, 270, new RectD(1.5, 2.25, 300, 400), 256, 128, 1, true, true, 0x1234, 1 << 20),
        new TextRequest(WorkPriority.Background, 3, 90, false),
        new LinksRequest(WorkPriority.Normal, 0),
        new ResolveRequest(WorkPriority.Normal, new LinkDestination(2, 10.5, null)),
        new OutlineRequest(WorkPriority.Normal),
        new FormPageRequest(WorkPriority.Normal, 12),
        new AnnotationsRequest(WorkPriority.Visible, 1),
        new ReleasePagesRequest(),
        new ReleaseBufferRequest(99),
        new CancelRequest(),
    };

    [Theory]
    [MemberData(nameof(Requests))]
    public void A_request_arrives_unchanged(WorkerRequest request)
    {
        using var writer = request.Write(42);
        var frame = WireFrame.Read(new MemoryStream(writer.Finish().ToArray()), WireLimits.FromApp)!.Value;
        Assert.Equal((request.Kind, 42), (frame.Kind, frame.RequestId));
        Assert.Equal(request, WorkerRequest.Read(frame.Kind, frame.Payload));
    }

    [Fact]
    public void Passwords_arrive_and_leave_no_copy_in_the_writer()
    {
        var forms = new[] { new byte[] { 1, 2, 3 }, new byte[300] };
        forms[1].AsSpan().Fill(0xAB);
        var writer = new OpenRequest(5, 1000, forms).Write(1);
        var message = writer.Finish();
        var read = Assert.IsType<OpenRequest>(WorkerRequest.Read(WorkerMessage.Open, message[WireFrame.HeaderSize..]));
        Assert.Equal((5L, 1000L), (read.DocumentHandle, read.Length));
        Assert.Equal(forms, read.Passwords);
        Assert.True(read.IsSensitive);
        Assert.DoesNotContain("AB", read.ToString(), StringComparison.Ordinal);

        writer.Dispose();
        Assert.True(message.IndexOfAnyExcept((byte)0) < 0, "the buffer with the passwords was not overwritten");
    }

    [Fact]
    public void Form_values_and_fields_arrive_unchanged()
    {
        var widgets = new[] { Widget("a.b", FormFieldType.Text, 4), Widget("Größe €\uD83D", FormFieldType.ListBox, 4) with { Options = new[] { "x", "y" }, SelectedOptions = new[] { 1 } } };
        using var writer = new SetFormModelRequest(FormKind.AcroForm, widgets).Write(0);
        var read = Assert.IsType<SetFormModelRequest>(WorkerRequest.Read(WorkerMessage.SetFormModel, writer.Finish()[WireFrame.HeaderSize..]));
        Assert.Equal(widgets.Length, read.Widgets.Count);
        for (var i = 0; i < widgets.Length; i++)
        {
            AssertWidget(widgets[i], read.Widgets[i]);
        }

        var values = new[] { ("a", FormValue.OfText("Zeile 1\nZeile 2")), ("b", FormValue.OfChecked(3)), ("c", FormValue.OfSelection(new[] { 0, 2 })), ("d", FormValue.Empty) };
        using var second = new SetFormValuesRequest(values).Write(0);
        Assert.Equal(values, Assert.IsType<SetFormValuesRequest>(WorkerRequest.Read(WorkerMessage.SetFormValues, second.Finish()[WireFrame.HeaderSize..])).Values);
    }

    [Fact]
    public void An_opened_document_and_its_page_sizes_arrive_unchanged()
    {
        var document = new OpenedDocument(3, FormKind.AcroForm, 6, false);
        Assert.Equal((document, 0), WorkerResponse.ReadOpened(Payload(w => WorkerResponse.WriteOpened(w, document))));
        Assert.Equal((null, 4), WorkerResponse.ReadOpened(Payload(w => WorkerResponse.WriteNotOpened(w, 4))));
        var sizes = new[] { new SizeD(595.276, 841.89), new SizeD(1, 200_000), new SizeD(0.001, 5) };
        Assert.Equal(sizes, WorkerResponse.ReadPageSizes(Payload(w => WorkerResponse.WritePageSizes(w, sizes)), 3));
    }

    [Fact]
    public void Text_arrives_unchanged()
    {
        var text = SampleText();
        var read = WorkerResponse.ReadText(Payload(w => WorkerResponse.WriteText(w, text)), 9);
        Assert.Equal((text.Text, text.IsScanWithTextLayer, 9), (read.Text, read.IsScanWithTextLayer, read.PageIndex));
        Assert.Equal(text.Boxes, read.Boxes);
        Assert.Equal(text.Metrics, read.Metrics);
    }

    [Fact]
    public void What_a_damaged_file_gives_is_made_harmless_before_it_is_sent()
    {
        var text = new RawPageText(0, "abc", new[] { new CharBox(float.PositiveInfinity, 0, 1, 1), new CharBox(1, 2, 3, 4), new CharBox(0, 0, 1e30f, 1) },
            new[] { new CharMetrics(float.PositiveInfinity, float.NaN, false), new CharMetrics(90, 12, false), new CharMetrics(400, -3, true) }, false);
        var read = WorkerResponse.ReadText(Payload(w => WorkerResponse.WriteText(w, text)), 0);
        Assert.Equal(new[] { false, true, false }, read.Boxes.Select(b => b.HasBox));
        Assert.Equal(new CharMetrics(float.NaN, 0, false), read.Metrics[0]);
        Assert.Equal(new CharMetrics(float.NaN, 0, true), read.Metrics[2]);

        var link = new PageLink(PageLinkKind.Uri, new[] { new RectD(double.NaN, double.NegativeInfinity, 1e300, -5) }, new string('x', 20_000), null, PageLinkOrigin.Text);
        var readLink = Assert.Single(WorkerResponse.ReadLinks(Payload(w => WorkerResponse.WriteLinks(w, new[] { link })), 1));
        Assert.Equal(new RectD(0, 0, WireLimits.MaxCoordinate, 0), readLink.Rects[0]);
        Assert.Equal(WireLimits.MaxTargetLength, readLink.Target!.Length);
        Assert.False(readLink.CanOpen);
    }

    [Fact]
    public void Links_arrive_unchanged_and_never_lead_outside_the_document()
    {
        var links = SampleLinks();
        var read = WorkerResponse.ReadLinks(Payload(w => WorkerResponse.WriteLinks(w, links)), 5);
        Assert.Equal(links.Select(l => (l.Kind, l.Target, l.Destination, l.Origin)), read.Select(l => (l.Kind, l.Target, l.Destination, l.Origin)));
        Assert.Equal(links.Select(l => l.Rects), read.Select(l => l.Rects));

        // The file names page 5 of a document with four pages: the link is there, but it is never followed.
        var outside = WorkerResponse.ReadLinks(Payload(w => WorkerResponse.WriteLinks(w, links)), 4);
        Assert.Equal((PageLinkKind.Unsupported, null, false), (outside[1].Kind, outside[1].Destination, outside[1].CanOpen));
    }

    [Fact]
    public void Jumps_and_outlines_arrive_unchanged()
    {
        var jump = new LinkJump(3, 10, null);
        Assert.Equal(jump, WorkerResponse.ReadJump(Payload(w => WorkerResponse.WriteJump(w, jump)), 3, new SizeD(100, 100)));
        Assert.Null(WorkerResponse.ReadJump(Payload(w => WorkerResponse.WriteJump(w, null)), 3, new SizeD(100, 100)));

        var read = WorkerResponse.ReadOutline(Payload(w => WorkerResponse.WriteOutline(w, SampleOutline())), 8, 10);
        Assert.Equal((8, 3, true), (read.SourceId, read.Count, read.Truncated));
        Assert.Equal(new LinkDestination(1, 5, 6), read.Roots[0].Destination);
        Assert.Equal((1, "Kind"), (read.Roots[0].Children[0].Level, read.Roots[0].Children[0].Title));
    }

    [Fact]
    public void Annotations_arrive_unchanged_with_ids_of_the_app()
    {
        var annotations = SampleAnnotations();
        var (page, read) = WorkerResponse.ReadAnnotations(Payload(w => WorkerResponse.WriteAnnotations(w, 2, annotations)), 3);
        Assert.Equal(2, page);
        Assert.Equal(annotations.Length, read.Count);
        Assert.Equal(annotations.Select(a => (a.CommentContent, a.Author, a.Modified, a.FileIndex, a.IsReadOnly)), read.Select(a => (a.CommentContent, a.Author, a.Modified, a.FileIndex, a.IsReadOnly)));
        var (sent, thread) = (annotations[0].Thread, read[0].Thread);
        Assert.Equal((sent.Status, true), (thread.Status, thread.StatusEntries.SequenceEqual(sent.StatusEntries)));
        Assert.Equal(sent.Replies.Select(r => (r.Content, r.Author, r.Modified, r.FileIndex, r.IsReadOnly)), thread.Replies.Select(r => (r.Content, r.Author, r.Modified, r.FileIndex, r.IsReadOnly)));
        Assert.Equal((null, thread.Replies[0].Id), (thread.Replies[0].InReplyTo, thread.Replies[1].InReplyTo));
        Assert.Empty(thread.Replies.Select(r => r.Id).Intersect(sent.Replies.Select(r => r.Id)));
        var foreign = Assert.IsType<ForeignComment>(read[3]);
        Assert.Equal((true, true), (foreign.HasIcon, foreign.Quads.SequenceEqual(((ForeignComment)annotations[3]).Quads)));
        Assert.Empty(read.Select(a => a.Id).Intersect(annotations.Select(a => a.Id)));
        var (h, ink, box) = (Assert.IsType<HighlightAnnotation>(read[0]), Assert.IsType<InkAnnotation>(read[1]), Assert.IsType<TextBoxAnnotation>(read[2]));
        Assert.Equal(((HighlightAnnotation)annotations[0]).Quads, h.Quads);
        Assert.Equal(annotations[0].Color, h.Color);
        var expectedInk = (InkAnnotation)annotations[1];
        Assert.Equal((expectedInk.Width, expectedInk.Opacity, expectedInk.IsSmooth), (ink.Width, ink.Opacity, ink.IsSmooth));
        Assert.Equal(expectedInk.Strokes, ink.Strokes);
        Assert.Equal((TextBoxAnnotation)annotations[2] with { Id = box.Id, Styles = null }, box with { Styles = null });
        Assert.Equal(((TextBoxAnnotation)annotations[2]).Content, box.Content);
    }

    /// <summary>A worker cannot pass off a comment of another program as editable, nor send texts the app would not show.</summary>
    [Fact]
    public void Comments_of_a_worker_are_checked()
    {
        ForeignComment Comment(string text) => new(1, default, new[] { Quad.FromRect(new RectD(1, 1, 5, 5)) }, false) { Comment = text };
        List<Annotation> Read(Annotation a) => WorkerResponse.ReadAnnotations(Payload(w => WorkerResponse.WriteAnnotations(w, 0, new[] { a })), 1).Annotations;
        var read = Assert.Single(Read(Comment("a\0b\r\nc")));
        Assert.Equal(("ab\nc", true), (read.Comment, read.IsReadOnly));
        Assert.Throws<WireFormatException>(() => Read(Comment(new string('x', CommentText.MaxLength + 1))));
        Assert.Throws<WireFormatException>(() => Read(Comment("a") with { FileIndex = -2 }));
        Assert.Equal("Max Beispiel", Assert.Single(Read(Comment("a") with { Author = "Max\r\n Beispiel" })).Author);
    }

    // ---------------------------------------------------------------- manipulated messages

    private static ArchiveFinding[] SampleFindings() => new[] { new ArchiveFinding(ArchiveIssue.FontsEmbedded, 2, "Arial, Schräg"), new ArchiveFinding(ArchiveIssue.Attachments, 3) };

    [Fact]
    public void Archive_messages_arrive_as_sent()
    {
        Assert.Equal(SampleFindings(), ArchiveResponse.ReadFindings(Payload(w => ArchiveResponse.WriteFindings(w, SampleFindings()))));
        Assert.Empty(ArchiveResponse.ReadFindings(Payload(w => ArchiveResponse.WriteFindings(w, Array.Empty<ArchiveFinding>()))));
        Assert.Equal("ab", Assert.Single(ArchiveResponse.ReadFindings(Payload(w => w.Number(1).Small((byte)ArchiveIssue.FontDamaged).Number(1).Text("a\u202E\nb")))).Detail);
        Assert.Throws<WireFormatException>(() => ArchiveResponse.ReadFindings(Payload(w => ArchiveResponse.WriteFindings(w, new[] { new ArchiveFinding((ArchiveIssue)99, 1) }))));
        Assert.Throws<WireFormatException>(() => ArchiveResponse.ReadFindings(Payload(w => ArchiveResponse.WriteFindings(w, SampleFindings().Concat(SampleFindings()).ToList()))));

        var request = new ArchiveRequest(new AssembleRequest(new[] { new AssemblyPage(0, 3, 90, -1) }, 0, false), AsPictures: true);
        using var writer = request.Write(1);
        var read = Assert.IsType<ArchiveRequest>(WorkerRequest.Read(WorkerMessage.Archive, writer.Finish()[WireFrame.HeaderSize..]));
        Assert.True(read.AsPictures);
        Assert.Equal(request.Pages.Pages, read.Pages.Pages);
    }

    /// <summary>Every kind of answer with its reader, as a worker would send it for a document of five pages.</summary>
    private static List<(string Name, byte[] Payload, Reader Read)> Answers() => new()
    {
        ("hello", Payload(WorkerResponse.WriteHello), p => { WorkerResponse.ReadHello(p); return null; }),
        ("error", Payload(w => WorkerResponse.WriteError(w, WorkerError.Canceled)), p => WorkerResponse.ReadError(p)),
        ("opened", Payload(w => WorkerResponse.WriteOpened(w, new OpenedDocument(5, FormKind.None, -1, true))), p => WorkerResponse.ReadOpened(p)),
        ("page sizes", Payload(w => WorkerResponse.WritePageSizes(w, Enumerable.Repeat(new SizeD(595, 842), 5).ToArray())), p => WorkerResponse.ReadPageSizes(p, 5)),
        ("empty", Array.Empty<byte>(), p => { WorkerResponse.ReadEmpty(p); return null; }),
        ("progress", Payload(w => WorkerResponse.WriteProgress(w, 0.5)), p => WorkerResponse.ReadProgress(p)),
        ("prepared pages", Payload(w => w.Number(5)), p => { WorkerResponse.ReadPreparedPages(p, 5); return null; }),
        ("flag", Payload(w => w.Flag(true)), p => WorkerResponse.ReadFlag(p)),
        ("text", Payload(w => WorkerResponse.WriteText(w, SampleText())), p => WorkerResponse.ReadText(p, 9)),
        ("links", Payload(w => WorkerResponse.WriteLinks(w, SampleLinks())), p => WorkerResponse.ReadLinks(p, 5)),
        ("jump", Payload(w => WorkerResponse.WriteJump(w, new LinkJump(1, 5, 5))), p => WorkerResponse.ReadJump(p, 1, new SizeD(10, 10))),
        ("outline", Payload(w => WorkerResponse.WriteOutline(w, SampleOutline())), p => WorkerResponse.ReadOutline(p, 1, 5)),
        ("widgets", Payload(w => WorkerResponse.WriteWidgets(w, new[] { Widget("feld", FormFieldType.ComboBox, 4) with { Options = new[] { "a" } } })), p => WorkerResponse.ReadWidgets(p, 4)),
        ("annotations", Payload(w => WorkerResponse.WriteAnnotations(w, 2, SampleAnnotations())), p => WorkerResponse.ReadAnnotations(p, 5)),
        ("archive findings", Payload(w => ArchiveResponse.WriteFindings(w, SampleFindings())), p => ArchiveResponse.ReadFindings(p)),
    };

    [Fact]
    public void A_message_cut_off_anywhere_or_with_something_behind_it_is_refused()
    {
        foreach (var (name, payload, read) in Answers())
        {
            Assert.Null(Record.Exception(() => read(payload))); // the valid one
            for (var length = 0; length < payload.Length; length++)
            {
                var cut = payload[..length];
                Assert.True(Record.Exception(() => read(cut)) is WireFormatException, $"{name} cut to {length} bytes");
            }

            Assert.True(Record.Exception(() => read(payload.Append((byte)0).ToArray())) is WireFormatException, $"{name} with one more byte");
        }
    }

    [Fact]
    public void Changed_and_random_messages_never_cause_anything_but_a_refusal()
    {
        var random = new Random(20261221);
        foreach (var (name, payload, read) in Answers())
        {
            for (var round = 0; round < 4000; round++)
            {
                byte[] message;
                if (round % 4 == 0)
                {
                    message = new byte[random.Next(0, 200)];
                    random.NextBytes(message);
                }
                else
                {
                    message = (byte[])payload.Clone();
                    for (var i = random.Next(1, 5); i > 0 && message.Length > 0; i--)
                    {
                        // Also the values that break number handling: 0x7F and 0xFF give huge, negative and "not a number".
                        message[random.Next(message.Length)] = random.Next(3) switch { 0 => 0xFF, 1 => 0x7F, _ => (byte)random.Next(256) };
                    }
                }

                var before = GC.GetAllocatedBytesForCurrentThread();
                var error = Record.Exception(() => read(message));
                Assert.True(error is null or WireFormatException, $"{name}, round {round}: {error}");
                Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 1 << 20, $"{name}, round {round}: a small message allocated too much");
            }
        }
    }

    [Theory]
    [InlineData("count beyond the data")]
    [InlineData("negative count")]
    [InlineData("other page")]
    [InlineData("box upside down")]
    [InlineData("half a box")]
    [InlineData("infinite size")]
    [InlineData("angle")]
    public void Text_that_does_not_fit_is_refused(string what)
    {
        var payload = Payload(w =>
        {
            w.Number(what == "other page" ? 1 : 0).Flag(false);
            if (what is "count beyond the data" or "negative count")
            {
                w.Number(what == "negative count" ? -1 : int.MaxValue);
                return;
            }

            w.Text("a");
            var box = what switch { "box upside down" => new[] { 5f, 5, 1, 1 }, "half a box" => new[] { float.NaN, 1, 2, 3 }, _ => new[] { 1f, 1, 2, 2 } };
            foreach (var value in box)
            {
                BitConverter.TryWriteBytes(w.Grow(4), value);
            }

            BitConverter.TryWriteBytes(w.Grow(4), what == "angle" ? 360f : 0f);
            BitConverter.TryWriteBytes(w.Grow(4), what == "infinite size" ? float.PositiveInfinity : 10f);
            w.Flag(false);
        });
        Assert.Throws<WireFormatException>(() => WorkerResponse.ReadText(payload, 0));
    }

    [Fact]
    public void Page_sizes_must_be_complete_and_finite()
    {
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, 0, -1 })
        {
            Assert.Throws<WireFormatException>(() => WorkerResponse.ReadPageSizes(Payload(w => WorkerResponse.WritePageSizes(w, new[] { new SizeD(100, bad) })), 1));
        }

        var one = Payload(w => WorkerResponse.WritePageSizes(w, new[] { new SizeD(100, 100) }));
        Assert.Throws<WireFormatException>(() => WorkerResponse.ReadPageSizes(one, 2));
        Assert.Throws<WireFormatException>(() => WorkerResponse.ReadPageSizes(one, 0));
    }

    [Fact]
    public void Answers_about_another_page_or_outside_of_it_are_refused()
    {
        Assert.Throws<WireFormatException>(() => WorkerResponse.ReadWidgets(Payload(w => WorkerResponse.WriteWidgets(w, new[] { Widget("a", FormFieldType.Text, 1) })), 2));
        Assert.Throws<WireFormatException>(() => WorkerResponse.ReadAnnotations(Payload(w => WorkerResponse.WriteAnnotations(w, 5, SampleAnnotations())), 5));
        Assert.Throws<WireFormatException>(() => WorkerResponse.ReadJump(Payload(w => WorkerResponse.WriteJump(w, new LinkJump(0, 101, 5))), 0, new SizeD(100, 100)));
        Assert.Throws<WireFormatException>(() => WorkerResponse.ReadOutline(Payload(w => DeepOutline(w, OutlineBuilder.MaxDepth + 1)), 0, 1));
        Assert.Throws<WireFormatException>(() => WorkerResponse.ReadHello(Payload(w => w.Number(WireLimits.ProtocolVersion + 1))));
    }

    [Fact]
    public void A_text_box_with_lengths_beyond_int_is_refused()
    {
        var box = SampleAnnotations()[2];
        var payload = Payload(w => w.Number(0).Number(1).Small(3).Small(0).Small(0).Small(0).Rect(new RectD(0, 0, 10, 10)).Text("ab").Coordinate(12).Small(0).Small(0).Number(0)
            .Text("2147483647,12,0,000000;2147483647,12,0,000000"));
        Assert.NotNull(box);
        Assert.Throws<WireFormatException>(() => WorkerResponse.ReadAnnotations(payload, 1));
    }

    // ---------------------------------------------------------------- frames

    [Fact]
    public void A_frame_is_only_read_if_kind_and_length_are_allowed()
    {
        static WireFrame? Read(byte kind, int length, int data, Func<WorkerMessage, int> limits)
        {
            var bytes = new byte[WireFrame.HeaderSize + data];
            BitConverter.TryWriteBytes(bytes, length);
            bytes[4] = kind;
            return WireFrame.Read(new MemoryStream(bytes), limits);
        }

        Assert.Equal(3, Read((byte)WorkerMessage.Done, 3, 3, WireLimits.FromWorker)!.Value.Payload.Length);
        Assert.Throws<WireFormatException>(() => Read((byte)WorkerMessage.Done, -1, 0, WireLimits.FromWorker));
        Assert.Throws<WireFormatException>(() => Read((byte)WorkerMessage.Done, WireLimits.MaxPayload + 1, 0, WireLimits.FromWorker));
        Assert.Throws<WireFormatException>(() => Read((byte)WorkerMessage.Failed, 2, 2, WireLimits.FromWorker)); // an error is one byte
        Assert.Throws<WireFormatException>(() => Read((byte)WorkerMessage.Render, 0, 0, WireLimits.FromWorker)); // a request from the worker
        Assert.Throws<WireFormatException>(() => Read((byte)WorkerMessage.Done, 0, 0, WireLimits.FromApp)); // an answer from the app
        Assert.Throws<WireFormatException>(() => Read(200, 0, 0, WireLimits.FromWorker));
        Assert.Throws<WireFormatException>(() => Read((byte)WorkerMessage.Done, 10, 3, WireLimits.FromWorker)); // cut off
        foreach (var text in new[] { "Fatal error. System.AccessViolationException", "Stack overflow.", "Fatal" })
        {
            Assert.Equal(WorkerMessage.CrashText, WireFrame.Read(new MemoryStream(System.Text.Encoding.ASCII.GetBytes(text)), WireLimits.FromWorker)!.Value.Kind);
        }

        Assert.Throws<WireFormatException>(() => Read((byte)WorkerMessage.CrashText, 0, 0, WireLimits.FromWorker)); // not as a message
        Assert.Null(WireFrame.Read(Stream.Null, WireLimits.FromWorker)); // the clean end
        Assert.Throws<WireFormatException>(() => WireFrame.Read(new MemoryStream(new byte[4]), WireLimits.FromWorker));
    }

    [Fact]
    public void A_wrong_length_does_not_reserve_memory_for_data_that_never_comes()
    {
        var bytes = new byte[WireFrame.HeaderSize + 10];
        BitConverter.TryWriteBytes(bytes, WireLimits.MaxPayload);
        bytes[4] = (byte)WorkerMessage.Done;
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Throws<WireFormatException>(() => WireFrame.Read(new MemoryStream(bytes), WireLimits.FromWorker));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 4 << 20);
    }

    [Fact]
    public void A_large_message_arrives_complete()
    {
        var data = new byte[(5 << 20) + 17];
        new Random(1).NextBytes(data);
        using var writer = new WireWriter(WorkerMessage.Done, 7);
        data.CopyTo(writer.Grow(data.Length));
        Assert.Equal(data, WireFrame.Read(new MemoryStream(writer.Finish().ToArray()), WireLimits.FromWorker)!.Value.Payload);
    }

    [Fact]
    public void The_worker_refuses_a_bitmap_that_does_not_fit_into_its_buffer()
    {
        using var writer = new RenderRequest(WorkPriority.Visible, 0, 0, new RectD(0, 0, 1, 1), 1000, 1000, 0, false, false, 1, 3_999_999).Write(1);
        var message = writer.Finish()[WireFrame.HeaderSize..].ToArray();
        Assert.Throws<WireFormatException>(() => WorkerRequest.Read(WorkerMessage.Render, message));
    }

    // ---------------------------------------------------------------- samples

    private static RawPageText SampleText() => new(
        9, "Aß\uFFFD\n", new[] { new CharBox(1.5f, 2, 3, 4), new CharBox(3, 2, 3, 4), new CharBox(-5, -5, 0, 0), CharBox.None },
        new[] { new CharMetrics(0, 11.5f, false), new CharMetrics(359.5f, 0, false), CharMetrics.Unknown, CharMetrics.Generated }, true);

    private static PageLink[] SampleLinks() => new[]
    {
        new PageLink(PageLinkKind.Uri, new[] { new RectD(1, 2, 3, 4), new RectD(5, 6, 7, 8) }, "https://example.org/", null, PageLinkOrigin.Text),
        new PageLink(PageLinkKind.Internal, new[] { new RectD(1, 2, 3, 4) }, null, new LinkDestination(4, null, 700), PageLinkOrigin.Annotation),
        new PageLink(PageLinkKind.Unsupported, new[] { new RectD(1, 2, 3, 4) }, "GoTo", null, PageLinkOrigin.Annotation),
    };

    private static DocumentOutline SampleOutline() => new(0, new[]
    {
        new OutlineEntry("Kapitel", new LinkDestination(1, 5, 6), 0, new[] { new OutlineEntry("Kind", null, 1, Array.Empty<OutlineEntry>()) }),
        new OutlineEntry("(ohne Titel)", null, 0, Array.Empty<OutlineEntry>()),
    }, 3, true);

    private static void DeepOutline(WireWriter writer, int levels)
    {
        writer.Flag(false);
        for (var i = 0; i < levels; i++)
        {
            writer.Number(1).Text("x").Flag(false);
        }

        writer.Number(0);
    }

    private static CommentThread SampleThread()
    {
        var first = new CommentReply(AnnotationIds.Next(), CommentContent.Create("Antwort", new[] { new CommentRun(3, CommentStyle.Bold) }), "Max Beispiel", new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero)) { FileIndex = 8, IsReadOnly = true };
        var second = new CommentReply(AnnotationIds.Next(), CommentContent.Plain("darauf"), string.Empty, null) { InReplyTo = first.Id };
        return CommentThread.Create(new[] { first, second }, new CommentStatus(true, "Erika Beispiel", new DateTimeOffset(2026, 1, 4, 0, 0, 0, TimeSpan.Zero)), new[] { 9, 12 });
    }

    private static Annotation[] SampleAnnotations() => new Annotation[]
    {
        new HighlightAnnotation(AnnotationIds.Next(), new AnnotationColor(1, 2, 3), new[] { Quad.FromRect(new RectD(10, 20, 30, 5)) }) { CommentContent = CommentContent.Create("Prüfen: § 5\nZeile 2 😀", new[] { new CommentRun(6, CommentStyle.Bold), new CommentRun(3, CommentStyle.Italic) }), Author = "Erika Beispiel", Modified = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), FileIndex = 7, IsReadOnly = true, Thread = SampleThread() },
        new InkAnnotation(AnnotationIds.Next(), new AnnotationColor(4, 5, 6), 2.5, new IReadOnlyList<PointD>[] { new[] { new PointD(1, 2), new PointD(3, 4) }, Array.Empty<PointD>() }, 0.5, false),
        new TextBoxAnnotation(AnnotationIds.Next(), new AnnotationColor(7, 8, 9), new RectD(1, 1, 100, 40), "Notiz", 12, TextBoxFont.HelveticaBold, TextBoxAlignment.Right, 90)
            .WithContent(StyledText.Create("Notiz", new[] { new TextRun(2, new TextStyle(12, TextBoxFont.HelveticaBold, new AnnotationColor(7, 8, 9))), new TextRun(3, new TextStyle(18, TextBoxFont.Helvetica, new AnnotationColor(1, 1, 1))) }, default)),
        new ForeignComment(AnnotationIds.Next(), new AnnotationColor(1, 1, 1), new[] { Quad.FromRect(new RectD(1, 2, 3, 4)) }, true) { Comment = "Notiz", FileIndex = 0, IsReadOnly = true },
    };

    private static FormWidgetData Widget(string name, FormFieldType type, int page) => new(
        name, type, FormFieldAttributes.Required, page, new RectD(1, 2, 3, 4), 0, "Ja", "Wert", "Vorgabe", true, Array.Empty<string>(), Array.Empty<int>(), 9.5f, new AnnotationColor(1, 2, 3), 1, 20, true, 5);

    private static void AssertWidget(FormWidgetData expected, FormWidgetData actual)
    {
        Assert.Equal(expected.Options, actual.Options);
        Assert.Equal(expected.SelectedOptions, actual.SelectedOptions);
        Assert.Equal(expected with { Options = actual.Options, SelectedOptions = actual.SelectedOptions }, actual);
    }
}
