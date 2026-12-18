namespace PdfViewer.Core.Sessions;

/// <summary>
/// The ordered tabs of one window and the active one (decision 60). Opens documents (a file that is already open in
/// this window is activated instead of opened twice), activates, moves and closes tabs, and asks about unsaved changes
/// and running operations through <see cref="IDialogService"/>. Sessions are not bound to the window: <see cref="Detach"/>
/// hands one out without disposing it, <see cref="Attach"/> takes one in at a position (dragging a tab into another
/// window, decision 85).
/// <para>
/// Rules: closing the active tab activates its right neighbor, else its left one, else nothing (empty state). Closing
/// a tab with changes asks Save / Don't save / Cancel; Cancel, or a save that fails or is canceled, stops the whole
/// operation (tabs already closed by "close all" stay closed, the others stay open). A running save, export or print
/// is never cut off silently: the user is asked, then it is canceled and awaited. Every closed session is disposed
/// exactly once, after the UI was moved to another session (<see cref="ActiveSessionChanged"/>).
/// </para>
/// UI thread only; the async operations continue on the caller's context.
/// </summary>
public sealed class TabManager<TSession>
    where TSession : class, ITabSession
{
    private readonly List<DocumentTab<TSession>> _tabs = new();
    private readonly ITabSessionFactory<TSession> _factory;
    private readonly IDialogService _dialogs;
    private DocumentTab<TSession>? _active;
    private TSession? _activeSession;

    public TabManager(ITabSessionFactory<TSession> factory, IDialogService dialogs)
    {
        _factory = factory;
        _dialogs = dialogs;
    }

    /// <summary>Tabs were added, removed or moved.</summary>
    public event EventHandler? TabsChanged;

    /// <summary>Another tab became active (or none).</summary>
    public event EventHandler<ActiveChangedEventArgs<DocumentTab<TSession>>>? ActiveTabChanged;

    /// <summary>
    /// The active document changed: another tab was activated, the active tab finished loading, or it was closed. Raised
    /// before a closed session is disposed, so views can unbind it.
    /// </summary>
    public event EventHandler<ActiveChangedEventArgs<TSession>>? ActiveSessionChanged;

    /// <summary>A tab finished loading or its name, dirty or busy state changed.</summary>
    public event EventHandler<DocumentTab<TSession>>? TabStateChanged;

    /// <summary>Before a tab is closed for good, also while it was still loading: its session can no longer be shown afterwards.</summary>
    public event EventHandler<DocumentTab<TSession>>? TabClosing;

    /// <summary>
    /// All tabs went to another window (<see cref="TransferAllTo"/>, decision 88): this window is empty and should close,
    /// without questions (nothing is left to ask about) and without disposing anything (the sessions live on there).
    /// </summary>
    public event EventHandler? CloseRequested;

    /// <summary>The window closed its tabs for good (<see cref="CloseWindowAsync"/>): no block of tabs is taken in any more.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Activate a changed tab before asking about it, so the user sees which document is meant.</summary>
    public bool ActivateBeforePrompt { get; set; } = true;

    public IReadOnlyList<DocumentTab<TSession>> Tabs => _tabs;

    public int Count => _tabs.Count;

    public DocumentTab<TSession>? ActiveTab => _active;

    public int ActiveIndex => _active is null ? -1 : _tabs.IndexOf(_active);

    /// <summary>Session of the active tab; null without tabs or while the active tab is loading.</summary>
    public TSession? ActiveSession => _active?.Session;

    /// <summary>Sessions of all loaded tabs, in tab order.</summary>
    public IEnumerable<TSession> Sessions => _tabs.Select(t => t.Session).OfType<TSession>();

    /// <summary>The tab showing <paramref name="path"/> (after normalization), or null.</summary>
    public DocumentTab<TSession>? Find(string? path)
    {
        var key = SessionPath.Normalize(path);
        return key is null ? null : _tabs.Find(t => t.Key is { } k && SessionPath.Comparer.Equals(k, key));
    }

    public DocumentTab<TSession>? FindTab(TSession session) => _tabs.Find(t => ReferenceEquals(t.Session, session));

    // ---------------------------------------------------------------- open, add

    /// <summary>
    /// Opens a file in a new tab (inserted at <paramref name="index"/>, default: at the end) and activates it. The tab
    /// appears at once with a loading state; the document is opened by the factory. A file already open in this window
    /// is activated instead. Errors are shown through <see cref="IDialogService.ShowOpenError"/>; the failed tab
    /// disappears and the tab active before becomes active again. Returns the tab, or null if nothing was opened.
    /// </summary>
    public async Task<DocumentTab<TSession>?> OpenAsync(string path, int? index = null, bool activate = true)
    {
        var key = SessionPath.Normalize(path);
        if (key is null)
        {
            _dialogs.ShowOpenError(path, "Der Dateipfad ist ungültig.");
            return null;
        }

        if (Find(key) is { } existing)
        {
            if (activate)
            {
                Activate(existing);
            }

            return existing;
        }

        var tab = new DocumentTab<TSession>(key, null) { OpenedFrom = _active };
        using var cts = new CancellationTokenSource();
        tab.LoadCancellation = cts;
        Insert(tab, index);
        if (activate)
        {
            Activate(tab);
        }

        TSession session;
        try
        {
            session = await _factory.OpenAsync(key, cts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            RemoveFailed(tab);
            return null;
        }
#pragma warning disable CA1031 // any failure of opening a document is reported to the user; no half tab remains
        catch (Exception ex)
#pragma warning restore CA1031
        {
            RemoveFailed(tab);
            _dialogs.ShowOpenError(key, ex.Message);
            return null;
        }
        finally
        {
            tab.LoadCancellation = null;
        }

        if (!_tabs.Contains(tab) || cts.IsCancellationRequested)
        {
            session.Dispose(); // the tab was closed while the document was being opened
            return null;
        }

        tab.Changed += OnTabChanged;
        tab.SetSession(session); // raises TabStateChanged
        if (tab == _active)
        {
            RaiseActiveSessionChanged();
        }

        return tab;
    }

    /// <summary>Adds an already open session (e.g. an image opened as a new document, a tab moved from another window).</summary>
    public DocumentTab<TSession> Add(TSession session, int? index = null, bool activate = true)
    {
        var tab = new DocumentTab<TSession>(session.FilePath, session);
        tab.Changed += OnTabChanged;
        Insert(tab, index);
        if (activate || _active is null)
        {
            Activate(tab);
        }

        return tab;
    }

    /// <summary>
    /// Takes in a session that left another window (<see cref="Detach"/> there; decision 85) at <paramref name="index"/>
    /// (clamped to 0..Count) and activates it. Nothing is opened or disposed, and there is no duplicate check: the same
    /// file may already be open here as an independent session (the check applies to opening a file only).
    /// </summary>
    public DocumentTab<TSession> Attach(TSession session, int index) => Add(session, index, activate: true);

    /// <summary>
    /// Whether the tab may leave this window now (decision 85): it is a loaded tab of this window that is not being
    /// closed, and its document is not being saved, exported or printed (those operations belong to the window they run in).
    /// </summary>
    public bool CanDetach(DocumentTab<TSession> tab) =>
        _tabs.Contains(tab) && !tab.IsClosing && tab.Session is { IsBusy: false };

    /// <summary>
    /// Whether ALL tabs may leave this window now (decision 88: docking the whole window into another one): there is at
    /// least one tab, and every tab may leave (<see cref="CanDetach"/>: loaded, not closing, nothing being saved,
    /// exported or printed).
    /// </summary>
    public bool CanDetachAll => _tabs.Count > 0 && _tabs.TrueForAll(CanDetach);

    /// <summary>Position of the tab in this window, or -1.</summary>
    public int IndexOf(DocumentTab<TSession> tab) => _tabs.IndexOf(tab);

    // ---------------------------------------------------------------- activate, move

    /// <summary>Makes the tab active. Returns false if it is not a tab of this window.</summary>
    public bool Activate(DocumentTab<TSession>? tab)
    {
        if (tab is not null && !_tabs.Contains(tab))
        {
            return false;
        }

        if (tab == _active)
        {
            return true;
        }

        var previous = _active;
        _active = tab;
        ActiveTabChanged?.Invoke(this, new ActiveChangedEventArgs<DocumentTab<TSession>>(previous, tab));
        RaiseActiveSessionChanged();
        return true;
    }

    /// <summary>Ctrl+1..8: the tab at <paramref name="index"/> (0-based); nothing if there is no such tab.</summary>
    public bool ActivateAt(int index) => index >= 0 && index < _tabs.Count && Activate(_tabs[index]);

    /// <summary>Ctrl+9: the last tab.</summary>
    public bool ActivateLast() => _tabs.Count > 0 && Activate(_tabs[^1]);

    /// <summary>Ctrl+Tab: the next tab, after the last one the first.</summary>
    public bool ActivateNext() => Step(+1);

    /// <summary>Ctrl+Shift+Tab: the previous tab, before the first one the last.</summary>
    public bool ActivatePrevious() => Step(-1);

    /// <summary>Moves a tab to <paramref name="newIndex"/> (clamped); the active tab stays active.</summary>
    public bool Move(DocumentTab<TSession> tab, int newIndex)
    {
        var old = _tabs.IndexOf(tab);
        if (old < 0)
        {
            return false;
        }

        newIndex = Math.Clamp(newIndex, 0, _tabs.Count - 1);
        if (newIndex == old)
        {
            return false;
        }

        _tabs.RemoveAt(old);
        _tabs.Insert(newIndex, tab);
        TabsChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    // ---------------------------------------------------------------- close

    /// <summary>Closes one tab (asking about changes and running work). True if it was closed.</summary>
    public async Task<bool> CloseAsync(DocumentTab<TSession> tab)
    {
        var previous = _active;
        var closed = await TryCloseAsync(tab, previous).ConfigureAwait(true);
        RestoreActive(previous);
        return closed;
    }

    /// <summary>Closes every tab except <paramref name="keep"/>, left to right; stops at the first "Cancel". True if all were closed.</summary>
    public async Task<bool> CloseOthersAsync(DocumentTab<TSession> keep)
    {
        var closed = await CloseManyAsync(_tabs.Where(t => t != keep).ToList(), keep).ConfigureAwait(true);
        if (_tabs.Contains(keep))
        {
            Activate(keep);
        }

        return closed;
    }

    /// <summary>Closes the tabs right of <paramref name="tab"/>. True if all of them were closed.</summary>
    public async Task<bool> CloseRightOfAsync(DocumentTab<TSession> tab)
    {
        var index = _tabs.IndexOf(tab);
        if (index < 0)
        {
            return false;
        }

        var previous = _active;
        var closed = await CloseManyAsync(_tabs.Skip(index + 1).ToList(), previous).ConfigureAwait(true);
        RestoreActive(previous);
        return closed;
    }

    /// <summary>Closes all tabs, left to right; "Cancel" stops and leaves the remaining tabs open. True if all were closed.</summary>
    public Task<bool> CloseAllAsync() => CloseManyAsync(_tabs.ToList(), returnTo: null);

    /// <summary>
    /// The window is being closed: running work is asked about per document, then ONE question lists all changed
    /// documents (Save all / Save nothing / Cancel; with a single changed document the normal question). True when
    /// the window may close: then every session is disposed and no tab remains.
    /// </summary>
    public async Task<bool> CloseWindowAsync()
    {
        foreach (var tab in _tabs.Where(t => t.IsBusy).ToList())
        {
            if (!await ConfirmStopWorkAsync(tab).ConfigureAwait(true))
            {
                return false;
            }
        }

        var dirty = _tabs.Where(t => t.IsDirty).ToList();
        if (dirty.Count == 1)
        {
            if (!await ConfirmChangesAsync(dirty[0]).ConfigureAwait(true))
            {
                return false;
            }
        }
        else if (dirty.Count > 1)
        {
            switch (_dialogs.AskSaveChanges(dirty.Select(t => (ITabSession)t.Session!).ToList()))
            {
                case SaveChoice.Cancel:
                    return false;
                case SaveChoice.Save:
                    foreach (var tab in dirty)
                    {
                        if (!_tabs.Contains(tab) || !tab.IsDirty)
                        {
                            continue;
                        }

                        if (ActivateBeforePrompt)
                        {
                            Activate(tab);
                        }

                        if (!await _factory.SaveAsync(tab.Session!).ConfigureAwait(true) || tab.IsDirty)
                        {
                            return false; // saving failed or was canceled: the window stays open, nothing is lost
                        }
                    }

                    break;
            }
        }

        foreach (var tab in _tabs.ToList())
        {
            Remove(tab);
        }

        IsClosed = true;
        return true;
    }

    /// <summary>
    /// Takes a tab out of this window WITHOUT disposing its session (e.g. to show it in another window); null for a tab
    /// that is still loading or not in this window. If it was the active tab, its right neighbor (else the left one, else
    /// none) becomes active first, so the views let go of the session before it leaves.
    /// </summary>
    public TSession? Detach(DocumentTab<TSession> tab)
    {
        if (!_tabs.Contains(tab) || tab.Session is null)
        {
            return null;
        }

        var session = tab.Session;
        RemoveTab(tab);
        tab.Release();
        return session;
    }

    // ---------------------------------------------------------------- whole window into another one (decision 88)

    /// <summary>
    /// Takes ALL tabs out of this window as one block, WITHOUT disposing anything (docking the whole window into another
    /// one). Atomic: null, and nothing changes, unless every tab may leave (<see cref="CanDetachAll"/>). The views let go
    /// of the active session first (no tab active), then the tabs leave in one step (one <see cref="TabsChanged"/>).
    /// </summary>
    public TabBlock<TSession>? DetachAll()
    {
        if (!CanDetachAll)
        {
            return null;
        }

        var tabs = _tabs.ToList();
        var block = CaptureBlock();
        Activate(null);
        RemoveTabs(tabs);
        return block;
    }

    /// <summary>The sessions of all tabs in order and the index of the active one (all tabs loaded).</summary>
    private TabBlock<TSession> CaptureBlock() =>
        new(_tabs.Select(t => t.Session!).ToList(), _active is null ? -1 : _tabs.IndexOf(_active));

    /// <summary>
    /// Takes in a block of sessions from another window (<see cref="DetachAll"/> there) as adjacent tabs in their order,
    /// inserted before <paramref name="index"/> (clamped to 0..Count). The block's active session becomes active here
    /// (else its first one). Nothing is opened or disposed, and there is no duplicate check (decision 85). Throws when
    /// this window was closed (<see cref="IsClosed"/>).
    /// </summary>
    public IReadOnlyList<DocumentTab<TSession>> AttachRange(TabBlock<TSession> block, int index)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (IsClosed)
        {
            throw new InvalidOperationException("Das Fenster wurde geschlossen.");
        }

        if (block.Sessions.Count == 0)
        {
            return Array.Empty<DocumentTab<TSession>>();
        }

        var tabs = block.Sessions.Select(s => new DocumentTab<TSession>(s.FilePath, s)).ToList();
        _tabs.InsertRange(Math.Clamp(index, 0, _tabs.Count), tabs);
        foreach (var tab in tabs)
        {
            tab.Changed += OnTabChanged;
        }

        TabsChanged?.Invoke(this, EventArgs.Empty);
        Activate(tabs[block.ActiveIndex >= 0 && block.ActiveIndex < tabs.Count ? block.ActiveIndex : 0]);
        return tabs;
    }

    /// <summary>
    /// Moves ALL tabs of this window into <paramref name="target"/> before <paramref name="index"/>, as one adjacent
    /// block in their order, this window's active tab active there (decision 88). Nothing is disposed, saved or opened
    /// again, nothing is asked. On success this window is empty and raises <see cref="CloseRequested"/>.
    /// <list type="bullet">
    /// <item><see cref="TabTransferOutcome.Refused"/>: nothing happened (same window, a window closed, or a tab that may
    /// not leave: loading, being closed, saved, exported or printed).</item>
    /// <item><see cref="TabTransferOutcome.RolledBack"/>: taking them in failed half-way (e.g. the target was closed
    /// meanwhile, a view threw): the tabs are taken out of the target again and put back into the source in their order
    /// with their active tab; nothing is lost or disposed, the source stays open.</item>
    /// </list>
    /// </summary>
    public TabTransferResult TransferAllTo(TabManager<TSession> target, int index)
    {
        var source = this;
        ArgumentNullException.ThrowIfNull(target);
        if (ReferenceEquals(source, target) || source.IsClosed || target.IsClosed || !source.CanDetachAll)
        {
            return new TabTransferResult(TabTransferOutcome.Refused, 0, null);
        }

        var sourceActive = source._active;
        var targetActive = target._active;
        var block = source.CaptureBlock();
        try
        {
            source.DetachAll();
        }
#pragma warning disable CA1031 // whatever a view throws while letting go, the tabs end up where they were
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // All tabs are still listed (the view threw while letting go) or none (it threw after they left): back as they were.
            if (source._tabs.Count == 0)
            {
                source.AttachRange(block, 0);
            }
            else
            {
                source.Activate(sourceActive);
            }

            return new TabTransferResult(TabTransferOutcome.RolledBack, 0, ex);
        }

        try
        {
            target.AttachRange(block, index);
        }
#pragma warning disable CA1031 // any failure of taking the block in: back into the source, nothing is lost
        catch (Exception ex)
#pragma warning restore CA1031
        {
            try
            {
                target.RemoveBlock(block, targetActive);
            }
            finally
            {
                source.AttachRange(block, 0);
            }

            return new TabTransferResult(TabTransferOutcome.RolledBack, 0, ex);
        }

        source.CloseRequested?.Invoke(source, EventArgs.Empty);
        return new TabTransferResult(TabTransferOutcome.Moved, block.Sessions.Count, null);
    }

    /// <summary>
    /// Rollback of <see cref="AttachRange"/>: the block's tabs leave this list first (list operations only, so a view that
    /// throws again cannot leave a session in two windows), then the tab active before becomes active again.
    /// </summary>
    private void RemoveBlock(TabBlock<TSession> block, DocumentTab<TSession>? activeBefore)
    {
        var tabs = _tabs.Where(t => t.Session is { } s && block.Sessions.Contains(s)).ToList();
        foreach (var tab in tabs)
        {
            tab.Changed -= OnTabChanged;
            _tabs.Remove(tab);
            tab.Release();
        }

        TabsChanged?.Invoke(this, EventArgs.Empty);
        if (_active is not null && tabs.Contains(_active))
        {
            Activate(activeBefore is not null && _tabs.Contains(activeBefore) ? activeBefore : _tabs.FirstOrDefault());
        }
    }

    /// <summary>Takes several tabs out of the list at once (none of them active any more); one <see cref="TabsChanged"/>.</summary>
    private void RemoveTabs(IReadOnlyList<DocumentTab<TSession>> tabs)
    {
        foreach (var tab in tabs)
        {
            tab.Changed -= OnTabChanged;
            _tabs.Remove(tab);
            tab.Release();
        }

        TabsChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task<bool> CloseManyAsync(IReadOnlyList<DocumentTab<TSession>> tabs, DocumentTab<TSession>? returnTo)
    {
        foreach (var tab in tabs)
        {
            if (_tabs.Contains(tab) && !await TryCloseAsync(tab, returnTo).ConfigureAwait(true))
            {
                return false;
            }
        }

        return true;
    }

    /// <param name="tab">Tab to close.</param>
    /// <param name="returnTo">Tab to show again after a tab was activated for a question (not the closed one).</param>
    private async Task<bool> TryCloseAsync(DocumentTab<TSession> tab, DocumentTab<TSession>? returnTo)
    {
        if (!_tabs.Contains(tab) || tab.IsClosing)
        {
            return false;
        }

        tab.IsClosing = true;
        try
        {
            if (tab.IsLoading)
            {
                tab.LoadCancellation?.Cancel();
                Remove(tab);
                return true;
            }

            if (tab.IsBusy && !await ConfirmStopWorkAsync(tab).ConfigureAwait(true))
            {
                return false;
            }

            if (tab.IsDirty && !await ConfirmChangesAsync(tab).ConfigureAwait(true))
            {
                return false;
            }

            if (!_tabs.Contains(tab))
            {
                return true;
            }

            if (tab == _active && returnTo is not null && returnTo != tab && _tabs.Contains(returnTo))
            {
                Activate(returnTo); // shown only for the question: back to where the user was, no detour via a neighbor
            }

            Remove(tab);
            return true;
        }
        finally
        {
            tab.IsClosing = false;
        }
    }

    /// <summary>Running save/export/print: ask, then cancel and wait for it. False keeps the tab.</summary>
    private async Task<bool> ConfirmStopWorkAsync(DocumentTab<TSession> tab)
    {
        if (tab.Session is not { IsBusy: true } session)
        {
            return true;
        }

        if (ActivateBeforePrompt)
        {
            Activate(tab);
        }

        if (!_dialogs.AskCancelRunningWork(session))
        {
            return false;
        }

        await session.CancelBusyWorkAsync().ConfigureAwait(true);
        return true;
    }

    /// <summary>Unsaved changes: Save / Don't save / Cancel. False stops the close.</summary>
    private async Task<bool> ConfirmChangesAsync(DocumentTab<TSession> tab)
    {
        if (tab.Session is not { IsDirty: true } session)
        {
            return true;
        }

        if (ActivateBeforePrompt)
        {
            Activate(tab);
        }

        switch (_dialogs.AskSaveChanges(session))
        {
            case SaveChoice.Discard:
                return true;
            case SaveChoice.Save:
                return await _factory.SaveAsync(session).ConfigureAwait(true) && !session.IsDirty;
            default:
                return false;
        }
    }

    // ---------------------------------------------------------------- list maintenance

    private void Insert(DocumentTab<TSession> tab, int? index)
    {
        _tabs.Insert(Math.Clamp(index ?? _tabs.Count, 0, _tabs.Count), tab);
        TabsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Removes a tab for good and disposes its session (after the views were moved away from it).</summary>
    private void Remove(DocumentTab<TSession> tab)
    {
        TabClosing?.Invoke(this, tab);
        RemoveTab(tab);
        tab.Release()?.Dispose();
    }

    /// <summary>A tab whose document could not be opened: the tab active before becomes active again.</summary>
    private void RemoveFailed(DocumentTab<TSession> tab)
    {
        if (!_tabs.Contains(tab))
        {
            return;
        }

        var back = tab.OpenedFrom;
        if (tab == _active && back is not null && _tabs.Contains(back))
        {
            Activate(back);
        }

        TabClosing?.Invoke(this, tab);
        RemoveTab(tab);
        tab.Release();
    }

    /// <summary>Takes the tab out of the list; if it was active, the right neighbor (else the left, else none) becomes active.</summary>
    private void RemoveTab(DocumentTab<TSession> tab)
    {
        var index = _tabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }

        tab.Changed -= OnTabChanged;
        if (tab == _active)
        {
            var next = index + 1 < _tabs.Count ? _tabs[index + 1] : index > 0 ? _tabs[index - 1] : null;
            Activate(next);
        }

        _tabs.Remove(tab);
        TabsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>After closing other tabs: the tab active before stays active if it still exists.</summary>
    private void RestoreActive(DocumentTab<TSession>? previous)
    {
        if (previous is not null && _tabs.Contains(previous))
        {
            Activate(previous);
        }
    }

    private bool Step(int direction)
    {
        if (_tabs.Count == 0)
        {
            return false;
        }

        var index = _active is null ? 0 : (_tabs.IndexOf(_active) + direction + _tabs.Count) % _tabs.Count;
        return Activate(_tabs[index]);
    }

    private void RaiseActiveSessionChanged()
    {
        var current = _active?.Session;
        if (ReferenceEquals(current, _activeSession))
        {
            return;
        }

        var previous = _activeSession;
        _activeSession = current;
        ActiveSessionChanged?.Invoke(this, new ActiveChangedEventArgs<TSession>(previous, current));
    }

    private void OnTabChanged(object? sender, EventArgs e)
    {
        if (sender is DocumentTab<TSession> tab)
        {
            TabStateChanged?.Invoke(this, tab);
        }
    }
}
