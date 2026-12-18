using System.Diagnostics;
using System.Text;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.Tests;

/// <summary>
/// Phase R3 (decision 119): the log file writer with real files in a temporary folder: format, filtering by policy,
/// cleaning, rotation within the limit, a locked file, two writers on one file, legacy files, never an exception.
/// </summary>
public sealed class LogFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "PdfViewerLogTests-" + Guid.NewGuid().ToString("N"));

    public LogFileTests() => Directory.CreateDirectory(_dir);

    /// <summary>
    /// Upper limit for the writer thread (below normal priority) and for the mutex of two writers. On a busy machine or CI
    /// runner the app's own limits (2 s for the mutex, then the batch is given up on purpose) are reached without a fault;
    /// a test that counts lines waits longer (decision 137). A passing test never waits that long.
    /// </summary>
    private static readonly TimeSpan Patient = TimeSpan.FromSeconds(60);

    private string LogPath => Path.Combine(_dir, "PdfViewer.log");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
            // a scanner may hold a file for a moment; the folder is in %TEMP%
        }
    }

    [Fact]
    public void WritesFormattedLinesInTheBackground()
    {
        using (var log = new LogFile(LogPath, LogPolicy.Debug, new ProtectedDocuments()))
        {
            log.Enqueue(LogLevel.Information, LogCategory.General, "erste Zeile ü");
            log.Enqueue(LogLevel.Warning, LogCategory.General, "zweite");
            log.Enqueue(LogLevel.Error, LogCategory.General, "dritte");
            Assert.True(log.Flush(Patient));
            Assert.Equal(3, log.Written);
        }

        var lines = File.ReadAllLines(LogPath, Encoding.UTF8);
        Assert.Equal(3, lines.Length);
        Assert.Matches(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3} INFO  \[\d+\] erste Zeile ü$", lines[0]);
        Assert.Contains(" WARN  [", lines[1], StringComparison.Ordinal);
        Assert.Contains(" ERROR [", lines[2], StringComparison.Ordinal);
        Assert.True(LogFile.IsCurrentFormat(LogPath));
    }

    [Fact]
    public void ReleasePolicyFiltersAndCleans()
    {
        var registry = new ProtectedDocuments();
        registry.Register(@"C:\Users\Max\Privat\Kontoauszug.pdf");
        using (var log = new LogFile(LogPath, LogPolicy.Release, registry))
        {
            log.Enqueue(LogLevel.Information, LogCategory.General, "info bleibt draußen");
            log.Enqueue(LogLevel.Warning, LogCategory.SearchTerm, "search: \"Suchwort\"");
            log.Enqueue(LogLevel.Error, LogCategory.PageText, "Seitentext");
            log.Enqueue(LogLevel.Warning, LogCategory.InputTrace, "input");
            log.Enqueue(LogLevel.Warning, LogCategory.Document, @"load C:\Users\Max\Dokumente\Angebot 7.pdf failed");
            log.Enqueue(LogLevel.Warning, LogCategory.Document, @"open C:\Users\Max\Privat\Kontoauszug.pdf: Kontoauszug.pdf");
            log.Enqueue(LogLevel.Error, LogCategory.Exception, "save failed", new IOException(@"Access to the path 'C:\Users\Max\Dokumente\x.pdf' is denied."));
            Assert.True(log.Flush(Patient));
        }

        var text = File.ReadAllText(LogPath, Encoding.UTF8);
        Assert.DoesNotContain("info bleibt", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Suchwort", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Seitentext", text, StringComparison.Ordinal);
        Assert.DoesNotContain("input", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Users", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Kontoauszug", text, StringComparison.Ordinal);
        Assert.Contains("load Angebot 7.pdf failed", text, StringComparison.Ordinal);
        Assert.Contains("open protected document #1: protected document #1", text, StringComparison.Ordinal);
        Assert.Contains("save failed: System.IO.IOException: Access to the path 'x.pdf' is denied.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ExceptionIsFormattedOnTheWriterThreadWithoutDirectories()
    {
        Exception thrown;
        try
        {
            throw new InvalidOperationException(@"Datei D:\Kunden\Meier\Plan.pdf ist kaputt");
        }
        catch (InvalidOperationException ex)
        {
            thrown = ex;
        }

        using (var log = new LogFile(LogPath, LogPolicy.Release, new ProtectedDocuments()))
        {
            log.Enqueue(LogLevel.Error, LogCategory.Exception, "extract failed", thrown);
            Assert.True(log.Flush(Patient));
        }

        var text = File.ReadAllText(LogPath, Encoding.UTF8);
        Assert.Contains("extract failed: System.InvalidOperationException: Datei Plan.pdf ist kaputt", text, StringComparison.Ordinal);
        Assert.Contains(nameof(ExceptionIsFormattedOnTheWriterThreadWithoutDirectories), text, StringComparison.Ordinal); // stack frame kept
        Assert.DoesNotContain(@":\", text, StringComparison.Ordinal);
    }

    [Fact]
    public void RotationKeepsEveryFileWithinTheLimitAndAtMostThreeFiles()
    {
        var options = new LogFileOptions { MaxFileBytes = 4096, MaxEntryChars = 200 };
        using (var log = new LogFile(LogPath, LogPolicy.Debug, new ProtectedDocuments(), options))
        {
            for (var i = 0; i < 2000; i++)
            {
                log.Enqueue(LogLevel.Information, LogCategory.General, $"Eintrag {i:D5} " + new string('x', i % 150));
            }

            log.Enqueue(LogLevel.Information, LogCategory.General, new string('y', 10_000)); // cut to MaxEntryChars
            Assert.True(log.Flush(Patient));
            Assert.True(log.Rotations > 10);
            Assert.Equal(0, log.Failed);
        }

        var files = Directory.GetFiles(_dir);
        Assert.Equal(3, files.Length);
        Assert.All(files, f => Assert.True(new FileInfo(f).Length <= options.MaxFileBytes, $"{Path.GetFileName(f)}: {new FileInfo(f).Length} bytes"));
        Assert.All(LogRotation.AllFiles(LogPath), f => Assert.True(File.Exists(f)));

        // The newest entries are in the current file, older ones in the archives, in order.
        var current = File.ReadAllText(LogPath);
        Assert.Contains(new string('y', 100) + LogSanitizer.TruncatedMarker, current, StringComparison.Ordinal);
        Assert.Contains("Eintrag 01999", File.ReadAllText(LogPath) + File.ReadAllText(LogRotation.ArchivePath(LogPath, 1)), StringComparison.Ordinal);
        Assert.DoesNotContain("Eintrag 00000 ", string.Concat(files.Select(File.ReadAllText)), StringComparison.Ordinal);
    }

    [Fact]
    public void ExistingFileOverTheLimitRotatesBeforeTheFirstEntry()
    {
        File.WriteAllText(LogPath, "2026-01-01 00:00:00.000 INFO  [1] " + new string('a', 5000) + Environment.NewLine);
        using (var log = new LogFile(LogPath, LogPolicy.Debug, new ProtectedDocuments(), new LogFileOptions { MaxFileBytes = 4096, MaxEntryChars = 200 }))
        {
            log.Enqueue(LogLevel.Warning, LogCategory.General, "neu");
            Assert.True(log.Flush(Patient));
        }

        Assert.Contains("neu", File.ReadAllText(LogPath), StringComparison.Ordinal);
        Assert.True(new FileInfo(LogPath).Length < 200);
        Assert.True(File.Exists(LogRotation.ArchivePath(LogPath, 1)));
    }

    [Fact]
    public void LockedFileLosesEntriesWithoutExceptionAndRecovers()
    {
        using var log = new LogFile(LogPath, LogPolicy.Debug, new ProtectedDocuments());
        using (new FileStream(LogPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < 1000; i++)
            {
                log.Enqueue(LogLevel.Warning, LogCategory.General, "gesperrt " + i);
            }

            Assert.True(watch.ElapsedMilliseconds < 500, $"enqueueing took {watch.ElapsedMilliseconds} ms"); // never waits for the file
            Assert.True(log.Flush(Patient));
            Assert.Equal(1000, log.Failed);
            Assert.Equal(0, log.Written);
        }

        log.Enqueue(LogLevel.Warning, LogCategory.General, "wieder frei");
        Assert.True(log.Flush(Patient));
        Assert.Equal(1, log.Written);
        Assert.Contains("wieder frei", File.ReadAllText(LogPath), StringComparison.Ordinal);
    }

    [Fact]
    public void FileReadByAnotherProgramStillGetsWrittenAndRotated()
    {
        var options = new LogFileOptions { MaxFileBytes = 2048, MaxEntryChars = 100 };
        using var log = new LogFile(LogPath, LogPolicy.Debug, new ProtectedDocuments(), options);
        log.Enqueue(LogLevel.Warning, LogCategory.General, "start");
        Assert.True(log.Flush(Patient));

        // An editor or "tail" that keeps the file open for reading and shares it.
        using (var reader = new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            for (var i = 0; i < 200; i++)
            {
                log.Enqueue(LogLevel.Warning, LogCategory.General, "Zeile " + i);
            }

            Assert.True(log.Flush(Patient));
        }

        Assert.Equal(0, log.Failed);
        Assert.True(log.Rotations > 0);
    }

    [Fact]
    public void TwoWritersOnOneFileNeverMixLinesOrExceedTheLimit()
    {
        // Two LogFile instances on one path behave like two processes: the named mutex serializes them.
        var options = new LogFileOptions { MaxFileBytes = 64 * 1024, MaxEntryChars = 200, LockTimeout = Patient };
        using (var a = new LogFile(LogPath, LogPolicy.Debug, new ProtectedDocuments(), options))
        using (var b = new LogFile(LogPath, LogPolicy.Debug, new ProtectedDocuments(), options))
        {
            Parallel.Invoke(
                () => Write(a, "A"),
                () => Write(b, "B"));
            Assert.True(a.Flush(Patient));
            Assert.True(b.Flush(Patient));
            Assert.Equal(0, a.Failed + b.Failed);
        }

        var files = Directory.GetFiles(_dir);
        Assert.InRange(files.Length, 1, 3);
        Assert.All(files, f => Assert.True(new FileInfo(f).Length <= options.MaxFileBytes));
        var lines = files.SelectMany(File.ReadAllLines).ToList();
        Assert.All(lines, l => Assert.Matches(@"^\d{4}-\d{2}-\d{2} [\d:.]{12} WARN  \[\d+\] [AB] \d{4} \.+$", l));

        static void Write(LogFile log, string name)
        {
            for (var i = 0; i < 1500; i++)
            {
                log.Enqueue(LogLevel.Warning, LogCategory.General, $"{name} {i:D4} " + new string('.', 1 + (i % 60)));
            }
        }
    }

    [Fact]
    public void TwoWritersWithoutRotationKeepEveryLine()
    {
        using (var a = new LogFile(LogPath, LogPolicy.Debug, new ProtectedDocuments(), new LogFileOptions { LockTimeout = Patient }))
        using (var b = new LogFile(LogPath, LogPolicy.Debug, new ProtectedDocuments(), new LogFileOptions { LockTimeout = Patient }))
        {
            Parallel.Invoke(
                () => Enumerable.Range(0, 1000).ToList().ForEach(i => a.Enqueue(LogLevel.Warning, LogCategory.General, "A " + i)),
                () => Enumerable.Range(0, 1000).ToList().ForEach(i => b.Enqueue(LogLevel.Warning, LogCategory.General, "B " + i)));
            Assert.True(a.Flush(Patient));
            Assert.True(b.Flush(Patient));
        }

        var lines = File.ReadAllLines(LogPath);
        Assert.Equal(2000, lines.Length);
        Assert.Equal(1000, lines.Count(l => l.Contains("] A ", StringComparison.Ordinal)));
        Assert.Equal(1000, lines.Count(l => l.Contains("] B ", StringComparison.Ordinal)));
    }

    [Fact]
    public void FullQueueDropsInsteadOfWaiting()
    {
        using var log = new LogFile(LogPath, LogPolicy.Debug, new ProtectedDocuments(), new LogFileOptions { QueueCapacity = 10 });
        using (new FileStream(LogPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            for (var i = 0; i < 100_000; i++)
            {
                log.Enqueue(LogLevel.Warning, LogCategory.General, "x");
            }

            Assert.True(log.Dropped > 0);
        }
    }

    [Fact]
    public void NeverThrowsAfterDispose()
    {
        var log = new LogFile(LogPath, LogPolicy.Debug, new ProtectedDocuments());
        log.Enqueue(LogLevel.Warning, LogCategory.General, "vorher");
        log.Dispose();
        log.Dispose();

        log.Enqueue(LogLevel.Warning, LogCategory.General, "nachher");
        log.Flush(TimeSpan.FromMilliseconds(100));
        Assert.Equal(1, log.Written);
        Assert.Equal(1, log.Dropped);
        Assert.Contains("vorher", File.ReadAllText(LogPath), StringComparison.Ordinal);
    }

    [Fact]
    public void UnwritableFolderIsNoException()
    {
        var blocker = Path.Combine(_dir, "datei-statt-ordner");
        File.WriteAllText(blocker, "x");
        using var log = new LogFile(Path.Combine(blocker, "PdfViewer.log"), LogPolicy.Debug, new ProtectedDocuments());
        log.Enqueue(LogLevel.Error, LogCategory.General, "geht nicht");
        Assert.True(log.Flush(Patient));
        Assert.Equal(1, log.Failed);
    }

    [Fact]
    public void LegacyFilesAreRemovedOnce()
    {
        File.WriteAllText(LogPath, "PdfViewer.exe Information: 0 : search: \"geheim\" 3 hits\r\n    DateTime=2026-01-01T00:00:00Z\r\n");
        var side = Path.Combine(_dir, Guid.NewGuid().ToString("D") + "PdfViewer.log");
        File.WriteAllText(side, "PdfViewer.exe Warning: 0 : load C:\\x\\y.pdf failed");
        var other = Path.Combine(_dir, "AnderesPdfViewer.log");
        File.WriteAllText(other, "fremd");

        Assert.Equal(2, LogFile.RemoveLegacyFiles(LogPath));
        Assert.False(File.Exists(LogPath));
        Assert.False(File.Exists(side));
        Assert.True(File.Exists(other));

        // A log of this version stays.
        using (var log = new LogFile(LogPath, LogPolicy.Debug, new ProtectedDocuments(), new LogFileOptions { RemoveLegacyFiles = true }))
        {
            log.Enqueue(LogLevel.Warning, LogCategory.General, "aktuell");
            Assert.True(log.Flush(Patient));
        }

        Assert.Equal(0, LogFile.RemoveLegacyFiles(LogPath));
        Assert.Contains("aktuell", File.ReadAllText(LogPath), StringComparison.Ordinal);
    }

    [Fact]
    public void LegacyLogIsRemovedByTheWriterBeforeItWrites()
    {
        File.WriteAllText(LogPath, "testhost.exe Information: 0 : text debug page 1: Seitentext\r\n");
        using (var log = new LogFile(LogPath, LogPolicy.Release, new ProtectedDocuments(), new LogFileOptions { RemoveLegacyFiles = true }))
        {
            log.Enqueue(LogLevel.Warning, LogCategory.General, "neu");
            Assert.True(log.Flush(Patient));
        }

        var text = File.ReadAllText(LogPath);
        Assert.DoesNotContain("Seitentext", text, StringComparison.Ordinal);
        Assert.Contains("neu", text, StringComparison.Ordinal);
    }

    [Fact]
    public void DebugAndReleaseWriteSeparateFiles()
    {
        Assert.Equal(Path.Combine(Path.GetTempPath(), "PdfViewer.log"), LogFile.DefaultPathFor(LogPolicy.Release));
        Assert.Equal(Path.Combine(Path.GetTempPath(), "PdfViewer.debug.log"), LogFile.DefaultPathFor(LogPolicy.Debug));
        Assert.Equal(Path.Combine(Path.GetTempPath(), "PdfViewer.debug.1.log"), LogRotation.ArchivePath(LogFile.DefaultPathFor(LogPolicy.Debug), 1));
    }

    [Fact]
    public void ReleaseStartDeletesFilesWithDebugLinesAndKeepsItsOwn()
    {
        // As found on a developer machine: a debug build appended to the release log (decision 124).
        File.WriteAllLines(LogPath, new[]
        {
            "2026-12-10 20:07:18.580 WARN  [1] start: options on the command line ignored",
            "2026-12-10 20:10:01.883 INFO  [2] search: \"examens\" 9 hits on 189 pages",
            "2026-12-10 20:08:03.266 INFO  [2] text debug page 1: 74 Zeichen",
            "     0   004F  O   426.24    58.56   439.92    79.92     0.0          0 Body           0      0     0",
        });
        var clean = LogRotation.ArchivePath(LogPath, 1);
        File.WriteAllLines(clean, new[]
        {
            "2026-12-09 10:00:00.000 WARN  [3] load Angebot 7.pdf failed: System.IO.IOException: Access to the path 'Angebot 7.pdf' is denied.",
            "   at PdfViewer.App.Documents.SourceLoader.Load(IReadOnlyList`1 paths) in SourceLoader.cs:line 28",
            "2026-12-09 10:00:01.000 ERROR [3] unhandled exception: protected document #1 failed",
        });
        var withPath = LogRotation.ArchivePath(LogPath, 2);
        File.WriteAllLines(withPath, new[] { @"2026-12-08 10:00:00.000 WARN  [4] load C:\Users\Max\Geheim\Akte.pdf failed" });

        using (var log = new LogFile(LogPath, LogPolicy.Release, new ProtectedDocuments(), new LogFileOptions { RemoveLegacyFiles = true }))
        {
            log.Enqueue(LogLevel.Warning, LogCategory.General, "neu");
            Assert.True(log.Flush(Patient));
        }

        var current = File.ReadAllText(LogPath);
        Assert.DoesNotContain("examens", current, StringComparison.Ordinal);
        Assert.DoesNotContain("text debug", current, StringComparison.Ordinal);
        Assert.Contains("neu", current, StringComparison.Ordinal);
        Assert.True(File.Exists(clean)); // only lines the release build writes itself
        Assert.False(File.Exists(withPath)); // a full path: not the release build's
    }

    [Fact]
    public void DebugStartKeepsItsDetailedLog()
    {
        File.WriteAllLines(LogPath, new[] { @"2026-12-10 20:10:01.883 INFO  [2] load C:\Users\Max\a.pdf, search: ""examens""" });

        Assert.Equal(0, LogFile.RemoveForeignFiles(LogPath, LogPolicy.Debug));
        Assert.True(File.Exists(LogPath));
        Assert.Equal(1, LogFile.RemoveForeignFiles(LogPath, LogPolicy.Release));
        Assert.False(File.Exists(LogPath));
    }

    [Theory]
    [InlineData("2026-12-10 20:07:18.580 WARN  [1] text", true, LogLevel.Warning)]
    [InlineData("2026-12-10 20:07:18.580 ERROR [1] text", true, LogLevel.Error)]
    [InlineData("2026-12-10 20:07:18.580 INFO  [1] text", true, LogLevel.Information)]
    [InlineData("   at X.Y() in Z.cs:line 4", false, LogLevel.Information)]
    [InlineData("2026-12-10 20:07:18.580 DEBUG [1] text", false, LogLevel.Information)]
    [InlineData("PdfViewer.exe Information: 0 : text", false, LogLevel.Information)]
    [InlineData("", false, LogLevel.Information)]
    public void ReadsTheLevelOfALine(string line, bool ok, LogLevel level)
    {
        Assert.Equal(ok, LogFile.TryReadLevel(line, out var read));
        Assert.Equal(level, read);
    }

    [Theory]
    [InlineData("2026-12-10 20:07:18.580 WARN  [1] load a.pdf failed", true)]
    [InlineData("2026-12-10 20:07:18.580 INFO  [1] perf: open a.pdf", false)]
    [InlineData(@"2026-12-10 20:07:18.580 ERROR [1] save C:\Users\Max\a.pdf failed", false)]
    [InlineData("   at PdfViewer.App.MainWindow.Save() in MainWindow.Saving.cs:line 124", true)]
    [InlineData(@"   at PdfViewer.App.MainWindow.Save() in C:\src\MainWindow.Saving.cs:line 124", false)]
    [InlineData("     7   0049  I   457.68    75.84   469.53   102.48     0.0          0 Body           0     11     1", true)]
    [InlineData("", true)]
    public void ReleaseRecognizesLinesItCouldHaveWritten(string line, bool expected)
    {
        Assert.Equal(expected, LogPolicy.Release.CouldHaveWritten(line));
        Assert.True(LogPolicy.Debug.CouldHaveWritten(line));
    }

    [Fact]
    public void FormatLineIsInvariant()
    {
        var line = LogFile.FormatLine(new DateTime(2026, 12, 3, 9, 5, 7, 42), LogLevel.Warning, 4711, "text");
        Assert.Equal("2026-12-03 09:05:07.042 WARN  [4711] text", line);
    }
}
