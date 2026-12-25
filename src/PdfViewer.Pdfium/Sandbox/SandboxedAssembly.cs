using System.IO;
using PdfViewer.Core.Annotations;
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

    /// <param name="handlesForm">Whether the form of a source is written (its fields and values are handed over).</param>
    /// <remarks>The other parameters are those of <see cref="PageAssembly.Run"/>.</remarks>
    /// <exception cref="WritingFailedException">The file could not be written.</exception>
    public static void Run(
        IReadOnlyList<PdfSource> sources, IReadOnlyList<PageRef> pages, IReadOnlyList<PageAnnotations?>? annotations, int? baseSource, bool flattenForms,
        Func<int, bool> handlesForm, FormFieldValueStore values, Stream target, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var files = new List<SharedMemory>(sources.Count);
        try
        {
            foreach (var source in sources)
            {
                files.Add(source.Document.ShareFile());
            }

            var size = files.Sum(f => f.Length);
            var output = new Output(target, new OutputGuard(OutputGuard.LimitFor(size)), progress);
            using var connection = WorkerConnection.Start(WorkerMemory.LimitForWriting(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes, size));
            connection.OutputReceived = output.Take;
            StartedForTests?.Invoke(connection);
            try
            {
                // Ends it at once, wherever it is: also while a message to it is still on its way.
                using var ending = cancellationToken.Register(connection.Dispose);
                var (request, sets) = Describe(sources, pages, annotations, baseSource, flattenForms);
                connection.Request(request, ReadNothing, cancellationToken, c => Prepare(c, sources, files, handlesForm, values, sets));
                output.Complete();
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
        finally
        {
            foreach (var file in files)
            {
                file.Dispose();
            }
        }
    }

    private static bool ReadNothing(ReadOnlySpan<byte> payload)
    {
        WorkerResponse.ReadEmpty(payload);
        return true;
    }

    /// <summary>The pages with the numbers the worker knows; annotations shared by several pages are sent once.</summary>
    private static (AssembleRequest Request, List<PageAnnotations> Sets) Describe(
        IReadOnlyList<PdfSource> sources, IReadOnlyList<PageRef> pages, IReadOnlyList<PageAnnotations?>? annotations, int? baseSource, bool flattenForms)
    {
        var numbers = new Dictionary<int, int>();
        for (var i = 0; i < sources.Count; i++)
        {
            numbers.Add(sources[i].Id, i);
        }

        var sets = new List<PageAnnotations>();
        var known = new Dictionary<PageAnnotations, int>(ReferenceEqualityComparer.Instance);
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

        return (new AssembleRequest(described, baseSource is { } id ? numbers[id] : AssembleRequest.NewDocument, flattenForms), sets);
    }

    /// <summary>What the worker needs first; each message is sent before the next one is made. The password forms live only that long.</summary>
    private static IEnumerable<WorkerRequest> Prepare(
        WorkerConnection connection, IReadOnlyList<PdfSource> sources, List<SharedMemory> files, Func<int, bool> handlesForm, FormFieldValueStore values, List<PageAnnotations> sets)
    {
        for (var i = 0; i < sources.Count; i++)
        {
            var (id, document) = (sources[i].Id, sources[i].Document);
            var widgets = handlesForm(id) ? document.FormWidgets ?? throw new InvalidOperationException("Die Formularfelder des Dokuments sind noch nicht gelesen.") : null;
            var passwords = string.IsNullOrEmpty(document.OpenPassword) ? Array.Empty<byte[]>() : PasswordRules.OpenEncodings(document.OpenPassword);
            try
            {
                yield return new AddSourceRequest(Grant(connection, files[i]), files[i].Length, passwords, document.FormKind, widgets, widgets is null ? Array.Empty<(string, FormValue)>() : values.EditedOf(id).ToList());
            }
            finally
            {
                PdfiumPasswords.Clear(passwords);
            }
        }

        foreach (var set in sets)
        {
            yield return new AddAnnotationsRequest(set.Items);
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

        public void Complete()
        {
            lock (_gate)
            {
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
