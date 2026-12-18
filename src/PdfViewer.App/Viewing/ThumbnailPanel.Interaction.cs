using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Navigation: a click (or arrow keys, Home/End, PgUp/PgDn) activates a page, the main view jumps there. The page
/// shown in the main view is highlighted and kept visible. There is no feedback loop: scrolling the sidebar never
/// moves the main view, and following the main view only scrolls the sidebar.
/// </summary>
public sealed partial class ThumbnailPanel
{
    private static readonly Brush CurrentPageBrush = Theme.DesignTokens.AccentSubtleBrush;
    private static readonly Pen CurrentPagePen = Theme.DesignTokens.FrozenPen(Theme.DesignTokens.Accent, 2);

    private int _currentPage = -1;
    private int _keyboardPage = -1;

    /// <summary>The user wants to see this page in the main view (click or keyboard).</summary>
    public event EventHandler<int>? PageActivated;

    /// <summary>Page shown in the main view: highlighted, and scrolled into view when it changes.</summary>
    public int CurrentPage
    {
        get => _currentPage;
        set
        {
            if (value == _currentPage)
            {
                return;
            }

            _currentPage = value;
            if (!IsDragInProgress)
            {
                ScrollIntoView(value);
            }

            InvalidateVisual();
        }
    }

    /// <summary>Page the keyboard moves from (last clicked or keyboard-selected page).</summary>
    public int KeyboardPage => _keyboardPage >= 0 && _keyboardPage < PageCount ? _keyboardPage : Math.Max(0, _currentPage);

    partial void OnPagesReset()
    {
        _currentPage = -1;
        _keyboardPage = -1;
        OnSelectionReset();
    }

    partial void DrawCellBackground(DrawingContext dc, int page)
    {
        DrawSelectionBackground(dc, page);
        if (page == _currentPage)
        {
            dc.DrawRoundedRectangle(CurrentPageBrush, null, Inset(CellViewRect(page)), Theme.DesignTokens.RadiusControl, Theme.DesignTokens.RadiusControl);
        }
    }

    partial void DrawCellForeground(DrawingContext dc, int page, Rect imageRect)
    {
        if (page == _currentPage)
        {
            dc.DrawRectangle(null, CurrentPagePen, imageRect);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        var page = _layout.HitTest(ViewToLayout(e.GetPosition(this)));
        if (page < 0)
        {
            return;
        }

        HandlePagePress(page, Keyboard.Modifiers, e);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (PageCount == 0)
        {
            return;
        }

        var from = KeyboardPage;
        var visibleCells = Math.Max(1, (int)(_viewport.Height / Math.Max(1, _layout.GetCellRect(from).Height)));
        int? target = e.Key switch
        {
            Key.Up => from - 1,
            Key.Down => from + 1,
            Key.PageUp => from - visibleCells,
            Key.PageDown => from + visibleCells,
            Key.Home => 0,
            Key.End => PageCount - 1,
            _ => null,
        };

        if (target is { } t)
        {
            t = Math.Clamp(t, 0, PageCount - 1);
            MoveKeyboardTo(t, extend: (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
            e.Handled = true;
            return;
        }

        HandleEditKey(e);
    }

    /// <summary>Keyboard navigation: selects the page (or extends with Shift) and shows it in the main view.</summary>
    private void MoveKeyboardTo(int page, bool extend)
    {
        _keyboardPage = page;
        SelectFromKeyboard(page, extend);
        ScrollIntoView(page);
        PageActivated?.Invoke(this, page);
        InvalidateVisual();
    }

    /// <summary>Activates a page as if it was clicked (also used by the scripted UI test).</summary>
    internal void ActivatePage(int page)
    {
        if (page < 0 || page >= PageCount)
        {
            return;
        }

        _keyboardPage = page;
        PageActivated?.Invoke(this, page);
        InvalidateVisual();
    }

    /// <summary>
    /// Click on a cell: updates the page selection; a plain click (no Ctrl/Shift) also shows the page in the main view.
    /// </summary>
    private void HandlePagePress(int page, ModifierKeys modifiers, MouseButtonEventArgs e)
    {
        var plain = (modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == 0;
        ApplyClickSelection(page, modifiers, e.ClickCount);
        if (plain)
        {
            ActivatePage(page);
        }
        else
        {
            _keyboardPage = page;
            InvalidateVisual();
        }

        BeginPotentialDrag(page, e);
    }

    partial void ApplyClickSelection(int page, ModifierKeys modifiers, int clickCount);

    partial void BeginPotentialDrag(int page, MouseButtonEventArgs e);

    partial void HandleEditKey(KeyEventArgs e);

    partial void OnSelectionReset();

    partial void SelectFromKeyboard(int page, bool extend);

    partial void DrawSelectionBackground(DrawingContext dc, int page);

    /// <summary>True while pages are dragged (the sidebar then must not jump to the main view's page).</summary>
    private bool IsDragInProgress { get; set; }
}
