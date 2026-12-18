using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PdfViewer.Core.Diagnostics;

/// <summary>Limits and timeouts of a <see cref="LogFile"/> (defaults from <see cref="LogRotation"/>; tests use small ones).</summary>
public sealed class LogFileOptions
{
    public long MaxFileBytes { get; init; } = LogRotation.MaxFileBytes;

    public int MaxArchives { get; init; } = LogRotation.MaxArchives;

    public int MaxEntryChars { get; init; } = LogRotation.MaxEntryChars;

    /// <summary>Entries waiting to be written; further entries are dropped (counted in <see cref="LogFile.Dropped"/>).</summary>
    public int QueueCapacity { get; init; } = 10_000;

    /// <summary>How long the writer waits for another process that writes the same log.</summary>
    public TimeSpan LockTimeout { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Before the first entry: delete logs of versions before decision 119 next to the file
    /// (<see cref="LogFile.RemoveLegacyFiles"/>) and every file of this log with lines the policy would not write, such as
    /// debug lines in the release log (<see cref="LogFile.RemoveForeignFiles"/>, decision 124).
    /// </summary>
    public bool RemoveLegacyFiles { get; init; }
}

/// <summary>
/// The log file (decisions 119, 120). <see cref="Enqueue"/> only filters by the policy and puts the entry in a queue (no I/O,
/// no lock, never throws), so logging never blocks the UI thread; a background thread cleans the entries
/// (<see cref="LogPolicy.Prepare"/>), and appends them. Before an entry would make the file larger than the limit, the
/// file rotates (<see cref="LogRotation"/>). Several processes (a second start that hands its files over, or
/// <c>PDFVIEWER_MULTI_INSTANCE</c>) share one file: the file is opened only while a batch is written (shared for
/// reading, writing and deleting), and a named mutex per log path serializes appending and rotating across processes.
/// A file that cannot be opened, moved or written (locked by another program, disk full, no rights) loses the batch,
/// counted in <see cref="Failed"/>; nothing is thrown.
/// </summary>
public sealed class LogFile : IDisposable
{
    private readonly ConcurrentQueue<Entry> _queue = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly ProtectedDocuments _protected;
    private readonly LogFileOptions _options;
    private readonly Thread _thread;
    private readonly Mutex? _mutex;
    private int _queued;
    private long _enqueued;
    private long _processed;
    private long _written;
    private long _dropped;
    private long _failed;
    private long _rotations;
    private volatile bool _stopping;

    public LogFile(string path, LogPolicy policy, ProtectedDocuments? protectedDocuments = null, LogFileOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(policy);
        Path = System.IO.Path.GetFullPath(path);
        Policy = policy;
        _protected = protectedDocuments ?? ProtectedDocuments.Shared;
        _options = options ?? new LogFileOptions();
        ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxEntryChars, 64);
        ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxFileBytes, (_options.MaxEntryChars * 3L) + 256);
        try
        {
            _mutex = new Mutex(false, MutexName(Path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException or ArgumentException)
        {
            _mutex = null; // still one writer thread per process; other processes may then interleave
        }

        _thread = new Thread(Run) { IsBackground = true, Name = "PdfViewer log", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    /// <summary>
    /// The log of a build in %TEMP% (decision 124): <c>PdfViewer.log</c> for release, <c>PdfViewer.debug.log</c> for
    /// debug (<see cref="LogPolicy.FileName"/>).
    /// </summary>
    public static string DefaultPathFor(LogPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return System.IO.Path.Combine(System.IO.Path.GetTempPath(), policy.FileName);
    }

    public string Path { get; }

    public LogPolicy Policy { get; }

    /// <summary>Entries appended to the file.</summary>
    public long Written => Interlocked.Read(ref _written);

    /// <summary>Entries dropped because the queue was full or the log was closed.</summary>
    public long Dropped => Interlocked.Read(ref _dropped);

    /// <summary>Entries lost because the file could not be written (locked, no rights, disk full).</summary>
    public long Failed => Interlocked.Read(ref _failed);

    /// <summary>Rotations done by this instance.</summary>
    public long Rotations => Interlocked.Read(ref _rotations);

    /// <summary>
    /// Queues an entry if the policy allows it. Returns at once: no I/O, no lock, never throws (also not after
    /// <see cref="Dispose"/>).
    /// </summary>
    public void Enqueue(LogLevel level, LogCategory category, string? message, Exception? exception = null)
    {
        if (!Policy.Allows(level, category))
        {
            return;
        }

        if (_stopping)
        {
            Interlocked.Increment(ref _dropped);
            return;
        }

        if (Interlocked.Increment(ref _queued) > _options.QueueCapacity)
        {
            Interlocked.Decrement(ref _queued);
            Interlocked.Increment(ref _dropped);
            return;
        }

        Interlocked.Increment(ref _enqueued);
        _queue.Enqueue(new Entry(DateTime.Now, level, message ?? string.Empty, exception));
        try
        {
            _wake.Set();
        }
        catch (ObjectDisposedException)
        {
            // disposed meanwhile: the entry stays unwritten
        }
    }

    /// <summary>Waits until every entry queued so far is written (or lost); false after <paramref name="timeout"/>.</summary>
    public bool Flush(TimeSpan timeout)
    {
        var target = Interlocked.Read(ref _enqueued);
        var watch = Stopwatch.StartNew();
        while (Interlocked.Read(ref _processed) < target)
        {
            if (watch.Elapsed >= timeout || !_thread.IsAlive)
            {
                return false;
            }

            try
            {
                _wake.Set();
            }
            catch (ObjectDisposedException)
            {
                return false;
            }

            Thread.Sleep(5);
        }

        return true;
    }

    /// <summary>Writes what is queued (waiting at most one second) and stops the writer.</summary>
    public void Dispose()
    {
        if (_stopping)
        {
            return;
        }

        Flush(TimeSpan.FromSeconds(1));
        _stopping = true;
        _wake.Set();
        _thread.Join(TimeSpan.FromSeconds(2));
        _wake.Dispose();
        _mutex?.Dispose();
    }

    /// <summary>
    /// Deletes what earlier versions left next to <paramref name="path"/>: the log itself when it is not in the current
    /// format (it may contain search terms, page text and full paths) and the side files <c>&lt;GUID&gt;PdfViewer.log</c>
    /// that the trace listener created when the file was busy. Files in use are skipped. Returns the number deleted.
    /// </summary>
    public static int RemoveLegacyFiles(string path)
    {
        var deleted = 0;
        try
        {
            var directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path));
            var name = System.IO.Path.GetFileName(path);
            if (directory is null || !Directory.Exists(directory))
            {
                return 0;
            }

            foreach (var file in Directory.EnumerateFiles(directory, "*" + name))
            {
                var fileName = System.IO.Path.GetFileName(file);
                var isSideFile = fileName.Length == 36 + name.Length && Guid.TryParseExact(fileName.AsSpan(0, 36), "D", out _);
                if ((isSideFile || (string.Equals(fileName, name, StringComparison.OrdinalIgnoreCase) && !IsCurrentFormat(file))) && TryDelete(file))
                {
                    deleted++;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // best effort
        }

        return deleted;
    }

    /// <summary>
    /// Whether <paramref name="file"/> is empty or starts with a line of this format (<c>yyyy-MM-dd HH:mm:ss.fff …</c>);
    /// the trace listener of earlier versions started with the process name.
    /// </summary>
    public static bool IsCurrentFormat(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> head = stackalloc byte[24];
            var read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            if (read == 0)
            {
                return true;
            }

            var text = Encoding.UTF8.GetString(head[..read]);
            return text.Length >= 24 && DateTime.TryParseExact(text[..23], TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true; // cannot tell: leave it
        }
    }

    /// <summary>
    /// Deletes every file of the log at <paramref name="path"/> (the current one and <paramref name="archives"/> archives)
    /// that holds a line <paramref name="policy"/> could not have written (<see cref="LogPolicy.CouldHaveWritten"/>), so a
    /// release log never keeps what a debug build appended to it (decision 124). Files in use or unreadable are left alone.
    /// Returns the number deleted.
    /// </summary>
    public static int RemoveForeignFiles(string path, LogPolicy policy, int archives = LogRotation.MaxArchives)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var deleted = 0;
        foreach (var file in LogRotation.AllFiles(path, archives))
        {
            if (File.Exists(file) && !IsCleanFor(file, policy) && TryDelete(file))
            {
                deleted++;
            }
        }

        return deleted;
    }

    /// <summary>
    /// The level of a log line in this format (<c>yyyy-MM-dd HH:mm:ss.fff LEVEL [pid] …</c>); false for continuation lines
    /// and anything else.
    /// </summary>
    public static bool TryReadLevel(string line, out LogLevel level)
    {
        level = LogLevel.Information;
        if (line is null || line.Length < 30 || line[23] != ' '
            || !DateTime.TryParseExact(line.AsSpan(0, 23), TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            return false;
        }

        var name = line.AsSpan(24, 5).TrimEnd();
        if (name.SequenceEqual("INFO"))
        {
            level = LogLevel.Information;
        }
        else if (name.SequenceEqual("WARN"))
        {
            level = LogLevel.Warning;
        }
        else if (name.SequenceEqual("ERROR"))
        {
            level = LogLevel.Error;
        }
        else
        {
            return false;
        }

        return true;
    }

    private static bool IsCleanFor(string file, LogPolicy policy)
    {
        if (policy.KeepDirectories && policy.MinimumLevel == LogLevel.Information)
        {
            return true; // the debug policy could have written anything
        }

        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (reader.ReadLine() is { } line)
            {
                if (!policy.CouldHaveWritten(line))
                {
                    return false;
                }
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true; // cannot tell: leave it
        }
    }

    /// <summary>One line of the log: time, level, process id, text (already cleaned).</summary>
    public static string FormatLine(DateTime time, LogLevel level, int processId, string text) =>
        string.Create(CultureInfo.InvariantCulture, $"{time.ToString(TimestampFormat, CultureInfo.InvariantCulture)} {LevelName(level),-5} [{processId}] {text}");

    private const string TimestampFormat = "yyyy-MM-dd HH:mm:ss.fff";

    private static string LevelName(LogLevel level) => level switch
    {
        LogLevel.Error => "ERROR",
        LogLevel.Warning => "WARN",
        _ => "INFO",
    };

    /// <summary>One mutex per log file and user session (the path decides, so tests with their own file never wait for the app).</summary>
    private static string MutexName(string path)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant()));
        return @"Local\PdfViewer.Log." + Convert.ToHexString(hash, 0, 12);
    }

    private void Run()
    {
        if (_options.RemoveLegacyFiles)
        {
            var locked = Lock();
            try
            {
                RemoveLegacyFiles(Path);
                RemoveForeignFiles(Path, Policy, _options.MaxArchives);
            }
#pragma warning disable CA1031 // Cleaning up is best effort; an exception here would end the writer thread.
            catch (Exception)
#pragma warning restore CA1031
            {
                // leave the files
            }
            finally
            {
                Unlock(locked);
            }
        }

        var batch = new List<Entry>(256);
        while (true)
        {
            try
            {
                _wake.WaitOne(500);
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            while (true)
            {
                batch.Clear();
                while (batch.Count < 256 && _queue.TryDequeue(out var entry))
                {
                    batch.Add(entry);
                }

                if (batch.Count == 0)
                {
                    break;
                }

                try
                {
                    WriteBatch(batch);
                }
#pragma warning disable CA1031 // An exception here would end the thread and, unhandled on its own thread, the process.
                catch (Exception)
#pragma warning restore CA1031
                {
                    Interlocked.Add(ref _failed, batch.Count);
                }

                Interlocked.Add(ref _queued, -batch.Count);
                Interlocked.Add(ref _processed, batch.Count);
            }

            if (_stopping)
            {
                return;
            }
        }
    }

    private void WriteBatch(List<Entry> batch)
    {
        var lines = new List<byte[]>(batch.Count);
        var pid = Environment.ProcessId;
        var protectedPaths = _protected.Snapshot();
        foreach (var entry in batch)
        {
            string line;
            try
            {
                line = FormatLine(entry.Time, entry.Level, pid, Policy.Prepare(entry.Exception is null ? entry.Message : entry.Message + ": " + entry.Exception, protectedPaths, _options.MaxEntryChars));
            }
#pragma warning disable CA1031 // A message that cannot be cleaned is dropped; logging never throws.
            catch (Exception)
#pragma warning restore CA1031
            {
                Interlocked.Increment(ref _failed);
                continue;
            }

            if (Debugger.IsAttached)
            {
                Debugger.Log(0, null, line + Environment.NewLine); // debugger output window, as the trace listener did
            }

            lines.Add(Encoding.UTF8.GetBytes(line + Environment.NewLine));
        }

        if (lines.Count == 0)
        {
            return;
        }

        var locked = Lock();
        FileStream? stream = null;
        var done = 0;
        try
        {
            if (!locked && _mutex is not null)
            {
                return; // another process holds the log for too long: give up this batch
            }

            stream = Open();
            foreach (var bytes in lines)
            {
                if (LogRotation.ShouldRotate(stream.Length, bytes.Length, _options.MaxFileBytes))
                {
                    stream.Dispose();
                    stream = null;
                    if (!Rotate())
                    {
                        return; // the file stays over the limit: write nothing more to it
                    }

                    stream = Open();
                }

                stream.Write(bytes);
                done++;
            }

            stream.Flush();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            // locked by a program that does not share it, no rights, disk full: these lines are lost
        }
        finally
        {
            try
            {
                stream?.Dispose();
            }
            catch (IOException)
            {
                done = 0; // the flush on close failed: count everything as lost
            }

            Unlock(locked);
            Interlocked.Add(ref _written, done);
            Interlocked.Add(ref _failed, lines.Count - done);
        }
    }

    private FileStream Open()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        return new FileStream(Path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
    }

    /// <summary>Runs the rotation plan; false if a step failed (the current file could not be moved away).</summary>
    private bool Rotate()
    {
        try
        {
            foreach (var step in LogRotation.Plan(Path, _options.MaxArchives))
            {
                if (!File.Exists(step.From))
                {
                    continue;
                }

                if (step.To is null)
                {
                    File.Delete(step.From);
                }
                else
                {
                    File.Move(step.From, step.To, overwrite: true);
                }
            }

            Interlocked.Increment(ref _rotations);
            return !File.Exists(Path) || new FileInfo(Path).Length == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private bool Lock()
    {
        if (_mutex is null)
        {
            return false;
        }

        try
        {
            return _mutex.WaitOne(_options.LockTimeout);
        }
        catch (AbandonedMutexException)
        {
            return true; // the other process ended while writing: the mutex is ours now
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    private void Unlock(bool locked)
    {
        if (locked)
        {
            try
            {
                _mutex!.ReleaseMutex();
            }
            catch (Exception ex) when (ex is ApplicationException or ObjectDisposedException)
            {
                // not owned (cannot happen on the writer thread)
            }
        }
    }

    private static bool TryDelete(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private readonly record struct Entry(DateTime Time, LogLevel Level, string Message, Exception? Exception);
}
