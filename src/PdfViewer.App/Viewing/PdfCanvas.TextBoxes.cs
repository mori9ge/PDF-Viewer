using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Text;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Text boxes (FreeText, decision 44) in the main view:
/// <list type="bullet">
/// <item><b>Text box mode:</b> dragging draws a box (dashed preview, any direction, minimum or default size, kept on
/// the page where the drag began); on release the editor opens at once.</item>
/// <item><b>Editor:</b> an invisible WPF <see cref="TextBox"/> takes the input (keys, IME, clipboard, undo while typing);
/// the visible text, caret and selection are drawn from <see cref="TextBoxLayout"/> with the glyph outlines, so the
/// editor wraps exactly like the display and the saved appearance. Up/Down/Home/End follow the wrapped lines.
/// Unsupported characters are rejected with a status message. Click outside or Esc confirms; empty text discards a new
/// box without an undo step.</item>
/// <item><b>Select mode:</b> click selects (frame with eight grips), dragging moves, grips resize (minimum size, kept on
/// the page), double click or Enter edits, Del deletes, right click offers edit, delete, size and color.</item>
/// </list>
/// Every change is one step of the central undo stack (<see cref="PageListModel"/>), in page coordinates through the
/// page transform. The stored boxes are vector drawings like ink (no tile is invalidated).
/// </summary>
public sealed partial class PdfCanvas
{
    private const double GripSize = 7;
    private const double DragThreshold = 3;

    private static readonly Brush TextSelectionBrush = Theme.DesignTokens.TextBoxSelectionBrush;
    private static readonly Brush GripFill = Theme.DesignTokens.PaperBrush;
    private static readonly Pen GripPen = Theme.DesignTokens.FrozenPen(Theme.DesignTokens.EditChrome, 1);

    private readonly DrawingVisual _textBoxOverlay = new();
    private readonly DispatcherTimer _caretTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(530) };
    private TextBoxEdit? _textBoxEdit;
    private TextBoxCreate? _textBoxCreate;
    private TextBoxDrag? _textBoxDrag;
    private bool _caretOn = true;
    private double? _caretStickyX;

    /// <summary>Defaults for new boxes (toolbar; persisted by the window).</summary>
    public double TextBoxFontSize { get; set; } = TextBoxAnnotation.DefaultFontSize;

    public AnnotationColor TextBoxColor { get; set; } = AnnotationPalette.DefaultPen;

    public TextBoxFont TextBoxFont { get; set; } = TextBoxFont.Helvetica;

    public TextBoxAlignment TextBoxAlignment { get; set; } = TextBoxAlignment.Left;

    /// <summary>Raised when the box whose format the toolbar shows changed (editing started/ended, selection, format).</summary>
    public event EventHandler? TextBoxFormatTargetChanged;

    /// <summary>Raised with the format chosen for the target box; the window remembers it as default.</summary>
    public event EventHandler? TextBoxDefaultsChanged;

    /// <summary>
    /// Focus may move into these elements without ending the editing (the window's format controls). Set by the window.
    /// </summary>
    public Func<DependencyObject, bool>? KeepsTextBoxEditing { get; set; }

    /// <summary>The box being edited, else the selected text box, else null (the toolbar shows its format).</summary>
    public TextBoxAnnotation? TextBoxFormatTarget =>
        _textBoxEdit?.Box ?? (SelectedAnnotation is { } s && _session?.Model.GetAnnotations(s.Page).Find(s.Id) is TextBoxAnnotation box ? box : null);

    /// <summary>A text box is being edited.</summary>
    public bool IsEditingTextBox => _textBoxEdit is not null;

    /// <summary>Text of the box being edited (scripted UI test).</summary>
    internal TextBox? TextBoxInputForTest => _textBoxEdit?.Input;

    private bool _textBoxHooked;

    private void EnsureTextBoxHooks()
    {
        if (_textBoxHooked)
        {
            return;
        }

        _textBoxHooked = true;
        AddVisualChild(_textBoxOverlay);
        _caretTimer.Tick += (_, _) =>
        {
            _caretOn = !_caretOn;
            RenderTextBoxOverlay();
        };
        TextBoxVisuals.OutlinesLoaded += (_, _) =>
        {
            InvalidateVisual();
            RenderTextBoxOverlay();
        };
        TextBoxVisuals.EnsureLoading();
    }

    private void AttachTextBoxes()
    {
        EnsureTextBoxHooks();
        CancelTextBoxGestures();
        CloseTextBoxEditor(commit: false);
    }

    // ---------------------------------------------------------------- hit testing

    /// <summary>The topmost text box under a view point (with a grip margin around the selected one), with its page.</summary>
    private (int Page, PageRef Key, TextBoxAnnotation Box)? HitTextBox(Point viewPoint)
    {
        if (_session is not { } session || PageCount == 0)
        {
            return null;
        }

        var layoutPoint = ViewToLayout(viewPoint);
        var page = _layout.HitTestPage(layoutPoint);
        if (page < 0)
        {
            return null;
        }

        var pageRef = session.PageAt(page);
        var point = _layout.ToPagePoint(page, layoutPoint);
        var tolerance = GripSize / _layout.Scale;
        var items = session.Model.GetAnnotations(pageRef).Items;
        for (var i = items.Length - 1; i >= 0; i--)
        {
            if (items[i] is TextBoxAnnotation box && box.HitTest(point, IsSelected(pageRef, box) ? tolerance : 0))
            {
                return (page, AnnotationStore.Key(pageRef), box);
            }
        }

        return null;
    }

    private bool IsSelected(PageRef pageRef, Annotation annotation) =>
        SelectedAnnotation is { } s && s.Page == AnnotationStore.Key(pageRef) && s.Id == annotation.Id;

    private PointD PagePointOf(int page, Point viewPoint) => _layout.ToPagePoint(page, ViewToLayout(viewPoint));

    private RectD PageBoxOf(int page) => _layout.GetPageTransform(page).PageBox;

    // ---------------------------------------------------------------- pointer: press

    /// <summary>
    /// Press while a box is edited: inside it places the caret (double click: word), returns true. Outside it returns
    /// false (the caller confirms the editing).
    /// </summary>
    private bool TextBoxEditPress(Point p, int clickCount)
    {
        if (_textBoxEdit is not { } edit || edit.DisplayPage >= PageCount)
        {
            return false;
        }

        var point = PagePointOf(edit.DisplayPage, p);
        if (!edit.Box.Rect.Inflate(2 / _layout.Scale, 2 / _layout.Scale).Contains(point))
        {
            return false;
        }

        var index = CaretIndexAt(edit, point);
        if (clickCount == 2)
        {
            var (start, end) = EditLayout(edit).WordAt(index);
            edit.Input.Select(start, end - start);
        }
        else if (clickCount >= 3)
        {
            edit.Input.SelectAll();
        }
        else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
        {
            SelectTo(edit, AnchorOf(edit.Input), index);
        }
        else
        {
            edit.Input.Select(index, 0);
            edit.SelectAnchor = index;
        }

        edit.Input.Focus();
        edit.IsSelecting = clickCount == 1;
        _caretStickyX = null;
        ShowCaret();
        return true;
    }

    /// <summary>Text box mode: a press on an existing box edits it, elsewhere it starts drawing a new box.</summary>
    private bool TextBoxToolPress(Point p, int clickCount)
    {
        if (AnnotationsLocked || _session is not { } session)
        {
            return true;
        }

        if (HitTextBox(p) is { } hit)
        {
            BeginTextBoxEdit(hit.Page, hit.Key, hit.Box, isNew: false, caretAt: PagePointOf(hit.Page, p));
            return true;
        }

        var page = _layout.HitTestPage(ViewToLayout(p));
        if (page < 0 || clickCount > 1)
        {
            return true; // boxes start on a page
        }

        var start = PagePointOf(page, p);
        _textBoxCreate = new TextBoxCreate(page, start, start);
        _ = session;
        RenderTextBoxOverlay();
        return true;
    }

    /// <summary>
    /// Select mode: a press on a text box selects it and starts a move or resize (with the grips of the selected box);
    /// a double click edits. Returns true if a box took the press.
    /// </summary>
    private bool TextBoxSelectPress(Point p, int clickCount)
    {
        if (AnnotationsLocked || HitTextBox(p) is not { } hit)
        {
            return false;
        }

        var point = PagePointOf(hit.Page, p);
        var wasSelected = IsSelected(_session!.PageAt(hit.Page), hit.Box);
        SetSelectedAnnotation((hit.Key, hit.Box.Id));
        if (clickCount >= 2)
        {
            BeginTextBoxEdit(hit.Page, hit.Key, hit.Box, isNew: false, caretAt: point);
            return true;
        }

        var handle = wasSelected ? TextBoxGeometry.HitHandle(hit.Box.Rect, point, GripSize / _layout.Scale) : TextBoxHandle.Body;
        _textBoxDrag = new TextBoxDrag(hit.Page, hit.Key, hit.Box, handle == TextBoxHandle.None ? TextBoxHandle.Body : handle, point, p);
        return true;
    }

    // ---------------------------------------------------------------- pointer: move and release

    private bool TextBoxMove(Point p)
    {
        if (_textBoxCreate is { } create)
        {
            _textBoxCreate = create with { Current = PagePointOf(create.Page, p) };
            RenderTextBoxOverlay();
            return true;
        }

        if (_textBoxDrag is { } drag)
        {
            if (!drag.Started && (Math.Abs(p.X - drag.ViewStart.X) > DragThreshold || Math.Abs(p.Y - drag.ViewStart.Y) > DragThreshold))
            {
                drag.Started = true;
                InvalidateVisual(); // the stored box is hidden while it is dragged
            }

            if (drag.Started)
            {
                var point = PagePointOf(drag.Page, p);
                drag.Rect = TextBoxGeometry.Resize(drag.Box.Rect, drag.Handle, point.X - drag.Start.X, point.Y - drag.Start.Y, PageBoxOf(drag.Page));
                RenderTextBoxOverlay();
            }

            return true;
        }

        if (_textBoxEdit is { IsSelecting: true } edit && Mouse.LeftButton == MouseButtonState.Pressed)
        {
            SelectTo(edit, edit.SelectAnchor, CaretIndexAt(edit, PagePointOf(edit.DisplayPage, p)));
            return true;
        }

        return false;
    }

    private bool TextBoxRelease(Point p)
    {
        if (_textBoxEdit is { IsSelecting: true } edit)
        {
            edit.IsSelecting = false;
        }

        if (_textBoxCreate is { } create)
        {
            _textBoxCreate = null;
            if (_session is { } session && create.Page < PageCount)
            {
                var pageRef = session.PageAt(create.Page);
                var end = PagePointOf(create.Page, p);
                var rect = TextBoxGeometry.FromDrag(create.Start, end, PageBoxOf(create.Page), pageRef.Rotation);
                var box = new TextBoxAnnotation(AnnotationIds.Next(), TextBoxColor, rect, string.Empty, TextBoxAnnotation.ClampFontSize(TextBoxFontSize),
                    TextBoxFont, TextBoxAlignment, PageRef.NormalizeRotation(-pageRef.Rotation));
                BeginTextBoxEdit(create.Page, AnnotationStore.Key(pageRef), box, isNew: true, caretAt: null);
            }

            RenderTextBoxOverlay();
            return true;
        }

        if (_textBoxDrag is { } drag)
        {
            _textBoxDrag = null;
            if (drag.Started && _session is { } session && drag.Rect is { } rect && rect != drag.Box.Rect)
            {
                var description = drag.Handle == TextBoxHandle.Body ? "Textfeld verschoben" : "Textfeldgröße geändert";
                session.Model.ReplaceAnnotation(drag.Key, drag.Box.WithRect(rect), description);
            }

            InvalidateVisual();
            RenderTextBoxOverlay();
            return true;
        }

        return false;
    }

    private void CancelTextBoxGestures()
    {
        _textBoxCreate = null;
        _textBoxDrag = null;
        RenderTextBoxOverlay();
    }

    // ---------------------------------------------------------------- editing

    /// <summary>Opens the editor on a box (new or stored); the caret goes to <paramref name="caretAt"/> or the end.</summary>
    private void BeginTextBoxEdit(int page, PageRef key, TextBoxAnnotation box, bool isNew, PointD? caretAt)
    {
        if (_textBoxEdit is { } current)
        {
            if (current.Box.Id == box.Id)
            {
                return;
            }

            CommitTextBoxEdit();
        }

        // The input holds the plain text ("\r\n" breaks); the formats live in edit.Content and follow every change.
        // Undo is the editor's own (snapshots with formats), the WPF undo would restore text without them.
        var content = box.Content.ToCrLf();
        var input = new TextBox
        {
            Text = content.Text,
            AcceptsReturn = true,
            AcceptsTab = false,
            TextWrapping = TextWrapping.NoWrap,
            Opacity = 0,
            IsHitTestVisible = false,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            IsUndoEnabled = false,
        };
        var edit = new TextBoxEdit(page, key, box, isNew, input) { Content = content };
        _textBoxEdit = edit;
        input.TextChanged += (_, _) => OnEditTextChanged(edit);
        input.SelectionChanged += (_, _) => OnEditSelectionChanged(edit);
        input.PreviewTextInput += OnEditPreviewTextInput;
        input.PreviewKeyDown += (_, e) => OnEditPreviewKeyDown(edit, e);
        input.LostKeyboardFocus += (_, e) => OnEditLostFocus(edit, e);
        DataObject.AddPastingHandler(input, OnEditPasting);
        _editorLayer.Children.Add(input);
        PlaceTextBoxInput();
        var caret = caretAt is { } at ? CaretIndexAt(edit, at) : input.Text.Length;
        edit.Applying = true;
        input.Select(caret, 0);
        edit.Applying = false;
        edit.SelectAnchor = caret;
        edit.Selection = (caret, 0);
        SetSelectedAnnotation(isNew ? null : (key, box.Id));
        _caretTimer.Start();
        ShowCaret();
        InvalidateVisual(); // the stored version is hidden while editing
        TextBoxFormatTargetChanged?.Invoke(this, EventArgs.Empty);
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (ReferenceEquals(_textBoxEdit, edit))
            {
                input.Focus();
                Keyboard.Focus(input);
            }
        });
    }

    /// <summary>
    /// Confirms the editing: a new box with text is added, a changed box replaced (one undo step each); a new box without
    /// text is dropped (no undo step), a stored box whose text was deleted is removed.
    /// </summary>
    internal void CommitTextBoxEdit() => CloseTextBoxEditor(commit: true);

    private void CloseTextBoxEditor(bool commit)
    {
        if (_textBoxEdit is not { } edit)
        {
            return;
        }

        _textBoxEdit = null;
        _caretTimer.Stop();
        var hadFocus = edit.Input.IsKeyboardFocusWithin;
        _editorLayer.Children.Remove(edit.Input);
        if (hadFocus)
        {
            Focus();
        }

        if (commit && !AnnotationsLocked && _session is { } session)
        {
            SyncContent(edit);
            var content = edit.Content.NormalizeNewlines();
            var box = edit.Box.WithContent(content);
            if (string.IsNullOrWhiteSpace(content.Text))
            {
                if (!edit.IsNew)
                {
                    session.Model.RemoveAnnotation(edit.Key, box.Id);
                }
            }
            else if (edit.IsNew)
            {
                session.Model.AddAnnotations(new[] { (edit.Key, (Annotation)box) });
                SetSelectedAnnotation((edit.Key, box.Id));
            }
            else
            {
                session.Model.ReplaceAnnotation(edit.Key, box, "Textfeld geändert");
            }
        }

        InvalidateVisual();
        RenderTextBoxOverlay();
        TextBoxFormatTargetChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The input's text changed (typing, IME, paste, deleting): the change is found by comparing with the formatted
    /// content (common start and end), removed characters drop their formats, inserted ones get the typing style (a format
    /// chosen without selection) or the style of the character before them. Typing within a word is one undo step.
    /// </summary>
    private void OnEditTextChanged(TextBoxEdit edit)
    {
        if (edit.Applying)
        {
            return;
        }

        var old = edit.Content.Text;
        var now = edit.Input.Text;
        var (start, removed, inserted) = Difference(old, now);

        // Fallback for input that bypassed PreviewTextInput (IME, drag and drop): unsupported characters undo the change.
        var unsupported = StandardFontMetrics.Unsupported(inserted);
        if (unsupported.Count > 0)
        {
            SetInput(edit, edit.Content, edit.Selection.Start, edit.Selection.Length);
            ReportUnsupported(unsupported);
            return;
        }

        var isTyping = removed == 0 && inserted.Length == 1 && inserted != " ";
        if (!(isTyping && edit.LastWasTyping))
        {
            PushUndo(edit);
        }

        edit.LastWasTyping = isTyping;
        var style = edit.TypingStyle ?? edit.Content.StyleBefore(start);
        edit.Content = edit.Content.Replace(start, removed, inserted, style);
        edit.TypingStyle = null;
        _caretStickyX = null;
        ShowCaret();
    }

    /// <summary>Common prefix and suffix of two texts: where they differ, how much was removed, what was inserted.</summary>
    private static (int Start, int Removed, string Inserted) Difference(string old, string now)
    {
        var prefix = 0;
        var max = Math.Min(old.Length, now.Length);
        while (prefix < max && old[prefix] == now[prefix])
        {
            prefix++;
        }

        var suffix = 0;
        while (suffix < max - prefix && old[old.Length - 1 - suffix] == now[now.Length - 1 - suffix])
        {
            suffix++;
        }

        return (prefix, old.Length - prefix - suffix, now.Substring(prefix, now.Length - prefix - suffix));
    }

    /// <summary>Caret moved or selection changed: a typing style no longer applies; the toolbar shows the style here.</summary>
    private void OnEditSelectionChanged(TextBoxEdit edit)
    {
        if (!edit.Applying)
        {
            var selection = (edit.Input.SelectionStart, edit.Input.SelectionLength);
            if (selection != edit.Selection && edit.Content.Text == edit.Input.Text)
            {
                edit.TypingStyle = null;
                edit.LastWasTyping = false;
            }

            edit.Selection = selection;
        }

        ShowCaret();
        TextBoxFormatTargetChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Makes the formatted content match the input (normally they always do).</summary>
    private static void SyncContent(TextBoxEdit edit)
    {
        if (!string.Equals(edit.Content.Text, edit.Input.Text, StringComparison.Ordinal))
        {
            var (start, removed, inserted) = Difference(edit.Content.Text, edit.Input.Text);
            edit.Content = edit.Content.Replace(start, removed, inserted, edit.Content.StyleBefore(start));
        }
    }

    /// <summary>Sets content and selection programmatically (undo, rejected input) without treating it as typing.</summary>
    private void SetInput(TextBoxEdit edit, StyledText content, int selectionStart, int selectionLength)
    {
        edit.Applying = true;
        try
        {
            edit.Content = content;
            if (!string.Equals(edit.Input.Text, content.Text, StringComparison.Ordinal))
            {
                edit.Input.Text = content.Text;
            }

            var start = Math.Clamp(selectionStart, 0, content.Length);
            var length = Math.Clamp(selectionLength, 0, content.Length - start);
            edit.Input.Select(start, length);
            edit.Selection = (start, length);
            edit.SelectAnchor = start;
        }
        finally
        {
            edit.Applying = false;
        }

        edit.TypingStyle = null;
        edit.LastWasTyping = false;
        ShowCaret();
        TextBoxFormatTargetChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void PushUndo(TextBoxEdit edit)
    {
        edit.Undo.Push(new EditSnapshot(edit.Content, edit.Box.Alignment, edit.Selection.Start, edit.Selection.Length));
        edit.Redo.Clear();
    }

    /// <summary>Ctrl+Z / Ctrl+Y inside the box: text and formats of the editing session (the central stack takes over after confirming).</summary>
    private void UndoEdit(TextBoxEdit edit, bool redo)
    {
        var from = redo ? edit.Redo : edit.Undo;
        var to = redo ? edit.Undo : edit.Redo;
        if (from.Count == 0)
        {
            return;
        }

        to.Push(new EditSnapshot(edit.Content, edit.Box.Alignment, edit.Selection.Start, edit.Selection.Length));
        var snapshot = from.Pop();
        edit.Box = edit.Box with { Alignment = snapshot.Alignment };
        SetInput(edit, snapshot.Content, snapshot.SelectionStart, snapshot.SelectionLength);
    }

    private void OnEditPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        var unsupported = StandardFontMetrics.Unsupported(e.Text);
        if (unsupported.Count > 0)
        {
            e.Handled = true;
            ReportUnsupported(unsupported);
        }
    }

    private void OnEditPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetData(DataFormats.UnicodeText) is not string text)
        {
            return;
        }

        var unsupported = StandardFontMetrics.Unsupported(text);
        if (unsupported.Count == 0)
        {
            return;
        }

        var cleaned = new string(text.Where(c => c is '\r' or '\n' || StandardFontMetrics.IsSupported(c)).ToArray());
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, cleaned);
        e.DataObject = data;
        ReportUnsupported(unsupported);
    }

    private void ReportUnsupported(IReadOnlyList<char> chars) =>
        StatusMessage?.Invoke(this, $"Nicht unterstützt in Textfeldern (nur Zeichen der Standardschrift Helvetica): {string.Join(" ", chars.Take(8).Select(c => $"„{c}“ (U+{(int)c:X4})"))}");

    private void OnEditPreviewKeyDown(TextBoxEdit edit, KeyEventArgs e)
    {
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        switch (e.Key)
        {
            case Key.Escape:
                CommitTextBoxEdit();
                e.Handled = true;
                break;
            case Key.Z when ctrl:
                UndoEdit(edit, redo: shift);
                e.Handled = true;
                break;
            case Key.Y when ctrl:
                UndoEdit(edit, redo: true);
                e.Handled = true;
                break;
            case Key.B or Key.F when ctrl && (e.Key == Key.B || shift):
                ApplyTextBoxFormat(bold: !CurrentTextStyle.IsBold); // Strg+B, Strg+Umschalt+F
                e.Handled = true;
                break;
            case Key.I or Key.K when ctrl && (e.Key == Key.I || shift):
                ApplyTextBoxFormat(italic: !CurrentTextStyle.IsItalic); // Strg+I, Strg+Umschalt+K
                e.Handled = true;
                break;
            case Key.Tab:
                e.Handled = true; // no tabs in text boxes
                break;
            case Key.Up or Key.Down when !ctrl:
                MoveCaretVertically(edit, e.Key == Key.Up ? -1 : 1, shift);
                e.Handled = true;
                break;
            case Key.Home or Key.End when !ctrl:
                var layout = EditLayout(edit);
                var line = layout.Lines[layout.LineOf(edit.Input.CaretIndex)];
                var target = e.Key == Key.Home ? line.Start : line.End;
                if (shift)
                {
                    SelectTo(edit, AnchorOf(edit.Input), target);
                }
                else
                {
                    edit.Input.Select(target, 0);
                    edit.SelectAnchor = target;
                }

                _caretStickyX = null;
                e.Handled = true;
                break;
        }
    }

    /// <summary>Up/Down along the wrapped lines, keeping the horizontal position.</summary>
    private void MoveCaretVertically(TextBoxEdit edit, int direction, bool extend)
    {
        var layout = EditLayout(edit);
        var caret = edit.Input.CaretIndex;
        var line = layout.LineOf(caret) + direction;
        var x = _caretStickyX ??= layout.CaretX(caret);
        var target = line < 0 ? 0 : line >= layout.Lines.Count ? edit.Input.Text.Length : layout.IndexAtX(line, x);
        if (extend)
        {
            SelectTo(edit, AnchorOf(edit.Input), target);
        }
        else
        {
            edit.Input.Select(target, 0);
            edit.SelectAnchor = target;
        }

        _caretStickyX = x;
    }

    private static int AnchorOf(TextBox input) =>
        input.SelectionLength == 0 ? input.CaretIndex : input.CaretIndex == input.SelectionStart ? input.SelectionStart + input.SelectionLength : input.SelectionStart;

    private void SelectTo(TextBoxEdit edit, int anchor, int index)
    {
        var start = Math.Min(anchor, index);
        edit.Input.Select(start, Math.Abs(index - anchor));
        edit.SelectAnchor = anchor;
        ShowCaret();
    }

    private void OnEditLostFocus(TextBoxEdit edit, KeyboardFocusChangedEventArgs e)
    {
        if (!ReferenceEquals(_textBoxEdit, edit))
        {
            return;
        }

        // Focus into the window's format controls (size, color) keeps editing; they hand it back afterwards.
        if (e.NewFocus is DependencyObject d && KeepsTextBoxEditing?.Invoke(d) == true)
        {
            return;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (ReferenceEquals(_textBoxEdit, edit) && !edit.Input.IsKeyboardFocusWithin
                && !(Keyboard.FocusedElement is DependencyObject f && KeepsTextBoxEditing?.Invoke(f) == true))
            {
                CommitTextBoxEdit();
            }
        });
    }

    /// <summary>Returns the keyboard to the editor after a format control was used.</summary>
    public void ResumeTextBoxEditing()
    {
        if (_textBoxEdit is { } edit)
        {
            edit.Input.Focus();
            Keyboard.Focus(edit.Input);
        }
    }

    private static TextBoxLayout EditLayout(TextBoxEdit edit)
    {
        SyncContent(edit);
        return TextBoxLayout.Create(edit.Content, edit.Box.FrameSize.Width, edit.Box.Alignment);
    }

    private static int CaretIndexAt(TextBoxEdit edit, PointD pagePoint) =>
        EditLayout(edit).HitTest(edit.Box.Frame.ToPage(pagePoint));

    private void ShowCaret()
    {
        _caretOn = true;
        if (_caretTimer.IsEnabled)
        {
            _caretTimer.Stop();
            _caretTimer.Start();
        }

        RenderTextBoxOverlay();
    }

    /// <summary>The hidden input sits on the box (unrotated), so an IME window opens next to it.</summary>
    private void PlaceTextBoxInput()
    {
        if (_textBoxEdit is not { } edit || edit.DisplayPage >= PageCount)
        {
            return;
        }

        var r = PageTextTransform(edit.DisplayPage, PageViewRect(edit.DisplayPage)).ToView(edit.Box.Rect);
        Canvas.SetLeft(edit.Input, r.X);
        Canvas.SetTop(edit.Input, r.Y);
        edit.Input.Width = Math.Max(4, r.Width);
        edit.Input.Height = Math.Max(4, r.Height);
    }

    // ---------------------------------------------------------------- format

    /// <summary>
    /// Changes size, color, style or alignment of the box being edited (applied with the editing) or of the selected
    /// box (one undo step), and makes them the defaults for new boxes.
    /// </summary>
    public void ApplyTextBoxFormat(double? fontSize = null, AnnotationColor? color = null, bool? bold = null, bool? italic = null, TextBoxAlignment? alignment = null)
    {
        TextStyle Change(TextStyle s) => s.With(fontSize is { } f ? TextBoxAnnotation.ClampFontSize(f) : null, color, bold, italic);
        var hasStyle = fontSize is not null || color is not null || bold is not null || italic is not null;

        // The chosen format is also the default for new boxes.
        var defaults = Change(new TextStyle(TextBoxFontSize, TextBoxFont, TextBoxColor));
        (TextBoxFontSize, TextBoxFont, TextBoxColor) = (defaults.FontSize, defaults.Font, defaults.Color);
        TextBoxAlignment = alignment ?? TextBoxAlignment;
        TextBoxDefaultsChanged?.Invoke(this, EventArgs.Empty);
        if (TextBoxFormatTarget is not { } target || AnnotationsLocked)
        {
            return;
        }

        if (_textBoxEdit is { } edit)
        {
            // Editing: the selected passage changes; without a selection, what is typed next.
            SyncContent(edit);
            var (start, length) = edit.Selection;
            if (alignment is { } a && a != edit.Box.Alignment)
            {
                PushUndo(edit);
                edit.Box = edit.Box with { Alignment = a };
            }

            if (hasStyle && length > 0)
            {
                PushUndo(edit);
                edit.Content = edit.Content.ApplyStyle(start, start + length, Change);
            }
            else if (hasStyle)
            {
                edit.TypingStyle = Change(edit.TypingStyle ?? edit.Content.StyleBefore(start));
                if (edit.Content.Length == 0)
                {
                    edit.Content = edit.Content.MapStyles(Change);
                }
            }

            edit.LastWasTyping = false;
            RenderTextBoxOverlay();
        }
        else if (SelectedAnnotation is { } s && _session is { } session)
        {
            // A selected (not edited) box: the whole text.
            var changed = hasStyle ? target.WithStyle(Change) : target;
            changed = changed with { Alignment = alignment ?? target.Alignment };
            var description = color is not null && fontSize is null && bold is null && italic is null && alignment is null ? "Textfarbe geändert" : "Textformat geändert";
            session.Model.ReplaceAnnotation(s.Page, changed, description);
        }

        TextBoxFormatTargetChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The format the toolbar shows: while editing that of the selection start, without a selection the typing style or
    /// the style before the caret; for a selected box that of its first character; else the defaults for new boxes.
    /// </summary>
    public TextStyle CurrentTextStyle
    {
        get
        {
            if (_textBoxEdit is { } edit)
            {
                var (start, length) = edit.Selection;
                return length > 0 ? edit.Content.StyleAt(start) : edit.TypingStyle ?? edit.Content.StyleBefore(start);
            }

            return TextBoxFormatTarget?.BaseStyle ?? new TextStyle(TextBoxFontSize, TextBoxFont, TextBoxColor);
        }
    }

    // ---------------------------------------------------------------- drawing

    /// <summary>Id of a stored box that must not be drawn (edited or dragged: its live version is the overlay).</summary>
    private long? HiddenTextBoxId => _textBoxEdit?.Box.Id ?? (_textBoxDrag is { Started: true } drag ? drag.Box.Id : null);

    /// <summary>Stored text boxes of a page (in page coordinates, the page matrix is pushed by the caller).</summary>
    private void DrawTextBoxes(DrawingContext dc, PageAnnotations annotations)
    {
        if (HiddenTextBoxId is not { } hidden || annotations.Find(hidden) is null)
        {
            if (TextBoxVisuals.GetPageDrawing(annotations) is { } all)
            {
                dc.DrawDrawing(all);
            }

            return;
        }

        foreach (var box in annotations.Items.OfType<TextBoxAnnotation>().Where(b => b.Id != hidden))
        {
            if (TextBoxVisuals.GetBoxDrawing(box) is { } drawing)
            {
                dc.DrawDrawing(drawing);
            }
        }
    }

    /// <summary>Frame and grips of the selected text box (view coordinates).</summary>
    private void DrawTextBoxSelection(DrawingContext dc, Core.Layout.PageTransform transform, TextBoxAnnotation box)
    {
        if (HiddenTextBoxId == box.Id)
        {
            return;
        }

        var r = transform.ToView(box.Rect);
        dc.DrawRectangle(null, AnnotationVisuals.SelectionPen, new Rect(r.X, r.Y, r.Width, r.Height));
        foreach (var (_, center) in TextBoxGeometry.Handles(box.Rect))
        {
            var c = transform.ToView(center);
            dc.DrawRectangle(GripFill, GripPen, new Rect(c.X - 3.5, c.Y - 3.5, 7, 7));
        }
    }

    /// <summary>
    /// Live overlay: the box being drawn (dashed), dragged (text at the new place) or edited (text, selection, caret,
    /// frame), recomputed from page coordinates through the current page transform, so scrolling keeps it in place.
    /// Only this visual is redrawn per key, caret blink or pointer move, never the tiles.
    /// </summary>
    private void RenderTextBoxOverlay()
    {
        using var dc = _textBoxOverlay.RenderOpen();
        if (_textBoxCreate is { } create && create.Page < PageCount)
        {
            var pageRect = PageViewRect(create.Page);
            var transform = PageTextTransform(create.Page, pageRect);
            var a = transform.ToView(create.Start);
            var b = transform.ToView(create.Current);
            DrawAliased(dc, o => o.DrawRectangle(null, AnnotationVisuals.SelectionPen, new Rect(new Point(a.X, a.Y), new Point(b.X, b.Y))));
            return;
        }

        if (_textBoxDrag is { Started: true, Rect: { } dragRect } drag && drag.Page < PageCount)
        {
            var transform = PageTextTransform(drag.Page, PageViewRect(drag.Page));
            DrawBoxContent(dc, transform, drag.Box.WithRect(dragRect));
            var r = transform.ToView(dragRect);
            DrawAliased(dc, o => o.DrawRectangle(null, AnnotationVisuals.SelectionPen, new Rect(r.X, r.Y, r.Width, r.Height)));
            return;
        }

        if (_textBoxEdit is not { } edit || edit.DisplayPage >= PageCount)
        {
            return;
        }

        PlaceTextBoxInput();
        var editTransform = PageTextTransform(edit.DisplayPage, PageViewRect(edit.DisplayPage));
        var layout = EditLayout(edit);
        var box = edit.Box.WithContent(edit.Content) with { Alignment = edit.Box.Alignment };
        var frame = box.Frame;

        // Selection under the text.
        DrawAliased(dc, o =>
        {
            o.PushClip(new RectangleGeometry(ToRect(editTransform.ToView(box.Rect))));
            foreach (var sel in layout.SelectionRects(edit.Input.SelectionStart, edit.Input.SelectionStart + edit.Input.SelectionLength))
            {
                o.DrawRectangle(TextSelectionBrush, null, ToRect(editTransform.ToView(frame.ToView(sel))));
            }

            o.Pop();
        });
        DrawBoxContent(dc, editTransform, box);
        DrawAliased(dc, o =>
        {
            if (_caretOn && edit.Input.SelectionLength == 0)
            {
                var caret = layout.CaretRect(edit.Input.CaretIndex);
                var top = editTransform.ToView(frame.ToView(new PointD(caret.X, caret.Y)));
                var bottom = editTransform.ToView(frame.ToView(new PointD(caret.X, caret.Bottom)));
                var pen = new Pen(new SolidColorBrush(AnnotationVisuals.ToColor(CurrentTextStyle.Color)), 1.2);
                o.DrawLine(pen, new Point(top.X, top.Y), new Point(bottom.X, bottom.Y));
            }

            o.DrawRectangle(null, AnnotationVisuals.SelectionPen, ToRect(editTransform.ToView(box.Rect).Inflate(1, 1)));
        });
    }

    /// <summary>
    /// Frames, caret and selection in the overlay of the live box: crisp lines without smoothing, while the text between them
    /// is smooth (the visual itself must not be aliased, decision 178).
    /// </summary>
    private static void DrawAliased(DrawingContext dc, Action<DrawingContext> draw)
    {
        var group = new DrawingGroup();
        RenderOptions.SetEdgeMode(group, EdgeMode.Aliased);
        using (var inner = group.Open())
        {
            draw(inner);
        }

        dc.DrawDrawing(group);
    }

    private static Rect ToRect(RectD r) => new(r.X, r.Y, Math.Max(0, r.Width), Math.Max(0, r.Height));

    private static void DrawBoxContent(DrawingContext dc, Core.Layout.PageTransform transform, TextBoxAnnotation box)
    {
        if (TextBoxVisuals.CreateDrawing(box) is not { } drawing)
        {
            return;
        }

        var m = transform.ToViewMatrix();
        dc.PushTransform(new MatrixTransform(m.M11, m.M12, m.M21, m.M22, m.OffsetX, m.OffsetY));
        dc.DrawDrawing(drawing);
        dc.Pop();
    }

    // ---------------------------------------------------------------- cursor, keys, context menu

    /// <summary>Cursor for text boxes: crosshair to draw, I-beam on boxes in text box mode and in the edited box, sizing over grips.</summary>
    private Cursor? TextBoxCursorAt(Point p)
    {
        if (_textBoxEdit is { } edit && edit.DisplayPage < PageCount && edit.Box.Rect.Contains(PagePointOf(edit.DisplayPage, p)))
        {
            return Cursors.IBeam;
        }

        if (Tools.Mode == ToolMode.TextBox)
        {
            return HitTextBox(p) is not null ? Cursors.IBeam : Cursors.Cross;
        }

        if (Tools.Mode != ToolMode.Select || HitTextBox(p) is not { } hit)
        {
            return null;
        }

        if (!IsSelected(_session!.PageAt(hit.Page), hit.Box))
        {
            return Cursors.Hand;
        }

        var handle = TextBoxGeometry.HitHandle(hit.Box.Rect, PagePointOf(hit.Page, p), GripSize / _layout.Scale);
        var turned = _session.PageAt(hit.Page).Rotation is 90 or 270;
        return handle switch
        {
            TextBoxHandle.Left or TextBoxHandle.Right => turned ? Cursors.SizeNS : Cursors.SizeWE,
            TextBoxHandle.Top or TextBoxHandle.Bottom => turned ? Cursors.SizeWE : Cursors.SizeNS,
            TextBoxHandle.TopLeft or TextBoxHandle.BottomRight => turned ? Cursors.SizeNESW : Cursors.SizeNWSE,
            TextBoxHandle.TopRight or TextBoxHandle.BottomLeft => turned ? Cursors.SizeNWSE : Cursors.SizeNESW,
            _ => Cursors.SizeAll,
        };
    }

    /// <summary>Enter edits the selected text box.</summary>
    private bool HandleTextBoxKey(Key key)
    {
        if (key == Key.Enter && _textBoxEdit is null && TextBoxFormatTarget is { } box && SelectedAnnotation is { } s && FindDisplayPage(s.Page) is { } page)
        {
            BeginTextBoxEdit(page, s.Page, box, isNew: false, caretAt: null);
            return true;
        }

        return false;
    }

    /// <summary>A displayed page that shows a source page (the visible one if it is shown more than once).</summary>
    private int? FindDisplayPage(PageRef key)
    {
        if (_session is not { } session)
        {
            return null;
        }

        int? found = null;
        for (var i = 0; i < PageCount; i++)
        {
            if (AnnotationStore.Key(session.PageAt(i)) == key)
            {
                found ??= i;
                if (_layout.GetPageRect(i).IntersectsWith(VisibleLayoutRect))
                {
                    return i;
                }
            }
        }

        return found;
    }

    /// <summary>Context menu on a text box: edit, delete, size, color.</summary>
    private bool BuildTextBoxContextMenu(ContextMenu menu, Point point)
    {
        if (AnnotationsLocked || _session is not { } session || HitTextBox(point) is not { } hit)
        {
            return false;
        }

        CommitTextBoxEdit();
        SetSelectedAnnotation((hit.Key, hit.Box.Id));
        var edit = new MenuItem { Header = "Bearbeiten", InputGestureText = "Enter" };
        edit.Click += (_, _) => BeginTextBoxEdit(hit.Page, hit.Key, hit.Box, isNew: false, caretAt: null);
        menu.Items.Add(edit);
        var delete = new MenuItem { Header = "Löschen", InputGestureText = "Entf" };
        delete.Click += (_, _) => session.Model.RemoveAnnotation(hit.Key, hit.Box.Id);
        menu.Items.Add(delete);
        menu.Items.Add(new Separator());
        var sizes = new MenuItem { Header = "Schriftgröße" };
        foreach (var size in TextBoxFontSizes)
        {
            var item = new MenuItem { Header = $"{size:0.#} pt", IsCheckable = true, IsChecked = Math.Abs(size - hit.Box.FontSize) < 0.01 };
            item.Click += (_, _) => ApplyTextBoxFormat(fontSize: size);
            sizes.Items.Add(item);
        }

        menu.Items.Add(sizes);
        menu.Items.Add(new MenuItem { Header = "Farbe", IsEnabled = false });
        menu.Items.Add(ColorSwatches.Create(AnnotationPalette.Pen, hit.Box.Color, color =>
        {
            menu.IsOpen = false;
            ApplyTextBoxFormat(color: color);
        }));
        return true;
    }

    /// <summary>Sizes offered in the toolbar list and the context menu (6..96 pt).</summary>
    public static readonly IReadOnlyList<double> TextBoxFontSizes = new[] { 6.0, 8, 9, 10, 11, 12, 14, 16, 18, 20, 24, 28, 32, 36, 48, 60, 72, 96 };

    // ---------------------------------------------------------------- UI test access

    /// <summary>Draws a box like a drag in text box mode (scripted UI test); returns the editor input.</summary>
    internal TextBox? CreateTextBoxForTest(Point from, Point to)
    {
        if (!ToolPress(from, 1))
        {
            return null;
        }

        ToolMove(to);
        ToolRelease(to);
        return _textBoxEdit?.Input;
    }

    /// <summary>Drags a grip or the body of the selected box (scripted UI test).</summary>
    internal void DragTextBoxForTest(Point from, Point to)
    {
        if (!ToolPress(from, 1))
        {
            return;
        }

        ToolMove(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2));
        ToolMove(to);
        ToolRelease(to);
    }

    private sealed record TextBoxCreate(int Page, PointD Start, PointD Current);

    private sealed class TextBoxDrag(int page, PageRef key, TextBoxAnnotation box, TextBoxHandle handle, PointD start, Point viewStart)
    {
        public int Page { get; } = page;

        public PageRef Key { get; } = key;

        public TextBoxAnnotation Box { get; } = box;

        public TextBoxHandle Handle { get; } = handle;

        public PointD Start { get; } = start;

        public Point ViewStart { get; } = viewStart;

        public bool Started { get; set; }

        public RectD? Rect { get; set; }
    }

    private sealed class TextBoxEdit(int displayPage, PageRef key, TextBoxAnnotation box, bool isNew, TextBox input)
    {
        public int DisplayPage { get; } = displayPage;

        public PageRef Key { get; } = key;

        /// <summary>Place, alignment and id; text and formats are in <see cref="Content"/> until the editing is confirmed.</summary>
        public TextBoxAnnotation Box { get; set; } = box;

        /// <summary>The text of <see cref="Input"/> with its formats (CR LF line breaks like the input).</summary>
        public StyledText Content { get; set; } = box.Content;

        /// <summary>Format for the next typed text (chosen without a selection), or null.</summary>
        public TextStyle? TypingStyle { get; set; }

        /// <summary>The input is being changed by the editor itself (undo, rejected input): not typing.</summary>
        public bool Applying { get; set; }

        public (int Start, int Length) Selection { get; set; }

        public bool LastWasTyping { get; set; }

        public Stack<EditSnapshot> Undo { get; } = new();

        public Stack<EditSnapshot> Redo { get; } = new();

        public bool IsNew { get; } = isNew;

        public TextBox Input { get; } = input;

        public int SelectAnchor { get; set; }

        public bool IsSelecting { get; set; }
    }

    /// <summary>Undo step inside the editing session: text with formats, alignment, selection.</summary>
    private sealed record EditSnapshot(StyledText Content, TextBoxAlignment Alignment, int SelectionStart, int SelectionLength);
}
