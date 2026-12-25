using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Links;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Sandbox;
using PdfViewer.Core.Security;
using PdfViewer.Core.Text;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>
/// A file of the user, parsed by PDFium in a worker process with minimal rights (decisions 164–168). This process reads the file
/// into shared memory, hands the worker a read-only handle and gets checked answers. It holds everything needed to go on with
/// another worker: the file, the password and the form model; the form values come with each request.
/// <para>
/// If the worker is lost, the first time a new one takes over and the waiting requests are repeated; after that the document is
/// <see cref="Unavailable"/> until <see cref="ReloadAsync"/> ("Neu laden"). The page list, annotations and form values live in
/// the session, so nothing the user changed is lost.
/// </para>
/// </summary>
public sealed partial class SandboxedDocument : ISourceDocument
{
    private static int _liveCount;

    private readonly SharedMemory _file;
    private readonly string? _password;
    private readonly OpenedDocument _info;
    private readonly SizeD[] _pageSizes;
    private readonly PageAnnotations?[] _annotations;
    private readonly WorkerRestartPolicy _policy = new();
    private readonly object _gate = new();
    private Task<WorkerConnection> _connection;
    private WorkerFailure? _unavailable;
    private TaskCompletionSource _availableAgain = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyList<FormWidgetData>? _widgets;
    private bool _disposed;

    private SandboxedDocument(SharedMemory file, string? password, OpenedDocument info, SizeD[] pageSizes, WorkerConnection connection)
    {
        _file = file;
        _password = password;
        _info = info;
        _pageSizes = pageSizes;
        _annotations = new PageAnnotations?[pageSizes.Length];
        _connection = Task.FromResult(connection);
        Attach(connection);
        Interlocked.Increment(ref _liveCount);
    }

    /// <summary>Open documents of this kind in the process (diagnostics for leak checks).</summary>
    public static int LiveCount => Volatile.Read(ref _liveCount);

    /// <summary>Running worker processes (diagnostics: none stay behind).</summary>
    public static int WorkerCount => SandboxedProcess.LiveCount;

    // ---------------------------------------------------------------- what is known without the worker

    public int PageCount => _pageSizes.Length;

    public FormKind FormKind => _info.FormKind;

    public bool HasForm => _info.FormKind != FormKind.None;

    public bool IsEncrypted => _info.SecurityRevision >= 0;

    public bool HasOwnerRights => _info.HasOwnerRights;

    public bool HasOpenPassword => !string.IsNullOrEmpty(_password) && !OpenPasswordTooLong;

    public bool OpenPasswordTooLong => PasswordRules.Check(_password) == PasswordProblem.TooLong;

    string? ISourceDocument.OpenPassword => _password;

    public SizeD GetPageSize(int pageIndex) => _pageSizes[pageIndex];

    public SizeD GetPageSize(int pageIndex, int rotation) => rotation is 90 or 270 ? new SizeD(_pageSizes[pageIndex].Height, _pageSizes[pageIndex].Width) : _pageSizes[pageIndex];

    // ---------------------------------------------------------------- reading

    public PixelBuffer RenderTile(int pageIndex, int rotation, RectD sourceRect, int targetWidth, int targetHeight, FormRenderState? forms, TileRenderMode mode, WorkPriority priority, CancellationToken cancellationToken)
    {
        // Computed here and by the worker from the same numbers; the app never asks the worker where the tile lies.
        var tile = PdfiumDocument.TilePlacement.Of(GetPageSize(pageIndex, rotation), sourceRect, targetWidth, targetHeight);
        if (targetWidth <= 0 || targetHeight <= 0 || tile.BufferBytes is <= 0 or > WireLimits.MaxBitmapBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(targetWidth), "The bitmap is empty or too large.");
        }

        return Run(
            connection =>
            {
                var buffer = connection.Buffers.Rent(tile.BufferBytes);
                var request = new RenderRequest(
                    priority, pageIndex, rotation, sourceRect, targetWidth, targetHeight, (byte)mode, forms is not null, forms?.HighlightFields == true, buffer.WorkerHandle, buffer.Memory.Length);
                connection.Request(request, Nothing, cancellationToken, forms is null ? null : c => StateFor(c, forms), buffer);

                // No copy: whoever gets the tile reads it from the shared memory, around the margin, and gives it back with Dispose.
                return new PixelBuffer(targetWidth, targetHeight, tile.PaddedStride, buffer.Memory.Slice((int)tile.BufferBytes)[tile.Start..], () => connection.Buffers.Return(buffer));
            },
            priority,
            cancellationToken);
    }

    /// <summary>
    /// What the worker must know before it renders with these form values: the form model once, and the values if they are others than
    /// the last ones (also after an undo and for a new worker). Runs under the write lock of the connection.
    /// </summary>
    private IEnumerable<WorkerRequest> StateFor(WorkerConnection connection, FormRenderState forms)
    {
        var sent = connection.SentState as SentForms;
        if (sent is not null && ReferenceEquals(sent.Values, forms.Values))
        {
            yield break;
        }

        var widgets = Volatile.Read(ref _widgets);
        var values = forms.Values.EditedOf(forms.SourceId).ToList();
        if (widgets is null || (sent is null && values.Count == 0))
        {
            yield break; // nothing was edited yet: the worker shows the values of the file
        }

        if (sent is null)
        {
            yield return new SetFormModelRequest(FormKind, widgets);
        }

        yield return new SetFormValuesRequest(values);
        connection.SentState = new SentForms(forms.Values);
    }

    private sealed record SentForms(FormFieldValueStore Values);

    private static readonly AnswerReader<bool> Nothing = payload =>
    {
        WorkerResponse.ReadEmpty(payload);
        return true;
    };

    public RawPageText GetRawPageText(int pageIndex, int rotation, bool keepPageOpen, WorkPriority priority, CancellationToken cancellationToken)
    {
        // The correction of section signs is logic on the characters: here, on checked data (decision 159).
        return SectionSignCorrector.Correct(Ask(new TextRequest(priority, pageIndex, rotation, keepPageOpen), p => WorkerResponse.ReadText(p, pageIndex), cancellationToken));
    }

    public IReadOnlyList<PageLink> GetPageLinks(int pageIndex, CancellationToken cancellationToken) =>
        Ask(new LinksRequest(WorkPriority.Normal, pageIndex), p => WorkerResponse.ReadLinks(p, PageCount), cancellationToken);

    public LinkJump? ResolveDestination(LinkDestination destination, CancellationToken cancellationToken)
    {
        if (destination.PageIndex < 0 || destination.PageIndex >= PageCount)
        {
            return null;
        }

        return destination.UserX is null && destination.UserY is null
            ? new LinkJump(destination.PageIndex, null, null)
            : Ask(new ResolveRequest(WorkPriority.Normal, destination), p => WorkerResponse.ReadJump(p, destination.PageIndex, _pageSizes[destination.PageIndex]), cancellationToken);
    }

    public DocumentOutline ReadOutline(int sourceId, CancellationToken cancellationToken) =>
        Ask(new OutlineRequest(WorkPriority.Normal), p => WorkerResponse.ReadOutline(p, sourceId, PageCount), cancellationToken);

    public FormModel ReadFormModel(int sourceId, CancellationToken cancellationToken)
    {
        if (!HasForm)
        {
            return FormModel.Empty(sourceId, FormKind);
        }

        var widgets = new List<FormWidgetData>();
        for (var i = 0; i < PageCount; i++)
        {
            var page = i;
            widgets.AddRange(Ask(new FormPageRequest(WorkPriority.Normal, page), p => WorkerResponse.ReadWidgets(p, page), cancellationToken));
        }

        Volatile.Write(ref _widgets, widgets);
        return FormModelBuilder.Build(sourceId, FormKind, widgets);
    }

    public bool VerifyOwnerPassword(string ownerPassword)
    {
        ArgumentNullException.ThrowIfNull(ownerPassword);
        if (ownerPassword.Length == 0)
        {
            return !IsEncrypted || HasOwnerRights;
        }

        var forms = PasswordRules.OpenEncodings(ownerPassword);
        try
        {
            return Ask(new VerifyOwnerRequest(forms), WorkerResponse.ReadFlag, CancellationToken.None);
        }
        finally
        {
            PdfiumPasswords.Clear(forms);
        }
    }

    public void ReleaseOpenPages()
    {
        Task<WorkerConnection> current;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            current = _connection;
        }

        if (current.IsCompletedSuccessfully)
        {
            current.Result.Post(new ReleasePagesRequest());
        }
    }

    // ---------------------------------------------------------------- annotations

    public event Action<int>? AnnotationsImported;

    public PageAnnotations? TryGetImportedAnnotations(int pageIndex) => Volatile.Read(ref _annotations[pageIndex]);

    private static readonly TimeSpan EditWait = TimeSpan.FromSeconds(2);

    /// <exception cref="DocumentUnavailableException">The page cannot be read at the moment.</exception>
    public PageAnnotations GetImportedAnnotations(int pageIndex)
    {
        if (TryGetImportedAnnotations(pageIndex) is null)
        {
            // Normally the page is loaded long before it is edited. The user interface may call this, so it waits only a moment, whatever
            // the worker does (also if it no longer reads its pipe): the request runs on a thread of its own.
            var limit = new CancellationTokenSource();
            var reading = Task.Run(() => Ask(new AnnotationsRequest(WorkPriority.Visible, pageIndex), Nothing, limit.Token));
            try
            {
                reading.WaitAsync(EditWait).GetAwaiter().GetResult();
            }
            catch (TimeoutException)
            {
                limit.Cancel();
                reading.Forget("read annotations of a page");
                throw new DocumentUnavailableException(WorkerFailure.TimedOut);
            }
        }

        return TryGetImportedAnnotations(pageIndex) ?? PageAnnotations.Empty;
    }

    /// <summary>Reader thread of the connection. A page counts once: a new worker reads the same annotations again.</summary>
    private bool TakeAnnotations(ReadOnlySpan<byte> payload)
    {
        var (page, annotations) = WorkerResponse.ReadAnnotations(payload, PageCount);
        if (Interlocked.CompareExchange(ref _annotations[page], PageAnnotations.Create(annotations), null) is null && annotations.Count > 0)
        {
            AppLog.Info(LogCategory.General, $"annotations: page {page + 1}: {annotations.Count} highlight/ink annotation(s) taken over from the file");
            AnnotationsImported?.Invoke(page);
        }

        return true;
    }

    // ---------------------------------------------------------------- writing in this process (part 2 of the sandbox)

    ImportSource ISourceDocument.OpenForImport(FormModel? model)
    {
        var data = Reference();
        var opened = PdfiumDocument.TryOpenShared(data.Address, data.Length, _password, data.Dispose);
        if (opened.Document is not { } document)
        {
            throw new System.IO.IOException("Das Dokument konnte zum Schreiben nicht geöffnet werden.", opened.Error);
        }

        if (model is not null)
        {
            document.UseFormModel(model);
        }

        return new ImportSource(document, isOwner: true);
    }

    WorkingCopy ISourceDocument.OpenWorkingCopy()
    {
        var data = Reference();
        PdfiumLibrary.EnsureInitialized();
        lock (PdfiumLibrary.Sync)
        {
            return WorkingCopy.Load(data.Address, data.Length, _password, data);
        }
    }

    /// <summary>The file data, kept alive for whoever uses it even if this document is closed meanwhile.</summary>
    private SharedMemory Reference()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _file.AddReference();
        }
    }
}
