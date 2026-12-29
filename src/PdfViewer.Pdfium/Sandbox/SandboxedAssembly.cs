using System.IO;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Archive;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Sandbox;
using PdfViewer.Core.Security;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>
/// Writes a file in a worker process that lives only for it (decision 171), with the rights of every other worker. It gets read-only
/// handles to the sources of these pages, their passwords, form values and annotations, and sends the new file in parts; this process
/// writes them where they belong. The workers that show the documents are not involved: whatever happens here, the tabs go on.
/// <para>
/// No second attempt and no other way: if the worker cannot start, ends, hangs or breaks the protocol, the caller gets a
/// <see cref="WritingFailedException"/> and the target file stays as it was.
/// </para>
/// </summary>
internal static class SandboxedAssembly
{
    /// <summary>Called with the running worker before it gets any work (tests end or stop it).</summary>
    internal static Action<WorkerConnection>? StartedForTests { get; set; }

    /// <exception cref="WritingFailedException">The file could not be written.</exception>
    public static void Run(AssemblyInput input, Stream target, IProgress<double>? progress, CancellationToken cancellationToken) =>
        Run(input, target, OutputGuard.LimitFor, pages => pages, ReadNothing, _ => true, progress, cancellationToken);

    /// <summary>The same as PDF/A-2b (decision 190), or as pictures of the pages. Nothing arrives in <paramref name="target"/> if a finding is blocked.</summary>
    /// <exception cref="WritingFailedException">The file could not be written.</exception>
    public static IReadOnlyList<ArchiveFinding> RunArchive(AssemblyInput input, Stream target, bool asPictures, IProgress<double>? progress, CancellationToken cancellationToken) =>
        Run(
            input, target, size => asPictures ? OutputGuard.LimitForPictures(size, input.Pages.Count) : OutputGuard.LimitFor(size), pages => new ArchiveRequest(pages, asPictures), ArchiveResponse.ReadFindings,
            findings => ArchivePolicy.Decide(findings) < ArchiveVerdict.OnlyAsPictures, progress, cancellationToken);

    /// <summary>Checks a file against PDF/A-2b (decision 192), in a worker that had no part in writing it.</summary>
    /// <exception cref="WritingFailedException">The check did not come to an end.</exception>
    public static IReadOnlyList<ArchiveFinding> CheckArchive(PdfSource file, IProgress<double>? progress, CancellationToken cancellationToken) =>
        Run(new AssemblyInput(new[] { file }, new[] { new PageRef(file.Id, 0, 0) }, null, null, false, _ => false, FormFieldValueStore.Empty), Stream.Null, OutputGuard.LimitFor, _ => new CheckArchiveRequest(), ArchiveResponse.ReadFindings, _ => false, progress, cancellationToken);

    /// <param name="limitFor">Most bytes of the result for sources of this size.</param>
    /// <param name="hasFile">Whether this answer comes with a file.</param>
    private static T Run<T>(
        AssemblyInput input, Stream target, Func<long, long> limitFor, Func<AssembleRequest, WorkerRequest> wrap, AnswerReader<T> read, Func<T, bool> hasFile, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var files = SharedFiles.Of(input);
        try
        {
            var size = files.Size;
            var output = new Output(target, new OutputGuard(limitFor(size)), progress);
            using var connection = WorkerConnection.Start(WorkerMemory.LimitForWriting(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes, size));
            connection.OutputReceived = output.Take;
            StartedForTests?.Invoke(connection);
            try
            {
                // Ends it at once, wherever it is: also while a message to it is still on its way.
                using var ending = cancellationToken.Register(connection.Dispose);
                var answer = Send(connection, input, files, wrap, read, cancellationToken);
                output.Complete(hasFile(answer));
                return answer;
            }
            catch (Exception ex) when (ex is WorkerLostException or ObjectDisposedException && cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
            finally
            {
                output.Close(); // nothing is written after this method has returned
            }
        }
        catch (SandboxStartException ex)
        {
            SandboxedDocument.LogStartFailure(ex);
            throw new WritingFailedException(WorkerFailure.StartFailed, ex);
        }
        catch (WorkerLostException ex)
        {
            throw new WritingFailedException(ex.Failure, ex);
        }
        catch (WireFormatException ex)
        {
            throw new WritingFailedException(WorkerFailure.InvalidResponse, ex);
        }
        catch (WorkerRequestException ex)
        {
            throw new WritingFailedException(
                ex.Error switch
                {
                    WorkerError.SourceUnreadable => "Eine der Dateien konnte zum Schreiben nicht geöffnet werden.",
                    WorkerError.PagesNotCopied or WorkerError.PageUnreadable => "PDFium konnte die Seiten nicht zusammensetzen. Vermutlich ist eine der Dateien beschädigt.",
                    WorkerError.NotWritten => "PDFium konnte das Dokument nicht speichern.",
                    _ => "Das Dokument konnte nicht zusammengesetzt werden.",
                },
                ex);
        }
        catch (OutOfMemoryException ex)
        {
            throw new WritingFailedException(WorkerFailure.OutOfMemory, ex); // shared memory for the app's own pages
        }
    }

    /// <summary>Hands over the sources, form values and annotations, then what to do with them, and waits for the answer.</summary>
    /// <param name="wrap">The request for these pages.</param>
    public static T Send<T>(WorkerConnection connection, AssemblyInput input, SharedFiles files, Func<AssembleRequest, WorkerRequest> wrap, AnswerReader<T> read, CancellationToken cancellationToken)
    {
        var (request, sets) = Describe(input);
        return connection.Request(wrap(request), read, cancellationToken, c => Prepare(c, input, files, sets));
    }

    private static bool ReadNothing(ReadOnlySpan<byte> payload)
    {
        WorkerResponse.ReadEmpty(payload);
        return true;
    }

    /// <summary>The pages with the numbers the worker knows; changes shared by several pages are sent once.</summary>
    private static (AssembleRequest Request, List<IReadOnlyList<AnnotationEdit>> Sets) Describe(AssemblyInput input)
    {
        var (sources, pages, annotations) = (input.Sources, input.Pages, input.Annotations);
        var numbers = new Dictionary<int, int>();
        for (var i = 0; i < sources.Count; i++)
        {
            numbers.Add(sources[i].Id, i);
        }

        var sets = new List<IReadOnlyList<AnnotationEdit>>();
        var known = new Dictionary<IReadOnlyList<AnnotationEdit>, int>(ReferenceEqualityComparer.Instance);
        var described = new AssemblyPage[pages.Count];
        for (var i = 0; i < described.Length; i++)
        {
            var set = -1;
            if (annotations?[i] is { } managed && !known.TryGetValue(managed, out set))
            {
                set = sets.Count;
                known.Add(managed, set);
                sets.Add(managed);
            }

            described[i] = new AssemblyPage(numbers[pages[i].SourceId], pages[i].SourcePageIndex, pages[i].Rotation, set);
        }

        return (new AssembleRequest(described, input.BaseSource is { } id ? numbers[id] : AssembleRequest.NewDocument, input.FlattenForms), sets);
    }

    /// <summary>What the worker needs first; each message is sent before the next one is made. The password forms live only that long.</summary>
    private static IEnumerable<WorkerRequest> Prepare(WorkerConnection connection, AssemblyInput input, SharedFiles files, List<IReadOnlyList<AnnotationEdit>> sets)
    {
        var sources = input.Sources;
        for (var i = 0; i < sources.Count; i++)
        {
            var (id, document) = (sources[i].Id, sources[i].Document);
            var widgets = input.HandlesForm(id) ? document.FormWidgets ?? throw new InvalidOperationException("Die Formularfelder des Dokuments sind noch nicht gelesen.") : null;
            var passwords = string.IsNullOrEmpty(document.OpenPassword) ? Array.Empty<byte[]>() : PasswordRules.OpenEncodings(document.OpenPassword);
            try
            {
                yield return new AddSourceRequest(Grant(connection, files[i]), files[i].Length, passwords, document.FormKind, widgets, widgets is null ? Array.Empty<(string, FormValue)>() : input.Values.EditedOf(id).ToList());
            }
            finally
            {
                PdfiumPasswords.Clear(passwords);
            }
        }

        foreach (var set in sets)
        {
            yield return new AddAnnotationsRequest(set);
        }
    }

    /// <summary>The bytes of all sources, kept while a worker is given them.</summary>
    internal sealed class SharedFiles : IDisposable
    {
        private readonly List<SharedMemory> _files = new();

        public SharedMemory this[int index] => _files[index];

        public long Size => _files.Sum(f => f.Length);

        /// <exception cref="WritingFailedException">No memory for the pages the app has made itself.</exception>
        public static SharedFiles Of(AssemblyInput input)
        {
            var files = new SharedFiles();
            try
            {
                foreach (var source in input.Sources)
                {
                    files._files.Add(source.Document.ShareFile());
                }

                return files;
            }
            catch (Exception ex)
            {
                files.Dispose();
                if (ex is OutOfMemoryException)
                {
                    throw new WritingFailedException(WorkerFailure.OutOfMemory, ex);
                }

                throw;
            }
        }

        public void Dispose()
        {
            foreach (var file in _files)
            {
                file.Dispose();
            }

            _files.Clear();
        }
    }

    private static long Grant(WorkerConnection connection, SharedMemory file)
    {
        try
        {
            return file.GrantTo(connection.Process.Handle, writable: false);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ObjectDisposedException)
        {
            throw new WorkerLostException(WorkerFailure.Crashed); // the process ended meanwhile
        }
    }

    /// <summary>
    /// Takes the parts of the file on the reader thread of the connection. After <see cref="Close"/> (canceled, failed, complete)
    /// the target belongs to the caller again and nothing more is written.
    /// </summary>
    private sealed class Output(Stream target, OutputGuard guard, IProgress<double>? progress)
    {
        private readonly object _gate = new();
        private bool _closed;

        /// <summary>Null, or why the target cannot be written (disk full): the error of the whole request.</summary>
        public Exception? Take(WireFrame frame)
        {
            lock (_gate)
            {
                if (frame.Kind == WorkerMessage.Progress)
                {
                    var value = WorkerResponse.ReadProgress(frame.Payload);
                    if (!_closed)
                    {
                        progress?.Report(value);
                    }

                    return null;
                }

                if (_closed)
                {
                    return null;
                }

                guard.Add(frame.Payload); // a violation ends the worker
                try
                {
                    target.Write(frame.Payload);
                    return null;
                }
#pragma warning disable CA1031 // handed to the thread that waits for the file
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    _closed = true;
                    return ex;
                }
            }
        }

        public void Complete(bool hasFile)
        {
            lock (_gate)
            {
                if (!hasFile)
                {
                    guard.FinishEmpty();
                    return;
                }

                guard.Finish();
            }
        }

        public void Close()
        {
            lock (_gate)
            {
                _closed = true;
            }
        }
    }
}
