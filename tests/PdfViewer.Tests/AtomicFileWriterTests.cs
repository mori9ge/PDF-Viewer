using System.Text;
using PdfViewer.Core.IO;

namespace PdfViewer.Tests;

public sealed class AtomicFileWriterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "PdfViewerAtomic-" + Guid.NewGuid().ToString("N"));

    public AtomicFileWriterTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        foreach (var f in Directory.EnumerateFiles(_dir))
        {
            File.SetAttributes(f, FileAttributes.Normal);
        }

        Directory.Delete(_dir, recursive: true);
    }

    private static void WriteText(Stream s, string text) => s.Write(Encoding.UTF8.GetBytes(text));

    [Fact]
    public void Retries_while_another_process_holds_the_target_for_a_moment()
    {
        var target = Path.Combine(_dir, "settings.json");
        File.WriteAllText(target, "alt");
        var holder = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read); // like a virus scanner
        // A thread of its own: a busy thread pool would release the file only after the writer's last retry (about 1.5 s).
        var release = new Thread(() =>
        {
            Thread.Sleep(150);
            holder.Dispose();
        });
        release.Start();

        AtomicFileWriter.Write(target, (s, _) => WriteText(s, "neu"));

        release.Join();
        Assert.Equal("neu", File.ReadAllText(target));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public void Concurrent_writers_never_damage_the_file_and_one_of_them_wins()
    {
        var target = Path.Combine(_dir, "settings.json");
        File.WriteAllText(target, "start");
        var contents = Enumerable.Range(0, 8).Select(i => new string((char)('a' + i), 4096)).ToArray();

        Parallel.ForEach(contents, text =>
        {
            try
            {
                AtomicFileWriter.Write(target, (s, _) => WriteText(s, text));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A writer may lose against the others after its retries, rarely with "access denied" while Windows still removes
                // the replaced file (decision 137); it never damages the file.
            }
        });

        Assert.Contains(File.ReadAllText(target), contents);
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public void Replaces_an_existing_file_and_leaves_no_temp_file()
    {
        var target = Path.Combine(_dir, "doc.pdf");
        File.WriteAllText(target, "alt");

        AtomicFileWriter.Write(target, (s, _) => WriteText(s, "neu"));

        Assert.Equal("neu", File.ReadAllText(target));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public void Creates_a_new_file()
    {
        var target = Path.Combine(_dir, "neu.pdf");

        AtomicFileWriter.Write(target, (s, _) => WriteText(s, "inhalt"));

        Assert.Equal("inhalt", File.ReadAllText(target));
    }

    [Fact]
    public void Failure_while_writing_leaves_the_original_unchanged()
    {
        var target = Path.Combine(_dir, "doc.pdf");
        File.WriteAllText(target, "original");

        Assert.Throws<IOException>(() => AtomicFileWriter.Write(target, (s, _) =>
        {
            WriteText(s, "halb geschrie");
            throw new IOException("Datenträger voll");
        }));

        Assert.Equal("original", File.ReadAllText(target));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public void Cancellation_leaves_the_original_unchanged()
    {
        var target = Path.Combine(_dir, "doc.pdf");
        File.WriteAllText(target, "original");
        using var cts = new CancellationTokenSource();

        Assert.ThrowsAny<OperationCanceledException>(() => AtomicFileWriter.Write(target, (s, ct) =>
        {
            WriteText(s, "teil");
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
        }, cts.Token));

        Assert.Equal("original", File.ReadAllText(target));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public void Read_only_target_fails_without_damage()
    {
        var target = Path.Combine(_dir, "schreibgeschuetzt.pdf");
        File.WriteAllText(target, "original");
        File.SetAttributes(target, FileAttributes.ReadOnly);

        Assert.ThrowsAny<Exception>(() => AtomicFileWriter.Write(target, (s, _) => WriteText(s, "neu")));

        Assert.Equal("original", File.ReadAllText(target));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public void Leftovers_of_crashed_saves_are_cleaned_up()
    {
        var target = Path.Combine(_dir, "doc.pdf");
        var stale = target + AtomicFileWriter.TempMarker + "abcd1234.tmp";
        File.WriteAllText(stale, "rest");
        File.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddDays(-2));
        var fresh = target + AtomicFileWriter.TempMarker + "ffff0000.tmp";
        File.WriteAllText(fresh, "läuft vielleicht noch");

        Assert.Equal(1, AtomicFileWriter.CleanUpLeftovers(target, TimeSpan.FromHours(1)));
        Assert.False(File.Exists(stale));
        Assert.True(File.Exists(fresh));
    }
}
