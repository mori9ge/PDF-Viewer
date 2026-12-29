using System.Diagnostics;
using System.Text;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Forms;
using PdfViewer.Core.IO;
using PdfViewer.Core.Limits;
using PdfViewer.Core.Sandbox;
using PdfViewer.Core.Security;

namespace PdfViewer.Tests;

/// <summary>
/// Writing through a worker (decisions 171, 172): the messages of an assembly, what the app accepts as a file, and the encryption of
/// a file that a worker taken over by a malicious document may have made up.
/// </summary>
public sealed class SandboxAssemblyTests
{
    private static byte[] Body(WorkerRequest request)
    {
        using var writer = request.Write(3);
        return writer.Finish()[WireFrame.HeaderSize..].ToArray();
    }

    private static AddSourceRequest Source(IReadOnlyList<FormWidgetData>? widgets) => new(
        77, 1234, new[] { new byte[] { 9, 8, 7 } }, FormKind.AcroForm, widgets, new[] { ("a", FormValue.OfText("Größe")), ("b", FormValue.OfSelection(new[] { 1 })) });

    private static readonly FormWidgetData Widget = new(
        "a", FormFieldType.Text, FormFieldAttributes.Required, 4, new RectD(1, 2, 3, 4), 0, "Ja", "Wert", "Vorgabe", true, Array.Empty<string>(), Array.Empty<int>(), 9.5f, new AnnotationColor(1, 2, 3), 1, 20, true, 5);

    private static readonly AssembleRequest Assembly = new(new[] { new AssemblyPage(0, 5, 270, -1), new AssemblyPage(1, 0, 0, 2) }, 1, true);

    private static readonly AddAnnotationsRequest Annotations = new(new[]
    {
        new AnnotationEdit(AnnotationEditKind.Update, 4, new HighlightAnnotation(1, new AnnotationColor(1, 2, 3), new[] { Quad.FromRect(new RectD(10, 20, 30, 5)) }) { Comment = "Prüfen: § 5\nzweite Zeile", FileIndex = 4 }, NewComment: true),
        new AnnotationEdit(AnnotationEditKind.Remove, 0, null),
        new AnnotationEdit(AnnotationEditKind.UpdateReply, 3, null) { Reply = new CommentReply(5, CommentContent.Plain("Prüfen, Antwort"), "Max", null) { FileIndex = 3 }, NewStatus = true },
        new AnnotationEdit(AnnotationEditKind.Add, -1, new TextBoxAnnotation(2, new AnnotationColor(7, 8, 9), new RectD(1, 1, 100, 40), "Notiz", 12)),
    });

    [Fact]
    public void A_source_arrives_unchanged_and_its_password_leaves_no_copy()
    {
        var writer = Source(new[] { Widget }).Write(0);
        var message = writer.Finish();
        var read = Assert.IsType<AddSourceRequest>(WorkerRequest.Read(WorkerMessage.AddSource, message[WireFrame.HeaderSize..]));
        Assert.Equal((77L, 1234L, FormKind.AcroForm), (read.DocumentHandle, read.Length, read.FormKind));
        Assert.Equal(new byte[] { 9, 8, 7 }, Assert.Single(read.Passwords));
        Assert.Equal("a", Assert.Single(read.Widgets!).Name);
        Assert.Equal(Source(null).Values, read.Values);
        Assert.Equal("AddSource", read.ToString());
        writer.Dispose();
        Assert.True(message.IndexOfAnyExcept((byte)0) < 0, "the buffer with the password was not overwritten");

        Assert.Null(Assert.IsType<AddSourceRequest>(WorkerRequest.Read(WorkerMessage.AddSource, Body(Source(null)))).Widgets);
    }

    [Fact]
    public void Pages_and_annotations_arrive_unchanged()
    {
        var read = Assert.IsType<AssembleRequest>(WorkerRequest.Read(WorkerMessage.Assemble, Body(Assembly)));
        Assert.Equal((Assembly.BaseSource, Assembly.FlattenForms), (read.BaseSource, read.FlattenForms));
        Assert.Equal(Assembly.Pages, read.Pages);
        var items = Assert.IsType<AddAnnotationsRequest>(WorkerRequest.Read(WorkerMessage.AddAnnotations, Body(Annotations))).Items;
        Assert.Equal(Annotations.Items.Select(e => e with { Annotation = null, Reply = e.Reply is { } r ? r with { Id = 0 } : null }), items.Select(e => e with { Annotation = null, Reply = e.Reply is { } r ? r with { Id = 0 } : null }));
        Assert.Equal(((HighlightAnnotation)Annotations.Items[0].Annotation!).Quads, ((HighlightAnnotation)items[0].Annotation!).Quads);
        Assert.Equal("Prüfen: § 5\nzweite Zeile", items[0].Annotation!.Comment);
        Assert.Equal(Annotations.Items[3].Annotation! with { Id = 0 }, items[3].Annotation! with { Id = 0 });
        Assert.DoesNotContain("Prüfen", $"{Annotations} {Annotations.Items[0]}", StringComparison.Ordinal);
    }

    [Fact]
    public void Broken_messages_are_refused_and_nothing_else_happens()
    {
        var random = new Random(20261225);
        foreach (var request in new WorkerRequest[] { Source(new[] { Widget }), Assembly, Annotations })
        {
            var body = Body(request);
            for (var length = 0; length < body.Length; length++)
            {
                Assert.Throws<WireFormatException>(() => WorkerRequest.Read(request.Kind, body.AsSpan(0, length)));
            }

            for (var round = 0; round < 4000; round++)
            {
                var changed = (byte[])body.Clone();
                changed[random.Next(changed.Length)] = (byte)random.Next(256);
                changed[random.Next(changed.Length)] = 0xFF;
                Assert.True(Record.Exception(() => WorkerRequest.Read(request.Kind, changed)) is null or WireFormatException);
            }
        }

        Assert.Throws<WireFormatException>(() => WorkerRequest.Read(WorkerMessage.Assemble, Body(new AssembleRequest(Array.Empty<AssemblyPage>(), -1, false))));
        Assert.Throws<WireFormatException>(() => WorkerRequest.Read(WorkerMessage.Assemble, Body(new AssembleRequest(new[] { new AssemblyPage(0, 0, 45, -1) }, -1, false))));
    }

    [Fact]
    public void Only_a_worker_sends_parts_of_a_file_and_only_small_ones()
    {
        Assert.Equal(WireLimits.MaxOutputChunk, WireLimits.FromWorker(WorkerMessage.Output));
        Assert.Equal((-1, -1), (WireLimits.FromApp(WorkerMessage.Output), WireLimits.FromApp(WorkerMessage.Progress)));
        Assert.Equal((-1, -1), (WireLimits.FromWorker(WorkerMessage.Assemble), WireLimits.FromWorker(WorkerMessage.AddSource)));
        Assert.True(WireLimits.FromApp(WorkerMessage.Assemble) > 0 && WireLimits.FromApp(WorkerMessage.AddAnnotations) > 0);
        Assert.Equal(-1, WireLimits.FromApp((WorkerMessage)17));
    }

    // ---------------------------------------------------------------- the file that comes back

    [Fact]
    public void A_file_in_any_parts_is_accepted_if_it_begins_and_ends_like_a_PDF()
    {
        var file = Encoding.ASCII.GetBytes("%PDF-1.7\n" + new string('x', 100) + "\nstartxref\n1\n%%EOF\r\n");
        foreach (var size in new[] { 1, 3, 40, file.Length })
        {
            var guard = new OutputGuard(file.Length);
            foreach (var part in file.Chunk(size))
            {
                guard.Add(part);
            }

            guard.Finish();
            Assert.Equal(file.Length, guard.Length);
        }
    }

    [Fact]
    public void Too_much_something_else_or_half_a_file_is_refused()
    {
        Assert.Throws<WireFormatException>(() => new OutputGuard(100).Add("MZ"u8));
        Assert.Throws<WireFormatException>(() => new OutputGuard(100).Add(ReadOnlySpan<byte>.Empty));
        Assert.Throws<WireFormatException>(() => new OutputGuard(4).Add("%PDF-"u8));
        Assert.Throws<WireFormatException>(new OutputGuard(100).Finish);
        var guard = new OutputGuard(20);
        guard.Add("%PDF-1.7 abc"u8);
        Assert.Throws<WireFormatException>(guard.Finish);
        Assert.Throws<WireFormatException>(() => guard.Add(new byte[9]));
    }

    [Fact]
    public void The_limits_grow_with_the_sources_and_never_overflow()
    {
        Assert.True(OutputGuard.LimitFor(1000) >= 512L << 20);
        Assert.True(OutputGuard.LimitFor(ResourceLimits.MaxFileBytes) >= 2 * ResourceLimits.MaxFileBytes);
        Assert.Equal(2 * ResourceLimits.MaxFileBytes, OutputGuard.LimitFor(long.MaxValue));

        const long GiB = 1L << 30;
        Assert.Equal(4 * GiB, WorkerMemory.LimitForWriting(16 * GiB, 1 << 20) / GiB * GiB);
        Assert.Equal(10 * GiB, WorkerMemory.LimitForWriting(16 * GiB, 3 * GiB));
        Assert.Equal(8 * GiB, WorkerMemory.LimitForWriting(8 * GiB, long.MaxValue)); // never more than there is
        Assert.Equal(GiB, WorkerMemory.LimitForWriting(0, 0));
    }

    [Fact]
    public void Progress_keeps_a_writing_worker_alive()
    {
        var dog = new WorkerWatchdog();
        dog.OnSent(1, WorkerMessage.Assemble, TimeSpan.Zero);
        for (var t = 1; t <= 299; t++)
        {
            Assert.False(dog.IsExpired(TimeSpan.FromSeconds(t)));
        }

        dog.OnProgress(TimeSpan.FromSeconds(299));
        for (var t = 300; t <= 598; t++)
        {
            Assert.False(dog.IsExpired(TimeSpan.FromSeconds(t)));
        }

        Assert.True(dog.IsExpired(TimeSpan.FromSeconds(600)));
    }

    [Fact]
    public void Every_failure_to_write_says_that_nothing_is_lost_and_it_can_be_repeated()
    {
        foreach (var failure in Enum.GetValues<WorkerFailure>())
        {
            Assert.EndsWith("bleiben erhalten, Sie können es erneut versuchen.", WorkerFailureText.WriteFailed(failure), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_file_that_fails_the_check_never_replaces_the_target()
    {
        var folder = Directory.CreateTempSubdirectory("PdfViewer-check-").FullName;
        try
        {
            var target = Path.Combine(folder, "a.pdf");
            File.WriteAllText(target, "alt");
            string? seen = null;
            Assert.Throws<InvalidOperationException>(() => AtomicFileWriter.Write(target, (s, _) => s.Write("neu"u8), path =>
            {
                seen = File.ReadAllText(path);
                throw new InvalidOperationException();
            }, CancellationToken.None));
            Assert.Equal(("neu", "alt"), (seen, File.ReadAllText(target)));
            Assert.Single(Directory.GetFiles(folder));

            AtomicFileWriter.Write(target, (s, _) => s.Write("neu"u8), path => Assert.Equal("neu", File.ReadAllText(path)), CancellationToken.None);
            Assert.Equal("neu", File.ReadAllText(target));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // ---------------------------------------------------------------- encrypting what a worker sent

    /// <summary>Objects 1..n one after another, with a classic table (what PDFium writes).</summary>
    private static byte[] Pdf(params string[] objects)
    {
        var sb = new StringBuilder("%PDF-1.7\n");
        var table = new StringBuilder($"xref\n0 {objects.Length + 1}\n0000000000 65535 f\r\n");
        for (var i = 0; i < objects.Length; i++)
        {
            table.Append(System.Globalization.CultureInfo.InvariantCulture, $"{sb.Length:D10} 00000 n\r\n");
            sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        return Encoding.Latin1.GetBytes($"{sb}{table}trailer\n<</Size {objects.Length + 1}/Root 1 0 R>>\nstartxref\n{sb.Length}\n%%EOF\n");
    }

    /// <summary>One key for all files: deriving it is slow on purpose.</summary>
    private static readonly Aes256Encryption Encryption = Aes256Encryption.Create("a");

    private static Exception? Encrypt(byte[] file) => Record.Exception(() => PdfEncryptor.Encrypt(file, new MemoryStream(), Encryption));

    [Fact]
    public void A_made_up_file_is_encrypted_or_refused_but_never_causes_another_error()
    {
        var file = Pdf("<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Kids[3 0 R]/Count 1>>", "<</Type/Page/Contents 4 0 R/A(text\\051)/B<4142>>>", "<</Length 5>>\nstream\nhallo\nendstream", "<</Length 1 0 R/X[1 2 [3 0 R]]>>");
        Assert.Null(Encrypt(file));
        var random = new Random(20261225);
        for (var round = 0; round < 20_000; round++)
        {
            var changed = (byte[])file.Clone();
            for (var i = random.Next(1, 4); i > 0; i--)
            {
                changed[random.Next(changed.Length)] = random.Next(3) switch { 0 => (byte)'9', 1 => (byte)"()<>[]/ R%-"[random.Next(11)], _ => (byte)random.Next(256) };
            }

            var error = Encrypt(round % 10 == 0 ? changed[..random.Next(changed.Length)] : changed);
            Assert.True(error is null or PdfSyntaxException, $"round {round}: {error}");
        }
    }

    [Fact]
    public void A_small_file_cannot_make_the_app_use_much_memory()
    {
        // Every object holds a stream that runs over all following ones up to the shared end.
        const int Count = 2000;
        var (sb, offsets) = (new StringBuilder("%PDF-1.7\n1 0 obj\n<</Type/Catalog>>\nendobj\n"), new List<int> { 9 });
        var end = 45 + (Count * 48);
        for (var i = 2; i < Count; i++)
        {
            offsets.Add(sb.Length);
            var head = $"{i} 0 obj\n<</Length ";
            var length = end - (sb.Length + head.Length + 8 + 10);
            sb.Append(head).Append(System.Globalization.CultureInfo.InvariantCulture, $"{length:D8}").Append(">>\nstream\n");
        }

        sb.Append('x', end - sb.Length).Append("\nendstream\nendobj\n");
        var nested = $"{sb}xref\n0 {Count}\n0000000000 65535 f\r\n{string.Concat(offsets.Select(o => $"{o:D10} 00000 n\r\n"))}trailer\n<</Root 1 0 R>>\nstartxref\n{sb.Length}\n%%EOF\n";
        var far = Encoding.ASCII.GetString(Pdf("<</Type/Catalog>>")).Replace("xref\n0 2\n0000000000 65535 f\r\n", "xref\n2147483640 1\n", StringComparison.Ordinal);
        var overflow = Encoding.ASCII.GetString(Pdf("<</Type/Catalog/A 99999999999 0 R>>"));
        var deep = Encoding.ASCII.GetString(Pdf("<</Type/Catalog/A " + new string('[', 100_000) + ">>"));
        foreach (var (hostile, reason) in new[] { (nested, "ineinander"), (far, "Querverweistabelle"), (overflow, "Verweis"), (deep, "verschachtelt") })
        {
            var (before, sw) = (GC.GetAllocatedBytesForCurrentThread(), Stopwatch.StartNew());
            Assert.Contains(reason, Assert.IsType<PdfSyntaxException>(Encrypt(Encoding.ASCII.GetBytes(hostile))).Message, StringComparison.Ordinal);
            Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 16L << 20);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20));
        }
    }
}
