using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Caching;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Links;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Sandbox;
using PdfViewer.Core.Scheduling;
using PdfViewer.Core.Search;
using PdfViewer.Core.Security;
using PdfViewer.Core.Sessions;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Everything that belongs to one open (editable) document: its source documents, the page list (what is shown, from
/// <see cref="DocumentSessionBase"/> with view state and running operations), the render and text schedulers. Created
/// when a document is opened and disposed as a whole when its tab is closed, so no job of a closed document can ever
/// deliver into another one. The tile, thumbnail and text caches are shared by all documents
/// (<see cref="ViewerResources"/>, decision 59); a disposed session removes its entries from them.
/// <para>
/// Caches are keyed by <see cref="PageRef"/> (source page + rotation): reordering, inserting or deleting pages only
/// changes <see cref="Model"/> and the derived <see cref="PageSizes"/>; cached tiles, thumbnails and texts stay valid.
/// </para>
/// </summary>
public sealed class DocumentSession : DocumentSessionBase
{
    /// <summary>Two workers: while one holds the PDFium lock, the other converts and freezes its bitmap.</summary>
    public const int DefaultRenderConcurrency = 2;

    private readonly ConcurrentDictionary<TileKey, byte> _failedTiles = new();
    private readonly ConcurrentDictionary<ThumbnailKey, byte> _failedThumbnails = new();
    private SizeD[] _pageSizes = Array.Empty<SizeD>();

    /// <param name="sources">Source documents; owned (disposed) by the session.</param>
    /// <param name="mainSource">The opened document; its pages form the initial page list.</param>
    /// <param name="options">Worker counts (cache limits come from <paramref name="resources"/>).</param>
    /// <param name="resources">Shared caches; default: the process-wide <see cref="ViewerResources.Shared"/>.</param>
    public DocumentSession(PdfiumSources sources, PdfSource mainSource, ViewerOptions? options = null, ViewerResources? resources = null)
        : base(mainSource.FilePath ?? mainSource.DisplayName, hasFile: mainSource.FilePath is not null)
    {
        Sources = sources;
        Resources = resources ?? ViewerResources.Shared;
        options ??= Resources.Options;
        Tiles = Resources.Tiles;
        Scheduler = new TileScheduler<BitmapSource>(RenderTile, OnTileRendered, options.RenderThreads, OnTileFailed);
        _ocr = new Ocr.OcrTextProvider(sources);
        TextCache = new PageTextCache(new TimedTextProvider(_ocr), Resources.Texts);
        Text = new IndexedText(this);
        LayerTextCache = new PageTextCache(sources, LayerTextPages);
        Indexer = new SearchIndexBuilder(SearchIndex, ExtractSearchText, FinishSearchText, options.IndexWorkers, Resources.RenderGate.WaitForTurnAsync);
        Indexer.PageFailed += (page, error) => AppLog.Warning(LogCategory.Exception, $"search index: {page} could not be read: {error.Message}");
        _renderGateRegistration = Resources.RenderGate.Register(() => Scheduler.PendingCount > 0);
        TextCache.Loaded += AddToIndex;
        ThumbnailCache = Resources.Thumbnails;
        ThumbnailScheduler = new ThumbnailScheduler<BitmapSource>(RenderThumbnail, OnThumbnailRendered, Scheduler.WhenIdleAsync, OnThumbnailFailed);
        Links = new PageLinkCache(sources);
        Links.Loaded += (page, _) => LinksLoaded?.Invoke(page);
        TextCache.Loaded += (_, t) => TextLoaded?.Invoke(t);
        LayerTextCache.Loaded += (_, t) => TextLoaded?.Invoke(t); // the view redraws provisional hits
        Model.Changed += OnModelChanged;
        Model.AnnotationSource = sources;
        sources.AnnotationsImported += page => AnnotationsImported?.Invoke(page);
        sources.SourceAdded += WatchAvailability;
        sources.SourceAdded += LoadFormModel;
        sources.SourceAdded += LoadStoredIndex;
        Model.Reset(sources.PagesOf(mainSource.Id));
        WatchAvailability(mainSource);
        LoadFormModel(mainSource);
        LoadStoredIndex(mainSource);
        Perf.Restart();
    }

    // ---------------------------------------------------------------- the PDF workers behind the document (decision 168)

    /// <summary>Raised on any thread when <see cref="Unavailable"/> changed (handlers only post).</summary>
    public event EventHandler? AvailabilityChanged;

    /// <summary>Raised on the UI thread after <see cref="ReloadAsync"/>: the views request again what is missing.</summary>
    public event EventHandler? Reloaded;

    /// <summary>
    /// Why (a part of) the document cannot be read at the moment, or null. The tab then shows the reason and "Neu laden"; the page
    /// list, annotations, form values and the undo history are untouched.
    /// </summary>
    public WorkerFailure? Unavailable => SandboxedSources.Select(d => d.Unavailable).FirstOrDefault(f => f is not null);

    /// <summary>
    /// The document has already ended a worker. Printing still opens its pages in this process (decision 171), so the user is asked
    /// first; saving, extracting and dragging run in a worker of their own.
    /// </summary>
    public bool HasLostWorker => SandboxedSources.Any(d => d.FailureCount > 0);

    /// <summary>The form fields of a source are not known (its worker was lost while reading them): saving would lose the form.</summary>
    public bool IsFormMissing => Sources.All.Any(s => s.Document.HasForm && FormOf(s.Id) is null);

    private IEnumerable<SandboxedDocument> SandboxedSources => Sources.All.Select(s => s.Document).OfType<SandboxedDocument>();

    private void WatchAvailability(PdfSource source)
    {
        if (source.Document is SandboxedDocument document)
        {
            document.AvailabilityChanged += _ => AvailabilityChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>"Neu laden" (UI thread): new workers for the sources that lost theirs. True if everything can be read again.</summary>
    public async Task<bool> ReloadAsync()
    {
        var results = await Task.WhenAll(SandboxedSources.Where(d => d.Unavailable is not null).Select(d => d.ReloadAsync()));
        if (IsDisposed || results.Contains(false))
        {
            return false;
        }

        foreach (var source in Sources.All.Where(s => s.Document.HasForm && FormOf(s.Id) is null))
        {
            LoadFormModel(source); // the worker was lost while the fields were read
        }

        Reloaded?.Invoke(this, EventArgs.Empty);
        return true;
    }

    // ---------------------------------------------------------------- search index (decisions 69-71)

    private readonly Ocr.OcrTextProvider _ocr;
    private readonly IDisposable _renderGateRegistration;
    private readonly Stopwatch _indexWatch = new();
    private int _focusPage;
    private int _indexingStarted;
    private long _indexElapsedTicks = -1;

    /// <summary>Time from the start of the indexer until every page was indexed; null while it runs (diagnostics).</summary>
    public TimeSpan? IndexElapsed => Interlocked.Read(ref _indexElapsedTicks) is var t and >= 0 ? TimeSpan.FromTicks(t) : null;

    /// <summary>
    /// The view moved (UI thread, throttled like the tile requests): scrolling or zooming gives rendering the turn
    /// (<see cref="ViewerResources.RenderGate"/>), and the indexer continues from the page in view.
    /// </summary>
    public void NoteViewport(int currentPage, bool interaction)
    {
        if (interaction)
        {
            Resources.RenderGate.NoteInteraction();
        }

        currentPage = Math.Max(0, currentPage);
        if (Interlocked.Exchange(ref _focusPage, currentPage) != currentPage && Indexer.IsStarted)
        {
            Indexer.Focus(currentPage);
        }
    }

    /// <summary>
    /// Starts the background index (once), from the page in view outward: after the first tile of the document was
    /// rendered, or when a search needs it earlier.
    /// </summary>
    public void StartIndexing()
    {
        // Called by the first rendered tile (two render workers) or a search (UI thread): only the first one starts.
        if (IsDisposed || Interlocked.Exchange(ref _indexingStarted, 1) != 0)
        {
            return;
        }

        _indexWatch.Start();
        Indexer.Start(Volatile.Read(ref _focusPage));
        Indexer.WhenCompleteAsync().ContinueWith(
            _ =>
            {
                Interlocked.Exchange(ref _indexElapsedTicks, _indexWatch.Elapsed.Ticks);
                AppLog.Info(LogCategory.Document, string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"search index {System.IO.Path.GetFileName(FilePath)}: {Indexer.Total} pages in {_indexWatch.Elapsed.TotalMilliseconds:F0} ms ({Indexer.Workers} workers), {SearchIndex.EstimatedBytes / 1048576.0:F1} MB"));
                try
                {
                    StoreIndex();
                }
                catch (OperationCanceledException)
                {
                    // closed while writing
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default).Forget("search index store");
    }

    /// <summary>Search text per source page (no boxes); lives as long as the session (decision 69).</summary>
    public SearchIndex SearchIndex { get; } = new();

    /// <summary>Fills <see cref="SearchIndex"/> in the background (decision 70).</summary>
    public SearchIndexBuilder Indexer { get; }

    /// <summary>
    /// The text the search works on: the displayed pages (snapshot of the page list) from the index. Starts the indexer
    /// if it has not run yet, from <paramref name="focusPage"/> outward.
    /// </summary>
    public IndexSearchSource CreateSearchSource(int focusPage)
    {
        NoteViewport(focusPage, interaction: false);
        StartIndexing();
        var pages = Model.Pages;
        return new IndexSearchSource(pages, SearchIndex, page => Indexer.Focus(page));
    }

    /// <summary>
    /// Worker thread, first pass of the index (decision 75): the search text of a source page. A page text in the cache
    /// (a page that was shown) is reused; otherwise only the characters are extracted
    /// (<see cref="PdfiumSources.GetRawPageText"/>, without keeping the page open for rendering) and laid out for the
    /// search alone. A scanned page with a text layer that the app recognizes again gets the text of that layer as a
    /// provisional entry: searchable at once, replaced by <see cref="FinishSearchText"/> in the second pass.
    /// </summary>
    private IndexEntry ExtractSearchText(PageRef page, CancellationToken ct)
    {
        page = SearchIndex.Key(page);
        if (TextCache.TryGet(page, out var cached))
        {
            return new IndexEntry(SearchablePageText.Build(page.SourcePageIndex, cached), Provisional: false);
        }

        var raw = Sources.GetRawPageText(page, ct, keepPageOpen: false);
        return new IndexEntry(raw.ToSearchText(page.SourcePageIndex), Provisional: Ocr.OcrTextProvider.NeedsOcr(raw.IsScanWithTextLayer));
    }

    /// <summary>
    /// Worker thread, second pass (decision 75): the final text of a scanned page, with the same OCR as when it is shown
    /// (<see cref="Ocr.OcrTextProvider.Recognize"/>). The recognized page text also goes into the page text cache, so
    /// showing the page does not recognize it again.
    /// </summary>
    private SearchablePageText FinishSearchText(PageRef page, CancellationToken ct)
    {
        page = SearchIndex.Key(page);
        if (TextCache.TryGet(page, out var cached))
        {
            return SearchablePageText.Build(page.SourcePageIndex, cached);
        }

        var raw = Sources.GetRawPageText(page, ct, keepPageOpen: false);
        var text = _ocr.Recognize(page, raw.ToPageText(), ct);
        TextCache.Offer(page, text);
        return SearchablePageText.Build(page.SourcePageIndex, text);
    }

    /// <summary>Page texts of the PDF's own text layer (without OCR) kept for the hits of provisional entries.</summary>
    private const int LayerTextPages = 32;

    /// <summary>
    /// The text layer of the file without the app's OCR (<see cref="PdfiumSources.GetPageText"/>): the hits of a
    /// provisional index entry (decision 75) are positions in this text, so their rectangles come from it. A few pages
    /// only (the ones with hits on screen); the same keys as the page text cache, in its own small store.
    /// </summary>
    public PageTextCache LayerTextCache { get; }

    /// <summary>The text-layer text of a displayed page, if loaded (UI thread, non-blocking).</summary>
    public bool TryGetLayerText(int page, out PageText text)
    {
        var pages = Model.Pages;
        if (page >= 0 && page < pages.Count)
        {
            return LayerTextCache.TryGet(pages[page], out text);
        }

        text = PageText.Empty(page);
        return false;
    }

    /// <summary>Loads the text-layer text of a displayed page in the background (for provisional hits).</summary>
    public void RequestLayerText(int page)
    {
        var pages = Model.Pages;
        if (page >= 0 && page < pages.Count)
        {
            LayerTextCache.Request(pages[page], -1);
        }
    }

    // ---------------------------------------------------------------- search index on disk (decision 72)

    /// <summary>Where stored indexes live (the UI test points this to its own folder).</summary>
    internal static string IndexStoreFolder { get; set; } = SearchIndexStore.DefaultFolder;

    /// <summary>Identity (path, size, time) of each source file as it was read, so the index is stored for exactly that file.</summary>
    private readonly ConcurrentDictionary<int, (string Path, long Size, DateTime Time)> _sourceFiles = new();

    private static bool CacheIndexOnDisk => Settings.SettingsService.Current.CacheSearchIndex;

    /// <summary>
    /// With the setting on: the stored index of an unchanged file fills the index in the background before the indexer
    /// gets to its pages (decision 72). Remembers the file's identity for saving either way.
    /// </summary>
    private void LoadStoredIndex(PdfSource source)
    {
        // Never for an encrypted file: the stored index holds its text readable (L4, decision 93).
        if (source.FilePath is not { } path || source.Document.IsEncrypted || StoredIdentity(path) is not { } identity)
        {
            return;
        }

        _sourceFiles[source.Id] = (path, identity.Size, identity.LastWriteUtc);
        if (!CacheIndexOnDisk)
        {
            return;
        }

        var token = Lifetime;
        BackgroundTasks.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            var pages = new SearchIndexStore(IndexStoreFolder).TryLoad(path, identity.Size, identity.LastWriteUtc);
            if (pages is null || token.IsCancellationRequested)
            {
                return;
            }

            foreach (var (page, text) in pages)
            {
                if (page >= 0 && page < source.Document.PageCount)
                {
                    SearchIndex.Add(new PageRef(source.Id, page), text);
                }
            }

            AppLog.Info(LogCategory.Document, $"search index {System.IO.Path.GetFileName(path)}: {pages.Count} pages loaded from disk in {sw.ElapsedMilliseconds} ms");
        }, "search index load", token);
    }

    private static (long Size, DateTime LastWriteUtc)? StoredIdentity(string path)
    {
        try
        {
            return SearchIndexStore.Identify(path);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The index is complete: with the setting on, every source file whose pages are all indexed is stored.</summary>
    private void StoreIndex()
    {
        if (!CacheIndexOnDisk || IsDisposed)
        {
            return;
        }

        var store = new SearchIndexStore(IndexStoreFolder);
        foreach (var source in Sources.All)
        {
            if (!_sourceFiles.TryGetValue(source.Id, out var file))
            {
                continue;
            }

            var pages = new Dictionary<int, SearchablePageText>();
            for (var i = 0; i < source.Document.PageCount; i++)
            {
                if (SearchIndex.TryGet(new PageRef(source.Id, i), out var text, out var provisional) && !provisional)
                {
                    pages[i] = text;
                }
            }

            // Only complete documents with final texts: pages deleted from an inserted file were never indexed, and a
            // provisional text (OCR not done) is never stored.
            if (pages.Count == source.Document.PageCount && store.Save(file.Path, file.Size, file.Time, pages, Lifetime))
            {
                AppLog.Info(LogCategory.Document, $"search index {System.IO.Path.GetFileName(file.Path)}: {pages.Count} pages stored on disk");
            }
        }
    }

    /// <summary>Worker thread: a page text loaded for the view also fills the index (cheap: no extraction).</summary>
    private void AddToIndex(PageRef page, PageText text)
    {
        if (!IsDisposed && !SearchIndex.Contains(page))
        {
            SearchIndex.Add(page, SearchablePageText.Build(page.SourcePageIndex, text));
        }
    }

    // ---------------------------------------------------------------- forms

    private readonly ConcurrentDictionary<int, FormModel> _formModels = new();
    private readonly ConcurrentDictionary<int, Task> _formLoads = new();
    private bool _highlightFormFields = true;

    /// <summary>Raised on a worker thread when the form fields of a source were read.</summary>
    public event Action<FormModel>? FormModelLoaded;

    /// <summary>Raised on the UI thread when the field highlight was switched (tiles of form pages change).</summary>
    public event EventHandler? FormDisplayChanged;

    /// <summary>Form fields are drawn with a light blue background (part of the tile key of pages of form documents).</summary>
    public bool HighlightFormFields
    {
        get => Volatile.Read(ref _highlightFormFields);
        set
        {
            if (value != HighlightFormFields)
            {
                Volatile.Write(ref _highlightFormFields, value);
                FormDisplayChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>Completes when the form fields of all sources are read (saving needs them to decide how to write forms).</summary>
    public Task WhenFormModelsLoadedAsync() => Task.WhenAll(_formLoads.Values);

    /// <summary>The form model of a source, or null while it is being read (or the source has no form). Any thread.</summary>
    public FormModel? FormOf(int sourceId) => _formModels.GetValueOrDefault(sourceId);

    /// <summary>Form models read so far (sources with a form).</summary>
    public IEnumerable<FormModel> FormModels => _formModels.Values;

    /// <summary>The form widgets on a displayed page (empty while the model loads). Any thread.</summary>
    public IReadOnlyList<FormWidgetRef> FormWidgetsOn(PageRef page) =>
        FormOf(page.SourceId)?.WidgetsOn(page.SourcePageIndex) ?? Array.Empty<FormWidgetRef>();

    /// <summary>Reads the form fields of a new source in the background (documents with an /AcroForm only).</summary>
    private void LoadFormModel(PdfSource source)
    {
        if (!source.Document.HasForm && source.Document.FormKind == FormKind.None)
        {
            return;
        }

        var token = Lifetime;
        _formLoads[source.Id] = Task.Run(() =>
        {
            try
            {
                var sw = Stopwatch.StartNew();
                var model = source.Document.ReadFormModel(source.Id, token);
                _formModels[source.Id] = model;
                AppLog.Info(LogCategory.Document, $"forms: {source.DisplayName}: {model.Kind}, {model.Fields.Count} fields, {model.Fields.Sum(f => f.Widgets.Count)} widgets read in {sw.ElapsedMilliseconds} ms");
                FormModelLoaded?.Invoke(model);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                // Document closed while reading.
            }
            catch (InvalidOperationException ex)
            {
                AppLog.Warning(LogCategory.Exception, $"forms: {source.DisplayName}: fields could not be read: {ex.Message}");
            }
        }, token);
    }

    /// <summary>
    /// Everything besides the PDF content that is rendered into a page's tiles and thumbnails: highlights, form values,
    /// field highlight (<see cref="RenderRevision"/>, part of <see cref="TileKey"/> and <see cref="ThumbnailKey"/>). Any thread.
    /// </summary>
    public long TileRevision(PageRef page) => TileRevision(page, Model.GetAnnotations(page), Model.FormValues);

    private long TileRevision(PageRef page, PageAnnotations annotations, FormFieldValueStore forms)
    {
        var source = Sources.Contains(page.SourceId) ? Sources.Get(page.SourceId).Document : null;
        var hasForm = source?.HasForm == true;
        var formRevision = hasForm ? forms.PageRevision(FormOf(page.SourceId), page.SourcePageIndex) : 0;
        return RenderRevision.Combine(annotations.HighlightRevision, formRevision, hasForm && HighlightFormFields);
    }

    /// <summary>Raised on a worker thread when a tile was rendered and cached.</summary>
    public event Action<TileKey>? TileReady;

    /// <summary>Raised on a worker thread when the text of a page was loaded.</summary>
    public event Action<PageText>? TextLoaded;

    /// <summary>Raised on a worker thread when the links of a source page were loaded (J4.1; handlers only post).</summary>
    public event Action<PageRef>? LinksLoaded;

    /// <summary>Raised on a worker thread when a thumbnail was rendered (or failed: then it is not in the cache).</summary>
    public event Action<ThumbnailKey>? ThumbnailReady;

    /// <summary>
    /// Raised on a worker thread (under the PDFium lock: handlers only post) when a page's highlights/ink were read from
    /// its file, and when a tile or thumbnail was rendered for an outdated highlight revision: views request again.
    /// </summary>
    public event Action<PageRef>? AnnotationsImported;

    /// <summary>Raised (on the thread of the change, the UI thread) after the page list changed.</summary>
    public event EventHandler<PageListChangedEventArgs>? PagesChanged;

    /// <summary>Identifies this document in drag and drop data (pages dropped into another document arrive as a file).</summary>
    public string Token { get; } = Guid.NewGuid().ToString("N");

    public PdfiumSources Sources { get; }

    /// <summary>The caches shared with all other documents.</summary>
    public ViewerResources Resources { get; }

    /// <summary>The form hint bar was closed for this document (per document, not per window).</summary>
    public bool FormBannerClosed { get; set; }

    /// <summary>The notice "Formular eingebrannt" was shown once for this document.</summary>
    public bool FlattenNoticeShown { get; set; }

    public int PageCount => _pageSizes.Length;

    /// <summary>Display sizes of the displayed pages (derived from <see cref="Model"/>; replaced on every change).</summary>
    public IReadOnlyList<SizeD> PageSizes => Volatile.Read(ref _pageSizes);

    public TileCache<BitmapSource> Tiles { get; }
    public TileScheduler<BitmapSource> Scheduler { get; }

    /// <summary>Page texts keyed by source page.</summary>
    public PageTextCache TextCache { get; }

    /// <summary>Page texts addressed by displayed page index.</summary>
    public IndexedText Text { get; }

    /// <summary>
    /// Links of the source pages (J4.1): small LRU cache of this document, keyed by source page, loaded lazily in the
    /// background over PDFium (<see cref="PdfiumSources"/> as <see cref="IPageLinkProvider"/>).
    /// </summary>
    public PageLinkCache Links { get; }

    /// <summary>Sidebar thumbnails: own byte budget, own low-priority scheduler (waits for main view tiles).</summary>
    public ThumbnailCache<BitmapSource> ThumbnailCache { get; }

    public ThumbnailScheduler<BitmapSource> ThumbnailScheduler { get; }
    public PerfCounters Perf { get; } = new();

    /// <summary>Source page of a displayed page.</summary>
    public PageRef PageAt(int index) => Model.Pages[index];

    public bool IsFailed(TileKey key) => _failedTiles.ContainsKey(key);

    public int FailedTileCount => _failedTiles.Count;

    /// <summary>Thumbnails that failed are not requested again (the cell keeps its placeholder).</summary>
    public bool IsThumbnailFailed(ThumbnailKey key) => _failedThumbnails.ContainsKey(key);

    // ---------------------------------------------------------------- outline (L5)

    private Task<DocumentOutline>? _outline;
    private int _outlineSource = -1;

    /// <summary>
    /// The outline (bookmarks) of the document's file, read once in the background (<see cref="ISourceDocument.ReadOutline"/>)
    /// and again after saving replaced the file. Empty for documents without file or without bookmarks. UI thread.
    /// </summary>
    public Task<DocumentOutline> GetOutlineAsync()
    {
        var source = Sources.All.FirstOrDefault(s => s.FilePath is { } p && string.Equals(p, FilePath, StringComparison.OrdinalIgnoreCase))
            ?? Sources.All.FirstOrDefault();
        if (source is null || IsDisposed)
        {
            return Task.FromResult(DocumentOutline.Empty(-1));
        }

        if (_outline is null or { IsFaulted: true } || _outlineSource != source.Id)
        {
            _outlineSource = source.Id;
            var token = Lifetime;
            var document = source.Document;
            var id = source.Id;
            _outline = Task.Run(() => document.ReadOutline(id, token), token);
        }

        return _outline;
    }

    /// <summary>
    /// Reads the annotations of a page that was never shown, when rendering leaves time for it (list of all comments, decision 188). Ends
    /// with <see cref="OperationCanceledException"/>, <see cref="DocumentUnavailableException"/> or <see cref="ObjectDisposedException"/>
    /// if the document is left, lost its worker or was closed.
    /// </summary>
    public async Task ReadAnnotationsAsync(PageRef page, CancellationToken cancellationToken)
    {
        await Resources.RenderGate.WaitForTurnAsync(cancellationToken);
        var sources = Sources;
        await Task.Run(() => sources.ReadAnnotations(page, cancellationToken), cancellationToken);
    }

    /// <summary>The outline if it is read already (null while loading or after an error).</summary>
    public DocumentOutline? LoadedOutline => _outline is { IsCompletedSuccessfully: true } t && Sources.All.Any(s => s.Id == _outlineSource) ? t.Result : null;

    /// <summary>The document of the session's file (the source read from <see cref="DocumentSessionBase.FilePath"/>), if any.</summary>
    public ISourceDocument? FileDocument => Sources.All.FirstOrDefault(s => s.FilePath is { } p && string.Equals(p, FilePath, StringComparison.OrdinalIgnoreCase))?.Document;

    /// <summary>The document's file is password protected (L4): "Passwortschutz entfernen" applies, Ctrl+S would lose it.</summary>
    public bool IsEncrypted => FileDocument?.IsEncrypted == true;

    /// <summary>
    /// The protection of what this document writes (decision 113): combined from all its sources with the conservative
    /// rule of <see cref="ProtectionState.Of"/> (protected if the file or any inserted source is encrypted).
    /// </summary>
    public ProtectionState Protection => ProtectionState.Of(Sources.All.Select(s => new SourceProtection(
        IsMainSource(s), s.Document.IsEncrypted, s.Document.HasOwnerRights, s.Document.HasOpenPassword)));

    /// <summary>
    /// The password the document's file was opened with, to save it protected again (decision 114); null if the file is
    /// not encrypted or was opened without a password. Memory only: never log or store it.
    /// </summary>
    internal string? ProtectionPassword => FileDocument is { IsEncrypted: true, HasOpenPassword: true } document ? document.OpenPassword : null;

    /// <summary>The file was opened with a password longer than 127 bytes, which is not used to encrypt (decision 131).</summary>
    internal bool OpenPasswordTooLong => FileDocument is { IsEncrypted: true, OpenPasswordTooLong: true };

    private bool IsMainSource(PdfSource source) => source.FilePath is { } p && string.Equals(p, FilePath, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// After saving: the saved file becomes the only source, the page list is reset to its pages (history cleared,
    /// clean). Page i of the saved file looks exactly like the former page i (its rotation is now part of the file),
    /// so cached tiles, thumbnails and texts are carried over to the new keys: nothing visible is rendered again.
    /// The former sources are closed.
    /// </summary>
    public void ReplaceWithSaved(ISourceDocument saved, string filePath)
    {
        var oldPages = Model.Pages;
        var oldSources = Sources.All.Select(s => s.Id).ToList();

        // The saved file holds the annotations now. Pages that show some take them over right away (usually already done
        // in the background by the caller); otherwise a page whose tiles are all carried over would never be loaded and
        // its strokes would disappear from the view.
        var oldRevisions = oldPages.Select(TileRevision).ToArray();
        if (saved.PageCount == oldPages.Count)
        {
            for (var i = 0; i < oldPages.Count; i++)
            {
                if (Model.GetAnnotations(oldPages[i]).Count > 0)
                {
                    saved.GetImportedAnnotations(i);
                }
            }
        }

        var source = Sources.Add(saved, System.IO.Path.GetFileName(filePath), filePath);
        var newPages = Sources.PagesOf(source.Id);
        if (newPages.Count == oldPages.Count)
        {
            // New revisions: highlights as taken over from the file, form values as in the file (no edits yet). A page whose
            // form was flattened (or that got a form) looks different around its widgets: its tiles are not carried over.
            var newRevisions = new long?[newPages.Count];
            for (var i = 0; i < newPages.Count; i++)
            {
                var hadForm = Sources.Contains(oldPages[i].SourceId) && Sources.Get(oldPages[i].SourceId).Document.HasForm;
                var highlights = saved.TryGetImportedAnnotations(i)?.HighlightRevision ?? 0;
                newRevisions[i] = hadForm == saved.HasForm ? RenderRevision.Combine(highlights, 0, saved.HasForm && HighlightFormFields) : null;
            }

            CarryOverCaches(oldPages, newPages, oldRevisions, newRevisions);
        }

        FilePath = filePath;
        HasFile = true;
        Model.Reset(newPages);
        foreach (var id in oldSources)
        {
            Resources.RemoveSource(id);
            Links.RemoveSource(id);
            SearchIndex.RemoveSource(id);
            LayerTextCache.RemoveSource(id);
            _formModels.TryRemove(id, out _);
            Sources.Remove(id);
        }
    }

    /// <summary>
    /// Transfers cached tiles, thumbnails and texts from the former page keys to the saved file's pages. Tiles and
    /// thumbnails carry the highlights multiplied in: only those of the page's current highlight state are carried, and
    /// they get the revision of the highlights the saved page took over from the file (same content, new revision).
    /// </summary>
    private void CarryOverCaches(IReadOnlyList<PageRef> oldPages, IReadOnlyList<PageRef> newPages, long[] oldRevisions, long?[] newRevisions)
    {
        var map = new Dictionary<PageRef, List<(PageRef Page, long Revision)>>();
        var currentRevision = new Dictionary<PageRef, long>();
        for (var i = 0; i < oldPages.Count; i++)
        {
            // Text is in page coordinates: a page saved with an additional rotation has a new /Rotate, so its text
            // differs and is loaded again; unrotated pages keep theirs.
            if (oldPages[i].Rotation == 0)
            {
                TextCache.Alias(oldPages[i], newPages[i]);
                SearchIndex.Alias(oldPages[i], newPages[i]);
            }

            if (newRevisions[i] is not { } newRevision)
            {
                continue;
            }

            if (!map.TryGetValue(oldPages[i], out var targets))
            {
                map[oldPages[i]] = targets = new List<(PageRef, long)>();
            }

            targets.Add((newPages[i], newRevision));
            currentRevision[oldPages[i]] = oldRevisions[i];
        }

        // Least recently used first, so the most recently used entries stay the most recent ones.
        foreach (var key in Tiles.GetKeysByRecency().Reverse())
        {
            if (map.TryGetValue(key.Page, out var targets) && key.AnnotationRevision == currentRevision[key.Page] && Tiles.TryPeek(key, out var bitmap))
            {
                foreach (var (page, revision) in targets)
                {
                    Tiles.Add(key with { Page = page, AnnotationRevision = revision }, bitmap, (long)bitmap.PixelWidth * bitmap.PixelHeight * 4);
                }
            }
        }

        foreach (var key in ThumbnailCache.GetKeysByRecency().Reverse())
        {
            if (map.TryGetValue(key.Page, out var targets) && key.AnnotationRevision == currentRevision[key.Page] && ThumbnailCache.TryPeek(key, out var bitmap))
            {
                foreach (var (page, revision) in targets)
                {
                    ThumbnailCache.Add(key with { Page = page, AnnotationRevision = revision }, bitmap, key.ByteSize);
                }
            }
        }
    }

    /// <summary>
    /// The document's tab was left: its render, thumbnail and text jobs are canceled (the active document gets the
    /// workers). Cached entries stay, so switching back shows them at once; the view requests what is missing.
    /// </summary>
    public void Deactivate()
    {
        if (IsDisposed)
        {
            return;
        }

        Scheduler.CancelAll();
        ThumbnailScheduler.CancelAll();
        TextCache.CancelLoads();
        Links.CancelLoads();
        LayerTextCache.CancelLoads();
        Indexer.Pause(); // the active document is indexed first; this one continues when it is shown again

        // Parsed pages held open for rendering are released (they reopen in a few ms when the tab is shown again);
        // the PDFium lock may wait for a render in flight, so this runs in the background.
        var sources = Sources;
        BackgroundTasks.Run(() =>
        {
            try
            {
                sources.ReleaseOpenPages();
            }
            catch (ObjectDisposedException)
            {
                // Closed meanwhile.
            }
        }, "release open pages");
    }

    /// <summary>The document's tab is shown (again): its background index continues.</summary>
    public void Activate()
    {
        if (!IsDisposed)
        {
            Indexer.Resume();
        }
    }

    /// <summary>Source ids of this document (tests: none may remain in the shared caches after closing).</summary>
    public IReadOnlyList<int> SourceIds => Sources.All.Select(s => s.Id).ToList();

    /// <summary>
    /// Ends the session (called exactly once, after the base class canceled the lifetime token and with it every
    /// operation): stops the jobs, closes the source documents off the UI thread and removes the session's entries
    /// from the shared caches.
    /// </summary>
    protected override void DisposeCore()
    {
        LogSummary();
        Model.Changed -= OnModelChanged;
        Indexer.Dispose();
        _renderGateRegistration.Dispose();
        TextCache.Loaded -= AddToIndex;
        Scheduler.Dispose();
        TextCache.Dispose();
        Links.Dispose();
        LayerTextCache.Dispose();
        SearchIndex.Clear();
        ThumbnailScheduler.Dispose();
        Documents.DragExportCleanup.SessionClosed(Token); // its drag exports go now, not at exit (decision 115)
        var ids = SourceIds;
        foreach (var id in ids)
        {
            Resources.RemoveSource(id);
        }

        // Closing takes the PDFium lock and may wait for a render in flight: do it off the UI thread. A render that
        // was still running finds the session disposed and caches nothing; the second sweep is only a safety net.
        var sources = Sources;
        var resources = Resources;
        BackgroundTasks.Run(() =>
        {
            sources.Dispose();
            foreach (var id in ids)
            {
                resources.RemoveSource(id);
            }
        }, "close sources");
    }

    private void OnModelChanged(object? sender, PageListChangedEventArgs e)
    {
        var pages = Model.Pages;
        var sizes = new SizeD[pages.Count];
        for (var i = 0; i < sizes.Length; i++)
        {
            sizes[i] = Sources.GetPageSize(pages[i]);
        }

        Volatile.Write(ref _pageSizes, sizes);
        Indexer.SetPages(pages);
        PagesChanged?.Invoke(this, e);
    }

    /// <summary>
    /// Managed annotations for saving and exporting, for the store snapshot taken when the operation started (pages
    /// edited later are not part of it); null for pages whose annotations were never taken over.
    /// </summary>
    public Func<PageRef, PageAnnotations?> AnnotationsForExport()
    {
        var store = Model.Annotations;
        return page => Model.GetManagedAnnotations(store, page);
    }

    /// <summary>
    /// Everything a save or export writes besides the pages, as one snapshot: managed annotations, form values and the
    /// form models (decision 43). Call <see cref="WhenFormModelsLoadedAsync"/> first.
    /// </summary>
    public AssembleOptions ExportOptions(bool flattenForms) =>
        new(AnnotationsForExport(), Model.FormValues, FormOf, flattenForms);

    /// <summary>
    /// Worker thread: the state a tile or thumbnail with this revision must show (highlights, form values), taken once.
    /// The revision must match the current one; otherwise the request is outdated (highlights or form values changed, or
    /// the file's annotations were just read while loading the page) and the result would be cached under a wrong key.
    /// </summary>
    private (PageAnnotations Annotations, FormRenderState? Forms) RenderStateFor(PageRef page, long revision)
    {
        var annotations = Model.GetAnnotations(page);
        var forms = Model.FormValues;
        if (TileRevision(page, annotations, forms) != revision)
        {
            throw new StaleAnnotationsException();
        }

        var hasForm = Sources.Get(page.SourceId).Document.HasForm;
        return (annotations, hasForm ? new FormRenderState(page.SourceId, forms, RenderRevision.Split(revision).FieldHighlight) : null);
    }

    /// <summary>Worker thread: multiplies the page's highlights into a rendered tile or thumbnail (<see cref="HighlightCompositor"/>).</summary>
    private void ApplyHighlights(PixelBuffer buffer, PageRef page, PageAnnotations annotations, RectD sourceRect)
    {
        if (annotations.HighlightRevision == 0)
        {
            return;
        }

        var unrotated = Sources.GetPageSize(AnnotationStore.Key(page));
        var transform = HighlightCompositor.TileTransform(unrotated, page.Rotation, sourceRect, buffer.Width / sourceRect.Width);
        HighlightCompositor.Apply(buffer, transform, annotations.Highlights);
    }

    /// <summary>A render request whose highlight revision is outdated; not an error, the view requests again.</summary>
    private sealed class StaleAnnotationsException : Exception
    {
        public StaleAnnotationsException()
            : base("Highlight revision changed while rendering.")
        {
        }
    }

    // Worker thread. PDFium renders into a pooled byte buffer; the WPF bitmap is created and frozen here,
    // so the UI thread only ever draws finished, frozen bitmaps.
    private BitmapSource RenderTile(TileSpec spec, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var (annotations, forms) = RenderStateFor(spec.Key.Page, spec.Key.AnnotationRevision);
        using var buffer = Sources.RenderTile(spec.Key.Page, spec.SourceRect, spec.PixelWidth, spec.PixelHeight, forms, ct);
        ApplyHighlights(buffer, spec.Key.Page, annotations, spec.SourceRect);
        ct.ThrowIfCancellationRequested();
        var bitmap = FrozenBitmap.From(buffer);
        Perf.RecordTileRendered(sw.Elapsed);
        if (Perf.TilesRendered == 1)
        {
            AppLog.Info(LogCategory.General, $"perf: first tile after {Perf.TimeToFirstTile?.TotalMilliseconds:F0} ms ({spec.Key}, {sw.Elapsed.TotalMilliseconds:F1} ms render)");
        }

        return bitmap;
    }

    private void OnTileRendered(TileKey key, BitmapSource bitmap)
    {
        if (IsDisposed)
        {
            return; // closed meanwhile: nothing of it may stay in the shared cache
        }

        Tiles.Add(key, bitmap, (long)bitmap.PixelWidth * bitmap.PixelHeight * 4);
        TileReady?.Invoke(key);
        if (!Indexer.IsStarted)
        {
            StartIndexing(); // the first page is shown: index the document in the background (decision 70)
        }
    }

    private void OnTileFailed(TileKey key, Exception error)
    {
        if (error is StaleAnnotationsException)
        {
            AnnotationsImported?.Invoke(key.Page); // the views request the tile again with the current revision
            return;
        }

        if (error is ObjectDisposedException or DocumentUnavailableException)
        {
            return; // closed, or waiting for "Neu laden": nothing is wrong with the tile
        }

        _failedTiles.TryAdd(key, 0);
        AppLog.Warning(LogCategory.Exception, $"Tile {key} failed: {error.Message}");
        TileReady?.Invoke(key);
    }

    // Worker thread: the whole page at thumbnail resolution, converted and frozen off the UI thread.
    private BitmapSource RenderThumbnail(ThumbnailKey key, CancellationToken ct)
    {
        var size = Sources.GetPageSize(key.Page);
        var (annotations, forms) = RenderStateFor(key.Page, key.AnnotationRevision);
        using var buffer = Sources.RenderTile(key.Page, new RectD(0, 0, size.Width, size.Height), key.PixelWidth, key.PixelHeight, forms, ct, WorkPriority.Thumbnail);
        ApplyHighlights(buffer, key.Page, annotations, new RectD(0, 0, size.Width, size.Height));
        ct.ThrowIfCancellationRequested();
        var bitmap = FrozenBitmap.From(buffer);
        return bitmap;
    }

    /// <summary>
    /// Worker thread: the whole page for the print preview (decision 53), through the same render path as tiles and
    /// thumbnails (PDFium, form values, multiplied highlights), but as the printer sees it: never with the field
    /// highlight, annotations by their print flag, and without any annotation or field if <paramref name="annotations"/>
    /// is off. Ink and text boxes are not part of the bitmap; the preview draws them as vectors on top
    /// (<see cref="Printing.PrintPreviewRenderer"/>). The caller disposes the buffer.
    /// </summary>
    public PixelBuffer RenderPrintPreview(PageRef page, int pixelWidth, int pixelHeight, bool annotations, CancellationToken ct)
    {
        var size = Sources.GetPageSize(page);
        var whole = new RectD(0, 0, size.Width, size.Height);
        if (!annotations)
        {
            return Sources.RenderTile(page, whole, pixelWidth, pixelHeight, null, TileRenderMode.PrintWithoutAnnotations, ct);
        }

        var pageAnnotations = Model.GetAnnotations(page);
        var forms = Sources.Get(page.SourceId).Document.HasForm ? new FormRenderState(page.SourceId, Model.FormValues, HighlightFields: false) : null;
        var buffer = Sources.RenderTile(page, whole, pixelWidth, pixelHeight, forms, TileRenderMode.Print, ct);
        try
        {
            ApplyHighlights(buffer, page, pageAnnotations, whole);
            return buffer;
        }
        catch
        {
            buffer.Dispose();
            throw;
        }
    }

    private void OnThumbnailRendered(ThumbnailKey key, BitmapSource bitmap)
    {
        if (IsDisposed)
        {
            return;
        }

        ThumbnailCache.Add(key, bitmap, key.ByteSize);
        ThumbnailReady?.Invoke(key);
    }

    private void OnThumbnailFailed(ThumbnailKey key, Exception error)
    {
        if (error is StaleAnnotationsException)
        {
            AnnotationsImported?.Invoke(key.Page);
            return;
        }

        if (error is ObjectDisposedException or DocumentUnavailableException)
        {
            return;
        }

        _failedThumbnails.TryAdd(key, 0);
        AppLog.Warning(LogCategory.Exception, $"{key} failed: {error.Message}");
        ThumbnailReady?.Invoke(key);
    }

    private void LogSummary()
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        AppLog.Info(LogCategory.Document, string.Create(inv,
            $"perf summary {System.IO.Path.GetFileName(FilePath)}: tiles rendered {Perf.TilesRendered} (avg {Perf.AverageTileRenderMilliseconds:F1} ms), " +
            $"first tile {Perf.TimeToFirstTile?.TotalMilliseconds:F0} ms, cache hit rate {Tiles.HitRate:P1}, evictions {Tiles.Evictions}, " +
            $"jobs completed {Scheduler.CompletedCount} canceled {Scheduler.CanceledCount} failed {Scheduler.FailedCount}, " +
            $"text pages {TextCache.LoadCount} (avg {TextCache.AverageLoadMilliseconds:F1} ms), hit tests {Perf.HitTests} (avg {Perf.AverageHitTestMicroseconds:F1} µs), " +
            $"thumbnails {ThumbnailScheduler.CompletedCount} (canceled {ThumbnailScheduler.CanceledCount}), max frame {Perf.MaxFrameMilliseconds:F2} ms"));
    }

    /// <summary>
    /// Page texts addressed by displayed page index (what views, selection and search work with); resolves the
    /// index to its <see cref="PageRef"/> and uses the shared <see cref="PageTextCache"/>.
    /// </summary>
    public sealed class IndexedText
    {
        private readonly DocumentSession _session;

        internal IndexedText(DocumentSession session) => _session = session;

        public int Count => _session.TextCache.Count;

        public double AverageLoadMilliseconds => _session.TextCache.AverageLoadMilliseconds;

        public double HitRate => _session.TextCache.HitRate;

        public bool TryGet(int page, out PageText text)
        {
            var pages = _session.Model.Pages;
            if (page < 0 || page >= pages.Count)
            {
                text = PageText.Empty(page);
                return false;
            }

            return _session.TextCache.TryGet(pages[page], out text);
        }

        public void Request(int page, double priority = 0)
        {
            var pages = _session.Model.Pages;
            if (page >= 0 && page < pages.Count)
            {
                _session.TextCache.Request(pages[page], priority);
            }
        }

        public Task<PageText> GetAsync(int page, CancellationToken cancellationToken = default)
        {
            var pages = _session.Model.Pages;
            return page >= 0 && page < pages.Count
                ? _session.TextCache.GetAsync(pages[page], cancellationToken)
                : Task.FromResult(PageText.Empty(page));
        }

        public void SetWanted(IEnumerable<(int Page, double Priority)> pages)
        {
            var list = _session.Model.Pages;
            _session.TextCache.SetWanted(pages.Where(p => p.Page >= 0 && p.Page < list.Count).Select(p => (list[p.Page], p.Priority)));
        }
    }

    /// <summary>Logs the text extraction time of every page.</summary>
    private sealed class TimedTextProvider(IPageTextProvider inner) : IPageTextProvider
    {
        public PageText GetPageText(PageRef page, CancellationToken cancellationToken)
        {
            var sw = Stopwatch.StartNew();
            var text = inner.GetPageText(page, cancellationToken);
            AppLog.Info(LogCategory.General, string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"perf: text {page}: {text.Length} chars, {text.Lines.Count} lines, {sw.Elapsed.TotalMilliseconds:F1} ms"));
            return text;
        }
    }
}
