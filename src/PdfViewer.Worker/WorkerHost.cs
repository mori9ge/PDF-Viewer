using System.Security.Cryptography;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Links;
using PdfViewer.Core.Sandbox;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.Worker;

/// <summary>
/// Works for one document (decision 165), writes one file (<see cref="AssemblyWork"/>, decision 171) or prints one job (<see cref="PrintDocument"/>, decision 175). A reader thread takes the messages of the app and sorts them by priority
/// (<see cref="PendingWork"/>); the main thread runs PDFium and writes the answers, one after another. When the pipe ends, the
/// app has closed the document or is gone: the process ends at once, also in the middle of a PDFium call.
/// </summary>
internal sealed class WorkerHost(Stream requests, Stream answers)
{
    /// <summary>The only source there is here; form values are kept under this id.</summary>
    private const int Source = 0;

    private readonly PendingWork _work = new();
    private readonly Dictionary<long, IntPtr> _buffers = new();
    private PdfiumDocument.Opening? _opening;
    private volatile PdfiumDocument? _document;
    private AssemblyWork? _assembly;
    private PrintDocument? _print;

    /// <summary>The values that apply to requests arriving from now on (reader thread only).</summary>
    private FormFieldValueStore _values = FormFieldValueStore.Empty;

    public int Run()
    {
        using (var hello = new WireWriter(WorkerMessage.Hello, 0))
        {
            WorkerResponse.WriteHello(hello);
            Send(hello);
        }

        new Thread(ReadRequests) { IsBackground = true, Name = "requests" }.Start();
        while (_work.Take() is { } item)
        {
            try
            {
                Answer(item);
            }
            catch (OutOfMemoryException)
            {
                return WorkerExit.OutOfMemory;
            }
            catch (IOException)
            {
                break; // the app is gone
            }
            finally
            {
                _work.Finish(item);
            }
        }

        return WorkerExit.Normal;
    }

    private void Send(WireWriter message) => answers.Write(message.Finish());

    // ---------------------------------------------------------------- reader thread

    private void ReadRequests()
    {
        var code = WorkerExit.Normal;
        try
        {
            while (WireFrame.Read(requests, WireLimits.FromApp) is { } frame)
            {
                var request = WorkerRequest.Read(frame.Kind, frame.Payload);
                if (request.IsSensitive)
                {
                    CryptographicOperations.ZeroMemory(frame.Payload);
                }

                switch (request)
                {
                    case CancelRequest:
                        _work.Cancel(frame.RequestId);
                        break;
                    case SetFormModelRequest model:
                        // Here, not in the queue: every request that comes after it must already see it.
                        _document?.UseFormModel(FormModelBuilder.Build(Source, model.FormKind, model.Widgets));
                        break;
                    case SetFormValuesRequest values:
                        var store = FormFieldValueStore.Empty;
                        foreach (var (name, value) in values.Values)
                        {
                            store = store.Set(Source, name, value);
                        }

                        _values = store;
                        break;
                    default:
                        _work.Add(frame.RequestId, request, _values);
                        break;
                }
            }
        }
        catch (WireFormatException)
        {
            code = WorkerExit.BadRequest;
        }
        catch (IOException)
        {
            // the pipe broke: like its end
        }

        // Not a normal end: PDFium may be busy on the main thread, and nothing here is worth finishing.
        SandboxNative.TerminateProcess(SandboxNative.GetCurrentProcess(), (uint)code);
    }

    // ---------------------------------------------------------------- main thread

    private void Answer(WorkItem item)
    {
        // The search index stays behind the view, on the processor too.
        Thread.CurrentThread.Priority = item.Request.Priority == WorkPriority.Background ? ThreadPriority.BelowNormal : ThreadPriority.Normal;
        WorkerError error;
        try
        {
            item.Token.ThrowIfCancellationRequested();
            using var writer = new WireWriter(WorkerMessage.Done, item.RequestId);
            Handle(item, writer);
            if (item.RequestId != 0)
            {
                Send(writer);
            }

            return;
        }
        catch (OperationCanceledException)
        {
            error = WorkerError.Canceled;
        }
        catch (PdfAssemblyException ex)
        {
            error = ex.Error; // before IOException: PDFium failed, not the pipe
        }
        catch (ArgumentOutOfRangeException)
        {
            error = WorkerError.TooLarge;
        }
        catch (InvalidOperationException)
        {
            error = WorkerError.PageUnreadable;
        }
#pragma warning disable CA1031 // one request fails, the document stays usable; the app gets no text about it
        catch (Exception ex) when (ex is not (OutOfMemoryException or IOException))
#pragma warning restore CA1031
        {
            error = WorkerError.Other;
        }

        if (item.RequestId != 0)
        {
            using var writer = new WireWriter(WorkerMessage.Failed, item.RequestId);
            WorkerResponse.WriteError(writer, error);
            Send(writer);
        }
    }

    private AssemblyWork Assembly => _document is null && _opening is null && _print is null ? _assembly ??= new AssemblyWork(Send) : throw new NotSupportedException("has other work");

    private PrintDocument Print => _print ?? throw new NotSupportedException("no print");

    private PdfiumDocument Document => _document ?? throw new NotSupportedException("no document");

    private void Handle(WorkItem item, WireWriter answer)
    {
        switch (item.Request)
        {
            case RenderRequest render:
                Render(render, (FormFieldValueStore)item.State!, item.Token);
                break;
            case TextRequest text:
                var raw = Document.ReadUncorrectedPageText(text.Page, text.Rotation, text.KeepPageOpen, item.Token);
                WorkerResponse.WriteText(answer, raw);
                break;
            case LinksRequest links:
                WorkerResponse.WriteLinks(answer, Document.GetPageLinks(links.Page, item.Token));
                break;
            case ResolveRequest resolve:
                WorkerResponse.WriteJump(answer, Document.ResolveDestination(resolve.Destination, item.Token));
                break;
            case OutlineRequest:
                WorkerResponse.WriteOutline(answer, Document.ReadOutline(Source, item.Token));
                break;
            case FormPageRequest form:
                WorkerResponse.WriteWidgets(answer, Document.ReadFormWidgets(form.Page));
                break;
            case AnnotationsRequest annotations:
                Document.GetImportedAnnotations(annotations.Page, keepPageOpen: annotations.Priority != WorkPriority.Background);
                break;
            case ReleasePagesRequest:
                Document.ReleaseOpenPages();
                break;
            case ReleaseBufferRequest release:
                ReleaseBuffer(release.BufferHandle);
                break;
            case VerifyOwnerRequest verify:
                try
                {
                    answer.Flag(Document.VerifyOwnerPassword(verify.Passwords));
                }
                finally
                {
                    PdfiumPasswords.Clear(verify.Passwords);
                }

                break;
            case OpenRequest open:
                try
                {
                    Open(open, answer);
                }
                finally
                {
                    PdfiumPasswords.Clear(open.Passwords);
                }

                break;
            case AddSourceRequest source:
                Assembly.Add(source);
                break;
            case AddAnnotationsRequest annotations:
                Assembly.Add(annotations);
                break;
            case AssembleRequest assemble:
                Assembly.Run(assemble, item.RequestId, item.Token);
                break;
            case ArchiveRequest archive:
                ArchiveResponse.WriteFindings(answer, Assembly.Archive(archive, item.RequestId, item.Token));
                break;
            case CheckArchiveRequest:
                ArchiveResponse.WriteFindings(answer, Assembly.CheckArchive(item.RequestId, item.Token));
                break;
            case PreparePrintRequest prepare:
                var file = new MemoryFile();
                Assembly.Run(prepare.Pages, item.RequestId, file, item.Token);
                _print = PrintDocument.Open(file);
                answer.Number(_print.PageCount);
                break;
            case PrintPageRequest page:
                AssemblyWork.SendOutput(Print.Record(page), item.RequestId, Send);
                break;
            case PrintBandRequest band:
                Print.RenderBand(band, SharedBuffer(band.BufferHandle, band.BufferBytes));
                break;
            case PageSizesRequest:
                _document = (_opening ?? throw new NotSupportedException("no document")).Finish();
                _opening = null;
                _document.PageRead += SendAnnotations;
                WorkerResponse.WritePageSizes(answer, _document.PageSizes);
                break;
            default:
                throw new NotSupportedException("unknown request");
        }
    }

    private void Open(OpenRequest request, WireWriter answer)
    {
        if (_opening is not null || _document is not null)
        {
            throw new NotSupportedException("already open");
        }

        var data = SandboxNative.MapViewOfFile(Native(request.DocumentHandle), SandboxNative.FileMapRead, 0, 0, (nuint)request.Length);
        if (data == IntPtr.Zero)
        {
            throw new InsufficientMemoryException();
        }

        SandboxNative.CloseHandle(Native(request.DocumentHandle));
        _opening = PdfiumDocument.Opening.Load(data, request.Length, request.Passwords, out var error);
        if (_opening is null)
        {
            WorkerResponse.WriteNotOpened(answer, (int)error);
        }
        else
        {
            WorkerResponse.WriteOpened(answer, new OpenedDocument(_opening.PageCount, _opening.FormKind, _opening.SecurityRevision, _opening.HasOwnerRights));
        }
    }

    private void Render(RenderRequest request, FormFieldValueStore values, CancellationToken cancellationToken)
    {
        var tile = PdfiumDocument.TilePlacement.Of(Document.GetPageSize(request.Page, request.Rotation), request.Source, request.Width, request.Height);
        if (tile.BufferBytes > request.BufferBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(request)); // never written past the buffer
        }

        var memory = SharedBuffer(request.BufferHandle, request.BufferBytes);
        var forms = request.WithForms ? new FormRenderState(Source, values, request.HighlightFields) : null;
        Document.RenderTileInto(memory, request.Page, request.Rotation, tile, forms, (TileRenderMode)request.Mode, cancellationToken);
    }

    /// <summary>A shared buffer of the app, mapped when it is used for the first time.</summary>
    private IntPtr SharedBuffer(long handle, long bytes)
    {
        if (!_buffers.TryGetValue(handle, out var memory))
        {
            memory = SandboxNative.MapViewOfFile(Native(handle), SandboxNative.FileMapWrite, 0, 0, (nuint)bytes);
            if (memory == IntPtr.Zero)
            {
                throw new InsufficientMemoryException();
            }

            _buffers.Add(handle, memory);
        }

        return memory;
    }

    private void ReleaseBuffer(long handle)
    {
        if (_buffers.Remove(handle, out var memory))
        {
            SandboxNative.UnmapViewOfFile(memory);
        }

        SandboxNative.CloseHandle(Native(handle));
    }

    /// <summary>A handle value the app put into this process.</summary>
    private static IntPtr Native(long handle) => checked((IntPtr)handle);

    /// <summary>A page was loaded for the first time: the app keeps and draws its annotations. Sent before the answer that caused it.</summary>
    private void SendAnnotations(int page, PageAnnotations annotations)
    {
        using var writer = new WireWriter(WorkerMessage.AnnotationsRead, 0);
        WorkerResponse.WriteAnnotations(writer, page, annotations.Items);
        Send(writer);
    }
}
