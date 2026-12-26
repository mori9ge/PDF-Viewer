using PdfViewer.Core.Sandbox;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>
/// A document could not be printed: its worker is gone or cannot draw a page (decision 176). The message is for the user and names no
/// file. The job is taken back as a whole; it is never printed in another way instead.
/// </summary>
public sealed class PrintingFailedException : System.IO.IOException
{
    public PrintingFailedException()
        : this(WorkerFailure.Crashed)
    {
    }

    public PrintingFailedException(string message)
        : base(message)
    {
    }

    public PrintingFailedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public PrintingFailedException(WorkerFailure failure, Exception? innerException = null)
        : base(WorkerFailureText.PrintFailed(failure), innerException) => Failure = failure;

    /// <summary>Why the worker is gone; null: it answered that PDFium cannot do it.</summary>
    public WorkerFailure? Failure { get; }
}

/// <summary>
/// The pages of one print job in a worker of their own (decision 175), with the rights of every other worker. It puts them together,
/// keeps them in its memory (there is no print file on the disk) and draws them one by one; this process gets checked recordings and
/// pixels, never the document. The printer, its driver and the spooler stay in this process.
/// <para>
/// The worker works only while something was asked of it. The time the driver takes for a page therefore never counts as its time.
/// </para>
/// Used by one thread at a time; <see cref="Dispose"/> and the cancellation may come from any.
/// </summary>
internal sealed class SandboxedPrint : IDisposable
{
    private readonly WorkerConnection _connection;
    private readonly CancellationToken _cancellation;
    private readonly CancellationTokenRegistration _ending;
    private readonly RecordingBuffer _buffer = new();

    private SandboxedPrint(WorkerConnection connection, CancellationToken cancellation)
    {
        _connection = connection;
        _cancellation = cancellation;
        _ending = cancellation.Register(connection.Dispose); // at once, wherever it is
    }

    /// <summary>Called with the running worker before it gets any work (tests end or stop it).</summary>
    internal static Action<WorkerConnection>? StartedForTests { get; set; }

    /// <summary>Replaces what the worker sends before it is looked at (tests: a worker that was taken over).</summary>
    internal static Func<WireFrame, WireFrame>? ForgeForTests { get; set; }

    /// <summary>Starts the worker and lets it put the pages together. The sources may be closed when this returns.</summary>
    /// <param name="cancellation">Ends the worker, now or later, until <see cref="Dispose"/>.</param>
    /// <exception cref="PrintingFailedException">It could not.</exception>
    public static SandboxedPrint Prepare(AssemblyInput input, IProgress<double>? progress, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        SandboxedPrint? print = null;
        try
        {
            using var files = SandboxedAssembly.SharedFiles.Of(input);
            var connection = WorkerConnection.Start(WorkerMemory.LimitForWriting(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes, files.Size), printing: true);
            print = new SandboxedPrint(connection, cancellation);
            StartedForTests?.Invoke(connection);
            connection.OutputReceived = received =>
            {
                var frame = ForgeForTests?.Invoke(received) ?? received;
                if (frame.Kind != WorkerMessage.Progress)
                {
                    throw new WireFormatException("unexpected output");
                }

                progress?.Report(WorkerResponse.ReadProgress(frame.Payload));
                return null;
            };
            print.Ask(() => SandboxedAssembly.Send(connection, input, files, pages => new PreparePrintRequest(pages), payload =>
            {
                WorkerResponse.ReadPreparedPages(payload, input.Pages.Count);
                return true;
            }, cancellation));
            connection.OutputReceived = null;
            return print;
        }
        catch (Exception ex)
        {
            print?.Dispose();
            switch (ex)
            {
                case SandboxStartException start:
                    SandboxedDocument.LogStartFailure(start);
                    throw new PrintingFailedException(WorkerFailure.StartFailed, ex);
                case WritingFailedException { Failure: { } failure }:
                    throw new PrintingFailedException(failure, ex);
                default:
                    throw;
            }
        }
    }

    /// <summary>
    /// A page as vectors, checked completely; null if it cannot be drawn that way (decision 174: something the app does not accept, a dash
    /// pattern Windows has no pen for, too large). Then the same worker renders it (<see cref="RenderBand"/>). Valid until the next call.
    /// </summary>
    /// <exception cref="PrintingFailedException">The worker is gone or cannot draw the page.</exception>
    public PageRecording? RecordPage(int page, PrintTarget target, bool annotations)
    {
        var limit = PageRecording.LimitFor(target.SurfaceWidth, target.SurfaceHeight);
        _buffer.Begin(limit);
        _connection.OutputReceived = received =>
        {
            var frame = ForgeForTests?.Invoke(received) ?? received;
            if (frame.Kind != WorkerMessage.Output)
            {
                throw new WireFormatException("unexpected progress");
            }

            _buffer.Add(frame.Payload); // a violation ends the worker
            return null;
        };
        try
        {
            return Ask(() => _connection.Request(new PrintPageRequest(page, target, annotations, limit), payload =>
            {
                WorkerResponse.ReadEmpty(payload);
                return PageRecording.Read(_buffer.Content, target.SurfaceWidth, target.SurfaceHeight);
            }, _cancellation));
        }
        catch (PrintingFailedException ex) when (ex.InnerException is WorkerRequestException { Error: WorkerError.NotPrintable or WorkerError.TooLarge })
        {
            return null;
        }
        finally
        {
            _connection.OutputReceived = null;
        }
    }

    /// <summary>
    /// Rows of a page as pixels (BGRA, top row first), given to <paramref name="use"/> as the address of the shared memory. The worker
    /// could still change the pixels meanwhile, but nothing else: size and layout are those of the request.
    /// </summary>
    /// <exception cref="PrintingFailedException">The worker is gone or cannot render the page.</exception>
    public void RenderBand(int page, int width, int height, int quarterTurns, int top, int rows, bool annotations, bool grayscale, Action<IntPtr> use)
    {
        var buffer = Ask(() =>
        {
            var rented = _connection.Buffers.Rent(PrintBandRequest.BytesFor(width, rows));
            _connection.Request(
                new PrintBandRequest(page, width, height, quarterTurns, top, rows, annotations, grayscale, rented.WorkerHandle, rented.Memory.Length),
                payload =>
                {
                    WorkerResponse.ReadEmpty(payload);
                    return true;
                },
                _cancellation, buffer: rented);
            return rented;
        });
        try
        {
            use(buffer.Memory.Address);
        }
        finally
        {
            _connection.Buffers.Return(buffer);
        }
    }

    /// <summary>One request; whatever ends it is the user's cancellation or a <see cref="PrintingFailedException"/>.</summary>
    private T Ask<T>(Func<T> request)
    {
        try
        {
            return request();
        }
        catch (Exception ex) when (ex is WorkerLostException or ObjectDisposedException && _cancellation.IsCancellationRequested)
        {
            throw new OperationCanceledException(_cancellation);
        }
        catch (WorkerLostException ex)
        {
            throw new PrintingFailedException(ex.Failure, ex);
        }
        catch (WorkerRequestException ex)
        {
            throw new PrintingFailedException(
                ex.Error switch
                {
                    WorkerError.SourceUnreadable => "Eine der Dateien konnte zum Drucken nicht geöffnet werden.",
                    WorkerError.PagesNotCopied or WorkerError.NotWritten => "PDFium konnte die Seiten zum Drucken nicht zusammensetzen. Vermutlich ist eine der Dateien beschädigt.",
                    WorkerError.PageUnreadable => "PDFium konnte eine Seite nicht zeichnen. Vermutlich ist die Datei beschädigt.",
                    WorkerError.TooLarge => "Eine Seite ist zum Drucken zu groß. Bitte eine niedrigere Qualität wählen.",
                    _ => "Eine Seite konnte nicht gezeichnet werden.",
                } + WorkerFailureText.PrintAborted,
                ex);
        }
    }

    /// <summary>Ends the worker; its memory with the pages goes with it.</summary>
    public void Dispose()
    {
        _ending.Dispose();
        _connection.Dispose();
    }
}
