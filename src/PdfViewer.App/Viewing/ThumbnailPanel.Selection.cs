using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PdfViewer.Core.Selection;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Page selection in the sidebar: Click, Ctrl+Click (toggle), Shift+Click (range), Ctrl+Shift+Click (add range),
/// Ctrl+A (all), Shift+arrow keys. The rules live in <see cref="PageSelection"/> (Core, tested).
/// A plain click on a page that is part of a multi-selection only collapses the selection on mouse up, so the
/// selected pages can still be dragged together.
/// </summary>
public sealed partial class ThumbnailPanel
{
    private static readonly Brush SelectedBrush = Theme.DesignTokens.ThumbnailSelectionBrush;
    private static readonly Pen FocusPen = Theme.DesignTokens.FrozenPen(Theme.DesignTokens.TextPrimary, 1, DashStyles.Dash);

    private int _pendingCollapseTo = -1;
    private bool _selectionHooked;

    /// <summary>Selected pages (display indices).</summary>
    public PageSelection Selection { get; } = new();

    partial void OnSelectionReset()
    {
        EnsureSelectionHooks();
        Selection.Reset(PageCount);
    }

    private void EnsureSelectionHooks()
    {
        if (_selectionHooked)
        {
            return;
        }

        _selectionHooked = true;
        Selection.Changed += (_, _) => InvalidateVisual();
        CommandBindings.Add(new CommandBinding(ApplicationCommands.SelectAll, (_, _) => Selection.SelectAll(), (_, e) => e.CanExecute = PageCount > 0));
    }

    partial void ApplyClickSelection(int page, ModifierKeys modifiers, int clickCount)
    {
        var ctrl = (modifiers & ModifierKeys.Control) != 0;
        var shift = (modifiers & ModifierKeys.Shift) != 0;
        _pendingCollapseTo = -1;
        if (shift)
        {
            Selection.RangeClick(page, add: ctrl);
        }
        else if (ctrl)
        {
            Selection.ToggleClick(page);
        }
        else if (Selection.IsSelected(page) && Selection.Count > 1)
        {
            _pendingCollapseTo = page; // decided on mouse up: drag the selection or collapse to this page
        }
        else
        {
            Selection.Click(page);
        }
    }

    /// <summary>Right-click on a page that is not selected selects it (the context menu then applies to it).</summary>
    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        Focus();
        var page = _layout.HitTest(ViewToLayout(e.GetPosition(this)));
        if (page >= 0 && !Selection.IsSelected(page))
        {
            Selection.Click(page);
            _keyboardPage = page;
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_pendingCollapseTo >= 0)
        {
            Selection.Click(_pendingCollapseTo);
            _pendingCollapseTo = -1;
        }

        EndPotentialDrag();
    }

    /// <summary>A drag started: the pending collapse of a multi-selection is dropped.</summary>
    private void CancelPendingCollapse() => _pendingCollapseTo = -1;

    partial void SelectFromKeyboard(int page, bool extend) => Selection.MoveFocus(page, extend);

    partial void DrawSelectionBackground(DrawingContext dc, int page)
    {
        var cell = CellViewRect(page);
        if (Selection.IsSelected(page))
        {
            dc.DrawRoundedRectangle(SelectedBrush, null, Inset(cell), Theme.DesignTokens.RadiusControl, Theme.DesignTokens.RadiusControl);
        }

        if (IsKeyboardFocused && page == Selection.Focus)
        {
            var ring = Inset(cell);
            dc.DrawRoundedRectangle(null, FocusPen, new Rect(ring.X + 0.5, ring.Y + 0.5, Math.Max(0, ring.Width - 1), Math.Max(0, ring.Height - 1)), Theme.DesignTokens.RadiusControl, Theme.DesignTokens.RadiusControl);
        }
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        InvalidateVisual();
    }

    partial void EndPotentialDrag();

    /// <summary>
    /// The page list changed: new cell layout (scroll position kept), the moved or inserted pages become the
    /// selection. Thumbnails are cached per source page, so nothing is rendered again except new pages.
    /// </summary>
    private void OnSessionPagesChanged(object? sender, Core.Documents.PageListChangedEventArgs e)
    {
        if (_session is not { } session)
        {
            return;
        }

        var offset = _offsetY;
        _pageSizes = session.PageSizes;
        RebuildLayout();
        SetVerticalOffset(offset);
        if (e.AffectedIndices.Count > 0)
        {
            Selection.Set(PageCount, e.AffectedIndices, e.AffectedIndices[0]);
            _keyboardPage = e.AffectedIndices[0];
            ScrollIntoView(e.AffectedIndices[0]);
        }
        else
        {
            Selection.Set(PageCount, Selection.SelectedPages.ToList(), Selection.Focus);
        }
    }
}
