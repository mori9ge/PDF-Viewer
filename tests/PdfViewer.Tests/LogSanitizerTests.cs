using System.IO;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.Tests;

/// <summary>Phase R2 (decision 119): log rules as pure logic: categories, paths, stack traces, protected documents, rotation.</summary>
public sealed class LogSanitizerTests
{
    private static readonly KeyValuePair<string, string>[] NoProtected = Array.Empty<KeyValuePair<string, string>>();

    // ---------------------------------------------------------------- categories and policies

    [Theory]
    [InlineData(LogCategory.General, true)]
    [InlineData(LogCategory.Document, true)]
    [InlineData(LogCategory.Exception, true)]
    [InlineData(LogCategory.SearchTerm, false)]
    [InlineData(LogCategory.PageText, false)]
    [InlineData(LogCategory.InputTrace, false)]
    public void ReleaseSafeCategories(LogCategory category, bool safe) => Assert.Equal(safe, LogSanitizer.IsReleaseSafe(category));

    [Fact]
    public void EveryCategoryHasADecision()
    {
        foreach (var category in Enum.GetValues<LogCategory>())
        {
            // No exception, and only the three content-free or cleanable categories pass.
            var safe = LogSanitizer.IsReleaseSafe(category);
            Assert.Equal(category is LogCategory.General or LogCategory.Document or LogCategory.Exception, safe);
        }
    }

    [Fact]
    public void ReleasePolicyWritesOnlyWarningsAndErrorsOfSafeCategories()
    {
        var p = LogPolicy.Release;
        foreach (var category in Enum.GetValues<LogCategory>())
        {
            Assert.False(p.Allows(LogLevel.Information, category));
            Assert.Equal(LogSanitizer.IsReleaseSafe(category), p.Allows(LogLevel.Warning, category));
            Assert.Equal(LogSanitizer.IsReleaseSafe(category), p.Allows(LogLevel.Error, category));
        }
    }

    [Fact]
    public void DebugPolicyWritesEverything()
    {
        foreach (var category in Enum.GetValues<LogCategory>())
        {
            foreach (var level in Enum.GetValues<LogLevel>())
            {
                Assert.True(LogPolicy.Debug.Allows(level, category));
            }
        }
    }

    [Fact]
    public void ReleasePolicyRemovesDirectoriesDebugKeepsThem()
    {
        const string message = @"load C:\Users\Max Muster\Documents\Vertrag 2026.pdf failed";

        Assert.Equal("load Vertrag 2026.pdf failed", LogPolicy.Release.Prepare(message, NoProtected));
        Assert.Equal(message, LogPolicy.Debug.Prepare(message, NoProtected));
    }

    [Fact]
    public void BothPoliciesReplaceProtectedDocuments()
    {
        var registry = new ProtectedDocuments();
        var label = registry.Register(@"C:\Users\Max\Geheim\Gehalt 2026.pdf");
        const string message = @"perf: open Gehalt 2026.pdf; save C:\Users\Max\Geheim\Gehalt 2026.pdf failed; tab ""Gehalt 2026""";

        foreach (var policy in new[] { LogPolicy.Release, LogPolicy.Debug })
        {
            var text = policy.Prepare(message, registry.Snapshot());
            Assert.DoesNotContain("Gehalt", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Geheim", text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(label, text);
        }
    }

    [Fact]
    public void PrepareCutsLongEntries()
    {
        var text = LogPolicy.Release.Prepare(new string('x', 100_000), NoProtected);

        Assert.Equal(LogRotation.MaxEntryChars, text.Length);
        Assert.EndsWith(LogSanitizer.TruncatedMarker, text);
    }

    // ---------------------------------------------------------------- file names

    [Theory]
    [InlineData(@"C:\Users\Max\Documents\Vertrag.pdf", "Vertrag.pdf")]
    [InlineData(@"C:\Users\Max Muster\Eigene Dateien\Angebot (final) v2.pdf", "Angebot (final) v2.pdf")]
    [InlineData(@"\\server\freigabe\Team Ordner\Bericht.pdf", "Bericht.pdf")]
    [InlineData(@"\\?\C:\sehr\langer\Pfad\datei.pdf", "datei.pdf")]
    [InlineData("C:/Users/Max/a.pdf", "a.pdf")]
    [InlineData(@"C:\Users\Max\Ünïcödé €‰ 名前.pdf", "Ünïcödé €‰ 名前.pdf")]
    [InlineData(@"C:\Users\O'Brien\#1 & 50%.pdf", "#1 & 50%.pdf")]
    [InlineData("datei.pdf", "datei.pdf")]
    [InlineData(@"C:datei.pdf", "datei.pdf")]
    [InlineData(@"C:\Ordner\", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void FileName(string? path, string expected) => Assert.Equal(expected, LogSanitizer.FileName(path));

    [Fact]
    public void FileNameNeverThrowsOnInvalidCharacters() =>
        Assert.Equal("b|<>\0.pdf", LogSanitizer.FileName("a:\\x\\b|<>\0.pdf"));

    // ---------------------------------------------------------------- directories in free text

    [Theory]
    [InlineData(@"C:\Users\Max\Documents\Vertrag.pdf", "Vertrag.pdf")]
    [InlineData(@"load C:\Users\Max\a.pdf failed", "load a.pdf failed")]
    [InlineData(@"Could not find file 'C:\Users\Max Muster\Neuer Ordner\Datei mit Leerzeichen.pdf'.", "Could not find file 'Datei mit Leerzeichen.pdf'.")]
    [InlineData(@"Access to the path ""D:\Daten\Kunde (A&B)\x.pdf"" is denied.", @"Access to the path ""x.pdf"" is denied.")]
    [InlineData(@"\\server\freigabe\Team Ordner\Bericht.pdf", "Bericht.pdf")]
    [InlineData(@"open \\fs01.firma.local\Abteilung$\Q3\Plan.pdf now", "open Plan.pdf now")]
    [InlineData(@"\\?\C:\sehr\langer\Pfad\datei.pdf", "datei.pdf")]
    [InlineData(@"\\?\UNC\server\share\x\datei.pdf", "datei.pdf")]
    [InlineData("file:///C:/Users/Max/a%20b.pdf", "file:///a%20b.pdf")]
    [InlineData("C:/Users/Max/a.pdf", "a.pdf")]
    [InlineData(@"temp folder C:\Users\Max\AppData\Local\Temp\PdfViewer\Work\print-1a2b not deleted", "temp folder print-1a2b not deleted")]
    [InlineData(@"C:\datei.pdf", "datei.pdf")]
    [InlineData(@"printer \\printsrv\HP LaserJet 4", "printer HP LaserJet 4")]
    [InlineData(@"C:\Users\Max\Ünïcödé\名前 €.pdf", "名前 €.pdf")]
    [InlineData(@"C:\Users\O'Brien\Akte #1\50% & mehr.pdf", "50% & mehr.pdf")]
    public void RemovesDirectories(string text, string expected) => Assert.Equal(expected, LogSanitizer.RemoveDirectories(text));

    [Fact]
    public void SeveralPathsInOneText()
    {
        var text = @"copy C:\Users\Max\a.pdf to D:\Backup\Max\b.pdf, then \\srv\share\Team\c.pdf and E:/x/y/d.pdf";

        Assert.Equal("copy a.pdf to b.pdf, then c.pdf and d.pdf", LogSanitizer.RemoveDirectories(text));
    }

    [Fact]
    public void PathFollowedDirectlyByUncPath()
    {
        Assert.Equal("a.pdf b.pdf", LogSanitizer.RemoveDirectories(@"C:\Users\Max\a.pdf \\srv\share\b.pdf"));
    }

    [Fact]
    public void StackTraceKeepsFramesWithoutDirectories()
    {
        var trace = string.Join(Environment.NewLine,
            "System.IO.FileNotFoundException: Could not find file 'C:\\Users\\Max\\Geheim\\Akte.pdf'.",
            "File name: 'C:\\Users\\Max\\Geheim\\Akte.pdf'",
            "   at System.IO.FileStream.ValidateFileHandle(SafeFileHandle fileHandle, String path)",
            "   at PdfViewer.App.Documents.SourceLoader.Load(IReadOnlyList`1 paths) in C:\\Users\\Dev\\source\\repos\\PDF-Viewer\\src\\PdfViewer.App\\Documents\\SourceLoader.cs:line 28",
            "   bei PdfViewer.App.MainWindow.Save() in D:\\build agent\\work 1\\src\\MainWindow.Saving.cs:Zeile 124");

        var clean = LogSanitizer.RemoveDirectories(trace);

        Assert.DoesNotContain(@":\", clean, StringComparison.Ordinal);
        Assert.DoesNotContain("Users", clean, StringComparison.Ordinal);
        Assert.DoesNotContain("Geheim", clean, StringComparison.Ordinal);
        Assert.DoesNotContain("build agent", clean, StringComparison.Ordinal);
        Assert.Contains("Could not find file 'Akte.pdf'.", clean, StringComparison.Ordinal);
        Assert.Contains("SourceLoader.Load(IReadOnlyList`1 paths) in SourceLoader.cs:line 28", clean, StringComparison.Ordinal);
        Assert.Contains("in MainWindow.Saving.cs:Zeile 124", clean, StringComparison.Ordinal);
        Assert.Equal(trace.Split(Environment.NewLine).Length, clean.Split(Environment.NewLine).Length);
    }

    [Fact]
    public void RealExceptionTextWithAPath()
    {
        var path = Path.Combine(Path.GetTempPath(), "PdfViewer Log Test " + Guid.NewGuid().ToString("N"), "gibt es nicht.pdf");
        var ex = Assert.ThrowsAny<IOException>(() => File.ReadAllBytes(path));

        var clean = LogSanitizer.RemoveDirectories(ex.ToString());

        Assert.DoesNotContain(Path.GetDirectoryName(path)!, clean, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Path.GetTempPath(), clean, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.UserName + "\\", clean, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("search: 12 hits on 500 pages, first hit after 40 ms")]
    [InlineData("tile 3/0/0@1.25 failed: Ungültiger Wert: 4")]
    [InlineData("links: opened https://example.org/…")]
    [InlineData("time 12:30:45, ratio 3:4")]
    [InlineData(@"regex \d+ and a\b")]
    [InlineData("")]
    public void LeavesTextWithoutPathsAlone(string text) => Assert.Equal(text, LogSanitizer.RemoveDirectories(text));

    [Fact]
    public void NullTextIsEmpty()
    {
        Assert.Equal(string.Empty, LogSanitizer.RemoveDirectories(null));
        Assert.Equal(string.Empty, LogSanitizer.Redact(null, NoProtected));
        Assert.Equal(string.Empty, LogSanitizer.Truncate(null, 100));
    }

    // ---------------------------------------------------------------- protected documents

    [Fact]
    public void RedactReplacesPathNameAndStem()
    {
        var registry = new ProtectedDocuments();
        var label = registry.Register(@"C:\Daten\Gehaltsliste.pdf");

        var text = LogSanitizer.Redact(@"C:\Daten\Gehaltsliste.pdf | c:/daten/gehaltsliste.pdf | GEHALTSLISTE.PDF | window ""Gehaltsliste – PDF-Viewer""", registry.Snapshot());

        Assert.Equal($"{label} | {label} | {label} | window \"{label} – PDF-Viewer\"", text);
    }

    [Fact]
    public void RedactKeepsShortStems()
    {
        var registry = new ProtectedDocuments();
        var label = registry.Register(@"C:\x\abc.pdf");

        // "abc" alone is too short to replace safely (it occurs in ordinary words); the file name is replaced.
        Assert.Equal($"abcdef {label}", LogSanitizer.Redact("abcdef abc.pdf", registry.Snapshot()));
    }

    [Fact]
    public void ProtectedLabelsAreStableAndNumbered()
    {
        var registry = new ProtectedDocuments();

        var first = registry.Register(@"C:\a\eins.pdf");
        var second = registry.Register(@"C:\a\zwei.pdf");

        Assert.Equal("protected document #1", first);
        Assert.Equal("protected document #2", second);
        Assert.Equal(first, registry.Register(@"c:\A\EINS.pdf"));
        Assert.Equal(first, registry.Register(@"C:\a\x\..\eins.pdf"));
        Assert.True(registry.Contains(@"C:\A\eins.PDF"));
        Assert.False(registry.Contains(@"C:\a\drei.pdf"));
        Assert.Equal(string.Empty, registry.Register(" "));
        Assert.Equal(2, registry.Count);
    }

    // ---------------------------------------------------------------- truncation

    [Fact]
    public void TruncateKeepsShortTextAndCutsLongText()
    {
        Assert.Equal("kurz", LogSanitizer.Truncate("kurz", 100));
        var cut = LogSanitizer.Truncate(new string('a', 200), 50);
        Assert.Equal(50, cut.Length);
        Assert.EndsWith(LogSanitizer.TruncatedMarker, cut);
    }

    [Fact]
    public void TruncateNeverSplitsASurrogatePair()
    {
        var text = new string('a', 35) + "😀😀😀😀😀😀😀😀😀😀";
        var max = 36 + LogSanitizer.TruncatedMarker.Length; // would cut between the halves of the first emoji

        var cut = LogSanitizer.Truncate(text, max);

        Assert.False(char.IsHighSurrogate(cut[^(LogSanitizer.TruncatedMarker.Length + 1)]));
        Assert.True(cut.Length <= max);
    }

    // ---------------------------------------------------------------- rotation

    [Theory]
    [InlineData(0, 10, 100, false)] // empty file never rotates
    [InlineData(0, 500, 100, false)] // not even for an entry larger than the limit (cut before)
    [InlineData(50, 50, 100, false)] // exactly at the limit
    [InlineData(50, 51, 100, true)] // one byte over
    [InlineData(100, 0, 100, false)]
    [InlineData(101, 0, 100, true)]
    [InlineData(LogRotation.MaxFileBytes - 10, 10, LogRotation.MaxFileBytes, false)]
    [InlineData(LogRotation.MaxFileBytes - 10, 11, LogRotation.MaxFileBytes, true)]
    public void RotationBoundary(long current, long append, long max, bool rotate) =>
        Assert.Equal(rotate, LogRotation.ShouldRotate(current, append, max));

    [Fact]
    public void RotationRejectsInvalidSizes()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LogRotation.ShouldRotate(0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => LogRotation.ShouldRotate(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => LogRotation.ShouldRotate(0, -1));
    }

    [Fact]
    public void RotationConstants()
    {
        Assert.Equal(1024 * 1024, LogRotation.MaxFileBytes);
        Assert.Equal(2, LogRotation.MaxArchives);
        Assert.True(LogRotation.MaxEntryChars * 3L < LogRotation.MaxFileBytes / 4); // one entry (UTF-8) is a small part of a file
    }

    [Fact]
    public void ArchiveNames()
    {
        var log = Path.Combine(@"C:\Temp", "PdfViewer.log");

        Assert.Equal(Path.Combine(@"C:\Temp", "PdfViewer.1.log"), LogRotation.ArchivePath(log, 1));
        Assert.Equal(Path.Combine(@"C:\Temp", "PdfViewer.2.log"), LogRotation.ArchivePath(log, 2));
        Assert.Equal(new[] { log, LogRotation.ArchivePath(log, 1), LogRotation.ArchivePath(log, 2) }, LogRotation.AllFiles(log));
        Assert.Throws<ArgumentOutOfRangeException>(() => LogRotation.ArchivePath(log, 0));
    }

    [Fact]
    public void RotationPlanKeepsAtMostTwoArchives()
    {
        var log = Path.Combine(@"C:\Temp", "PdfViewer.log");
        var one = LogRotation.ArchivePath(log, 1);
        var two = LogRotation.ArchivePath(log, 2);

        Assert.Equal(new[] { new LogFileStep(two, null), new LogFileStep(one, two), new LogFileStep(log, one) }, LogRotation.Plan(log));
        Assert.Equal(new[] { new LogFileStep(one, null), new LogFileStep(log, one) }, LogRotation.Plan(log, 1));
        Assert.Equal(new[] { new LogFileStep(log, null) }, LogRotation.Plan(log, 0));
    }

    [Fact]
    public void RotationPlanSimulatedNeverLeavesMoreThanThreeFiles()
    {
        var log = Path.Combine(@"C:\Temp", "PdfViewer.log");
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var round = 0; round < 10; round++)
        {
            files.Add(log); // the current file was written
            foreach (var step in LogRotation.Plan(log))
            {
                if (files.Remove(step.From) && step.To is not null)
                {
                    files.Add(step.To);
                }
            }

            Assert.True(files.Count <= LogRotation.MaxArchives);
            Assert.DoesNotContain(log, files);
        }

        Assert.Equal(new[] { LogRotation.ArchivePath(log, 1), LogRotation.ArchivePath(log, 2) }, files.Order(StringComparer.OrdinalIgnoreCase));
    }

    // ---------------------------------------------------------------- unhandled exceptions (decision 134)

    [Fact]
    public void Summarize_gives_type_and_message_on_one_line()
    {
        var text = LogSanitizer.Summarize(new IOException("Zeile 1\r\nZeile 2\nZeile 3"));

        Assert.Equal("System.IO.IOException: Zeile 1 Zeile 2 Zeile 3", text);
    }

    [Fact]
    public void Summarize_follows_inner_exceptions_three_levels_deep()
    {
        var chain = new InvalidOperationException("a", new IOException("b", new FormatException("c", new ArgumentException("d"))));

        Assert.Equal("System.InvalidOperationException: a ---> System.IO.IOException: b ---> System.FormatException: c ---> System.ArgumentException …", LogSanitizer.Summarize(chain));
    }

    [Fact]
    public void Summarize_lists_at_most_three_exceptions_of_an_aggregate()
    {
        // Flatten puts the exceptions of a nested aggregate last.
        var aggregate = new AggregateException(new IOException("1"), new AggregateException(new IOException("2")), new IOException("3"), new IOException("4"));

        Assert.Equal("System.AggregateException [System.IO.IOException: 1; System.IO.IOException: 3; System.IO.IOException: 4; +1 more]", LogSanitizer.Summarize(aggregate));
        Assert.Equal(string.Empty, LogSanitizer.Summarize(null));
    }

    [Fact]
    public void Release_writes_unhandled_exceptions_without_directories_and_stack_trace()
    {
        Assert.False(LogPolicy.Release.FullUnhandledExceptions);
        Assert.True(LogPolicy.Debug.FullUnhandledExceptions);

        var line = LogPolicy.Release.Prepare("unhandled exception: " + LogSanitizer.Summarize(new FileNotFoundException(@"Could not find file 'C:\Users\Max\Privat\brief.pdf'.")), NoProtected);

        Assert.Equal("unhandled exception: System.IO.FileNotFoundException: Could not find file 'brief.pdf'.", line);
    }
}
