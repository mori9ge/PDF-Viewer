using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using PdfViewer.App.Documents;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Security;
using PdfViewer.Core.Settings;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>
/// Files from outside (phase O1, decision 100). What happens is decided by <see cref="DropRouter"/> (Core) from the
/// area under the pointer: dropped onto the sidebar (thumbnails, its header or the table of contents) they are inserted
/// at the marker into the active document (never a new tab); dropped onto the main view or the tab bar they open as
/// documents. In the table-of-contents mode the sidebar switches to the thumbnails after a short hover, so the
/// marker can be placed. Ctrl+V inserts files or image data from the clipboard.
/// </summary>
public partial class MainWindow
{
    /// <summary>How long files hover over the table of contents before the sidebar switches to the thumbnails.</summary>
    internal static readonly TimeSpan OutlineSwitchDelay = TimeSpan.FromMilliseconds(400);

    private DispatcherTimer? _outlineSwitchTimer;

    /// <summary>A drag is over the sidebar outside the thumbnails (header, table of contents) right now.</summary>
    private bool _sidebarDragActive;

    private void InitializeDragDrop()
    {
        Thumbnails.FilesDropped += (_, e) => InsertDroppedAsync(e.Items, e.InsertionIndex).Forget("insert dropped files");
        Thumbnails.RouteFiles = files => DropRouter.Route(DropArea.Sidebar, files, CurrentDropContext());
        Thumbnails.DropRefused += (_, hint) => SetStatus(hint);
        Thumbnails.CreateExportFile = CreateDragExportFile;
        Thumbnails.CanExportFile = CanExportDraggedPages;
        Thumbnails.PageDragEnded += DragExportCleanup.DragEnded;
        Thumbnails.EagerExportMaxPages = DragExport.EagerMaxPages;

        // The rest of the sidebar (header, table of contents): the thumbnails handle their own events first.
        SidebarPanel.DragEnter += OnSidebarDragOver;
        SidebarPanel.DragOver += OnSidebarDragOver;
        SidebarPanel.DragLeave += OnSidebarDragLeave;
        SidebarPanel.Drop += OnSidebarDrop;

        DragOver += OnWindowDragOver;
        Drop += OnWindowDrop;
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Paste, (_, _) => PasteAsync().Forget("paste"), (_, e) => e.CanExecute = !IsSaving && ClipboardHasInsertable()));
    }

    /// <summary>The state a drop depends on. No document forbids page changes (decision 100: no usage restrictions).</summary>
    private DropContext CurrentDropContext() => new(
        HasDocument: _session is not null,
        IsBusy: IsSaving,
        IsRestricted: false,
        SidebarShowsOutline: OutlineTree.Visibility == Visibility.Visible,
        OpenTarget: _settings.OpenNewDocumentsIn);

    // ---------------------------------------------------------------- sidebar outside the thumbnails

    private void OnSidebarDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        _sidebarDragActive = true;
        if (ThumbnailScroller.Visibility == Visibility.Visible)
        {
            // Header above the thumbnails: the marker goes to the first visible slot, the list scrolls up.
            Thumbnails.UpdateDrop(e);
            return;
        }

        var decision = DropRouter.Route(DropArea.Sidebar, DroppedData.Peek(e.Data), CurrentDropContext());
        e.Effects = decision.IsAllowed ? DragDropEffects.Copy : DragDropEffects.None;
        if (!decision.IsAllowed)
        {
            SetStatus(DropRouter.Hint(decision) ?? string.Empty);
            return;
        }

        if (decision.SwitchToThumbnails)
        {
            StartOutlineSwitch();
        }
    }

    private void OnSidebarDragLeave(object sender, DragEventArgs e)
    {
        // Moving between the header and the list raises Leave and then Over again; the timer checks the flag.
        _sidebarDragActive = false;
        e.Handled = true;
    }

    private void OnSidebarDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        _sidebarDragActive = false;
        _outlineSwitchTimer?.Stop();
        if (ThumbnailScroller.Visibility == Visibility.Visible)
        {
            Thumbnails.UpdateDrop(e);
            e.Effects = Thumbnails.CompleteDrop(e.Data);
            return;
        }

        // Dropped onto the table of contents before it switched: insert after the current page, then show the thumbnails.
        var decision = DropRouter.Route(DropArea.Sidebar, DroppedData.Peek(e.Data), CurrentDropContext());
        if (!decision.IsAllowed)
        {
            e.Effects = DragDropEffects.None;
            return;
        }

        var items = DroppedData.Materialize(e.Data);
        e.Effects = items.IsEmpty ? DragDropEffects.None : DragDropEffects.Copy;
        var index = DefaultInsertIndex();
        SwitchSidebarToThumbnailsForDrop();
        Dispatcher.BeginInvoke(() => InsertDroppedAsync(items, index).Forget("insert dropped files"));
    }

    private void StartOutlineSwitch()
    {
        if (_outlineSwitchTimer is null)
        {
            _outlineSwitchTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = OutlineSwitchDelay };
            _outlineSwitchTimer.Tick += (_, _) =>
            {
                _outlineSwitchTimer.Stop();
                if (_sidebarDragActive)
                {
                    SwitchSidebarToThumbnailsForDrop();
                }
            };
        }

        if (!_outlineSwitchTimer.IsEnabled)
        {
            _outlineSwitchTimer.Start();
        }
    }

    /// <summary>The sidebar shows the thumbnails and stays there (the setting changes like with the switch at its top).</summary>
    private void SwitchSidebarToThumbnailsForDrop()
    {
        if (OutlineTree.Visibility == Visibility.Visible)
        {
            SetSidebarView(SidebarView.Thumbnails);
            AppLog.Info(LogCategory.General, "drop: sidebar switched from the table of contents to the thumbnails");
        }
    }

    /// <summary>Whether a drag over the table of contents is waiting to switch (UI test).</summary>
    internal bool OutlineSwitchPendingForTest => _outlineSwitchTimer?.IsEnabled == true;

    /// <summary>
    /// Image data of a drop or paste becomes a file in the background (checked on its header, never decoded on the UI
    /// thread, decision 109); files are returned as they are. Null (after a warning) if the image data cannot be used.
    /// </summary>
    private async Task<IReadOnlyList<string>?> ResolveDroppedAsync(DroppedItems items, string warningTitle)
    {
        if (items.Image is null)
        {
            return items.Files;
        }

        var (files, error) = await Task.Run(items.Resolve);
        if (error is not null)
        {
            SetStatus("Bild nicht eingefügt");
            ShowWarning(warningTitle, error);
            return null;
        }

        return files;
    }

    /// <summary>Files dropped onto the sidebar: routed again (the state may have changed since the drag), then inserted.</summary>
    private async Task InsertDroppedAsync(DroppedItems items, int index)
    {
        if (await ResolveDroppedAsync(items, "Bild kann nicht eingefügt werden") is not { } files)
        {
            return;
        }

        var decision = DropRouter.Route(DropArea.Sidebar, files, CurrentDropContext());
        if (!decision.IsAllowed)
        {
            SetStatus(DropRouter.Hint(decision) ?? string.Empty);
            return;
        }

        await InsertFilesAsync(files, index);
    }

    // ---------------------------------------------------------------- main view (and the rest of the window)

    private void OnWindowDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (Try(() => e.Data.GetDataPresent(PageDragData.Format)))
        {
            e.Effects = DragDropEffects.None; // pages of this application are not opened by the main view
            return;
        }

        var decision = DropRouter.Route(DropArea.MainView, DroppedData.Peek(e.Data), CurrentDropContext());
        e.Effects = decision.IsAllowed ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnWindowDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (Try(() => e.Data.GetDataPresent(PageDragData.Format)))
        {
            return;
        }

        var items = DroppedData.Materialize(e.Data);
        var decision = DropRouter.Route(DropArea.MainView, items.Names, CurrentDropContext());
        if (!decision.IsAllowed)
        {
            SetStatus(DropRouter.Hint(decision) ?? string.Empty);
            return;
        }

        // Copy, never Move: the source must keep its files. Open after the drop completes so the source is not blocked.
        e.Effects = DragDropEffects.Copy;
        Dispatcher.BeginInvoke(() => OpenDroppedItemsAsync(items, decision).Forget("open dropped files"));
    }

    /// <summary>A drop onto the main view after the drop completed: image data becomes a file first, then it is routed again.</summary>
    private async Task OpenDroppedItemsAsync(DroppedItems items, DropDecision decision)
    {
        if (items.Image is not null)
        {
            if (await ResolveDroppedAsync(items, "Bild kann nicht geöffnet werden") is not { } files)
            {
                return;
            }

            decision = DropRouter.Route(DropArea.MainView, files, CurrentDropContext());
        }

        await OpenDroppedAsync(decision, tabIndex: null);
    }

    /// <summary>Opens what a drop onto the main view or the tab bar decided: PDFs as tabs, images as one new document.</summary>
    private async Task OpenDroppedAsync(DropDecision decision, int? tabIndex)
    {
        if (DropRouter.Hint(decision) is { } hint)
        {
            SetStatus(hint);
        }

        var target = decision.InNewWindow ? OpenNewWindow() : this;
        if (decision.Pdfs.Count > 0)
        {
            await target.OpenFilesHereAsync(decision.Pdfs, tabIndex);
        }

        if (decision.Images.Count > 0)
        {
            await target.OpenImagesAsDocumentAsync(decision.Images);
        }
    }

    /// <summary>Files dropped onto the tab bar: always tabs of this window at the marker.</summary>
    private void OnTabBarFilesDropped(IReadOnlyList<string> files, int index) =>
        OpenDroppedAsync(DropRouter.Route(DropArea.TabBar, files, CurrentDropContext()), index).Forget("open files dropped on the tab bar");

    private static bool Try(Func<bool> read)
    {
        try
        {
            return read();
        }
        catch (COMException)
        {
            return false;
        }
    }

    // ---------------------------------------------------------------- drag source, clipboard

    /// <summary>The window and the drop target wait for a dragged file: a document that hangs its worker must not hold them for long.</summary>
    private static readonly TimeSpan DragExportLimit = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Whether dragged pages are offered as a file (asked when a drag starts, decision 114): unprotected documents always;
    /// protected ones only if the file can be protected without a question (owner rights, password known). Otherwise
    /// the status bar says why and the drag only reorders within the sidebar.
    /// </summary>
    internal bool CanExportDraggedPages()
    {
        if (_session is not { } session)
        {
            return false;
        }

        if (session.IsFormMissing)
        {
            SetStatus("Die Formularfelder des Dokuments sind noch nicht gelesen: Seiten daraus lassen sich gerade nicht als Datei ziehen.");
            return false;
        }

        var state = session.Protection;
        var wanted = ProtectionPolicy.DefaultOutput(state);
        if (ProtectionPolicy.Decide(state, ProtectionOperation.Drag, wanted) != ProtectionVerdict.Blocked)
        {
            return true;
        }

        SetStatus(ProtectionPolicy.BlockedReason(state, ProtectionOperation.Drag, wanted));
        return false;
    }

    /// <summary>
    /// Called (on the UI thread, inside the OLE drag loop) when a drop target first asks for the dragged pages as a
    /// file. Returns null on failure, so the target receives no file instead of an exception. Pages of a protected
    /// document are encrypted with the document's password before anything is written (decisions 114/115).
    /// </summary>
    internal string? CreateDragExportFile(IReadOnlyList<int> indices, IReadOnlyList<PageRef> pages)
    {
        if (_session is not { } session)
        {
            return null;
        }

        try
        {
            var state = session.Protection;
            var verdict = ProtectionPolicy.Decide(state, ProtectionOperation.Drag, ProtectionPolicy.DefaultOutput(state));
            if (verdict == ProtectionVerdict.Blocked)
            {
                SetStatus(ProtectionPolicy.BlockedReason(state, ProtectionOperation.Drag, ProtectionPolicy.DefaultOutput(state)));
                return null;
            }

            var security = OutputSecurity.For(verdict, ProtectionPolicy.IsEncrypted(verdict) ? session.ProtectionPassword : null);
            using var limit = new CancellationTokenSource(DragExportLimit);
            var path = DragExport.Create(session.Sources, pages, indices, session.FilePath, options: session.ExportOptions(_settings.FlattenFormsOnSave), security: security, cancellationToken: limit.Token);
            DragExportCleanup.Register(session.Token, path);
            return path;
        }
        catch (OperationCanceledException)
        {
            SetStatus("Die Seiten ließen sich nicht schnell genug als Datei bereitstellen. Bitte „Seiten extrahieren“ verwenden.");
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ObjectDisposedException)
        {
            AppLog.Error("drag export failed", ex);
            SetStatus($"Seiten konnten nicht als Datei bereitgestellt werden: {ex.Message}");
            return null;
        }
    }

    /// <summary>Never opens the clipboard: CanExecute runs on every requery (<see cref="ClipboardProbe"/>).</summary>
    private static bool ClipboardHasInsertable() => ClipboardProbe.HasInsertable();

    /// <summary>Ctrl+V: files from the clipboard, or an image (saved as PNG in the app's temp folder).</summary>
    private async Task PasteAsync()
    {
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                await InsertFilesAsync(Clipboard.GetFileDropList().Cast<string>().ToList(), DefaultInsertIndex());
                return;
            }

            await PasteImageAsync(Clipboard.GetDataObject());
        }
        catch (Exception ex) when (ex is COMException or IOException or ExternalException)
        {
            AppLog.Warning(LogCategory.Exception, $"paste failed: {ex.Message}");
            SetStatus("Zwischenablage konnte nicht gelesen werden");
        }
    }

    /// <summary>
    /// Image data of the clipboard (decision 109): copied here as offered (PNG or DIB), never decoded on the UI thread;
    /// the size check and writing the temp file run in the background, decoding later in the import. The UI test passes
    /// its own data object instead of the clipboard.
    /// </summary>
    internal async Task PasteImageAsync(IDataObject? data)
    {
        if (data is null || RawImageData.Read(data, "Zwischenablage") is not { } image)
        {
            return;
        }

        var index = DefaultInsertIndex();
        if (await ResolveDroppedAsync(new DroppedItems(Array.Empty<string>(), image), "Bild kann nicht eingefügt werden") is { } files)
        {
            await InsertFilesAsync(files, index);
        }
    }
}
