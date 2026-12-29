using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Form fields in the main view. The widgets are drawn into the tiles by PDFium (FPDF_FFLDraw, decision 42); a change
/// of a value or of the field highlight changes the tile revision of the affected pages only, so only their tiles are
/// requested again (like highlights).
/// <para>
/// Filling (select mode only, decision 45): a click on an editable field focuses it. Only the focused text field, combo
/// box or list box gets a WPF control, on an own layer above the page, placed and rotated through the page transform
/// and scaled with the zoom; all other fields stay tile content. Checkboxes and radio buttons have no control: click or
/// space toggles them. Focus, pending input, commit and cancel are <see cref="FormFocus"/> (Core); a committed value is
/// one step of the central undo stack.
/// </para>
/// </summary>
public sealed partial class PdfCanvas
{
    private static readonly Brush EditorBorderBrush = Theme.DesignTokens.EditChromeBrush;
    private static readonly Pen FormFocusPen = Theme.DesignTokens.FrozenPen(Theme.DesignTokens.EditChrome, 1.5, DashStyles.Dash);

    private readonly Canvas _editorLayer = new();
    private FrameworkElement? _editor;
    private bool _closingEditor;

    /// <summary>Raised on the UI thread when form models were read or the field display changed (window: hint bar).</summary>
    public event EventHandler? FormsChanged;

    /// <summary>Focus and pending input of the form fields.</summary>
    public FormFocus FormFocus { get; } = new();

    /// <summary>The control of the focused field (scripted UI test), or null.</summary>
    internal FrameworkElement? FormEditorForTest => _editor;

    protected override IEnumerator LogicalChildren => new object[] { _editorLayer }.GetEnumerator();

    private void AttachForms(DocumentSession? old, DocumentSession? session)
    {
        EnsureEditorLayer();
        CloseFormEditor(commit: false);
        FormFocus.Clear();
        if (old is not null)
        {
            old.FormModelLoaded -= OnFormModelLoaded;
            old.FormDisplayChanged -= OnFormDisplayChanged;
            old.Reloaded -= OnFormDisplayChanged;
            old.Model.FormValuesChanged -= OnFormValuesChanged;
        }

        if (session is not null)
        {
            session.FormModelLoaded += OnFormModelLoaded;
            session.FormDisplayChanged += OnFormDisplayChanged;
            session.Reloaded += OnFormDisplayChanged; // everything visible is requested again
            session.Model.FormValuesChanged += OnFormValuesChanged;
        }

        FormsChanged?.Invoke(this, EventArgs.Empty);
    }

    private bool _editorLayerAdded;

    private void EnsureEditorLayer()
    {
        if (_editorLayerAdded)
        {
            return;
        }

        _editorLayerAdded = true;
        AddVisualChild(_editorLayer);
        AddLogicalChild(_editorLayer);
    }

    /// <summary>Worker thread: only post.</summary>
    private void OnFormModelLoaded(FormModel model) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
    {
        InvalidateVisual();
        ScheduleUpdate();
        FormsChanged?.Invoke(this, EventArgs.Empty);
    });

    private void OnFormDisplayChanged(object? sender, EventArgs e)
    {
        InvalidateVisual();
        ScheduleUpdate();
        FormsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnFormValuesChanged(object? sender, FormValuesChangedEventArgs e)
    {
        InvalidateVisual();
        ScheduleUpdate();
    }

    /// <summary>The page list changed: display indices of the focus are no longer valid.</summary>
    private void OnPagesChangedForForms()
    {
        CloseFormEditor(commit: true);
        FormFocus.Clear();
    }

    // ---------------------------------------------------------------- hit testing

    /// <summary>The form widget under a view point (any field, also read-only), or null.</summary>
    private FormTarget? HitFormWidget(Point viewPoint)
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
        if (session.FormOf(pageRef.SourceId) is not { HasFields: true } model)
        {
            return null;
        }

        return model.HitTest(pageRef.SourcePageIndex, _layout.ToPagePoint(page, layoutPoint)) is { } hit
            ? new FormTarget(page, pageRef.SourceId, hit.Field, hit.Widget)
            : null;
    }

    private bool CanFillForm(FormTarget target) =>
        !AnnotationsLocked && target.Field.IsEditable && _session?.FormOf(target.SourceId) is { IsEditable: true };

    /// <summary>Cursor over a field in select mode: I-beam for text, hand for checkboxes, radio buttons and lists.</summary>
    private Cursor? FormCursorAt(Point p) =>
        HitFormWidget(p) is { } target && CanFillForm(target)
            ? target.Field.Type == FormFieldType.Text ? Cursors.IBeam : Cursors.Hand
            : null;

    // ---------------------------------------------------------------- pointer

    /// <summary>
    /// Left button in select mode, before annotations and text (decision 45). Returns true if a field took the click.
    /// A click elsewhere commits the focused field and ends its focus.
    /// </summary>
    private bool FormPress(Point p)
    {
        if (Tools.Mode != ToolMode.Select || _session is null)
        {
            return false;
        }

        if (HitFormWidget(p) is not { } target || !CanFillForm(target))
        {
            if (FormFocus.HasFocus)
            {
                EndFormFocus(commit: true);
            }

            return false;
        }

        FocusFormField(target);
        if (target.Field.IsCheckable)
        {
            ToggleFocusedCheckable();
        }
        else if (_editor is ComboBox { IsEditable: false } combo)
        {
            combo.IsDropDownOpen = true;
        }

        return true;
    }

    // ---------------------------------------------------------------- focus and editors

    /// <summary>Focuses a field: commits the previous one, opens the editor, scrolls it into view.</summary>
    internal void FocusFormField(FormTarget target)
    {
        if (_session is not { } session)
        {
            return;
        }

        if (FormFocus.Target is { } current && current.SameWidget(target) && (_editor is not null || target.Field.IsCheckable))
        {
            _editor?.Focus();
            return;
        }

        CloseFormEditor(commit: true);
        if (!FormFocus.Focus(target, session.Model.FormValues.ValueOf(target.SourceId, target.Field)))
        {
            return;
        }

        EnsureWidgetVisible(target);
        OpenFormEditor(target, FormFocus.Original ?? FormValue.Empty);
        InvalidateVisual();
    }

    /// <summary>Tab / Shift+Tab: commit and move to the next field in tab order (across pages, wrapping).</summary>
    internal bool MoveFormFocus(bool forward)
    {
        if (_session is not { } session)
        {
            return false;
        }

        var order = FormNavigator.TabOrder(session.Model.Pages, session.FormOf, session.Model.FormValues);
        CommitFormEdit();
        var next = FormNavigator.Next(order, FormFocus.Target, forward, Math.Max(0, CurrentPage));
        if (next is not { } target)
        {
            return false;
        }

        FocusFormField(target);
        if (_editor is null)
        {
            Focus(); // checkbox or radio button: keyboard stays with the canvas (space toggles)
        }

        return true;
    }

    /// <summary>Commits pending input and ends the focus.</summary>
    internal void EndFormFocus(bool commit)
    {
        CloseFormEditor(commit);
        if (!commit)
        {
            FormFocus.Cancel();
        }

        FormFocus.Clear();
        InvalidateVisual();
    }

    /// <summary>Stores a pending value as one undo step (if it differs from the value at focus time).</summary>
    private void CommitFormEdit()
    {
        if (_session is { } session && FormFocus.Commit() is { } change)
        {
            session.Model.SetFormValue(change.Target.SourceId, change.Target.Field.Name, change.Value, $"Feld „{change.Target.Field.Name}“ ausgefüllt");
        }
    }

    /// <summary>Click or space on the focused checkbox or radio button: the new value is stored at once.</summary>
    private void ToggleFocusedCheckable()
    {
        if (_session is not { } session || FormFocus.Target is not { Field.IsCheckable: true } target)
        {
            return;
        }

        var current = session.Model.FormValues.ValueOf(target.SourceId, target.Field);
        var value = FormFocus.Toggle(target, current);
        if (!value.Equals(current))
        {
            session.Model.SetFormValue(target.SourceId, target.Field.Name, value, value.CheckedControl < 0 ? $"„{target.Field.Name}“ abgewählt" : $"„{target.Field.Name}“ gewählt");
        }
    }

    private void OpenFormEditor(FormTarget target, FormValue value)
    {
        var field = target.Field;
        FrameworkElement? editor = field.Type switch
        {
            FormFieldType.Text when field.IsPassword => CreatePasswordEditor(value),
            FormFieldType.Text => CreateTextEditor(field, value),
            FormFieldType.ComboBox => CreateComboEditor(field, value),
            FormFieldType.ListBox => CreateListEditor(field, value),
            _ => null,
        };

        if (editor is null)
        {
            return;
        }

        _editor = editor;
        editor.PreviewKeyDown += OnEditorPreviewKeyDown;
        editor.LostKeyboardFocus += OnEditorLostKeyboardFocus;
        _editorLayer.Children.Add(editor);
        PlaceFormEditor();
        editor.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (ReferenceEquals(_editor, editor))
            {
                editor.Focus();
                IInputElement target = editor;
                if (editor is ComboBox { IsEditable: true } c && c.Template?.FindName("PART_EditableTextBox", c) is TextBox inner)
                {
                    target = inner;
                }

                Keyboard.Focus(target);
            }
        });
    }

    private TextBox CreateTextEditor(FormField field, FormValue value)
    {
        var box = new TextBox
        {
            Text = value.Text.Replace("\n", Environment.NewLine, StringComparison.Ordinal),
            MaxLength = field.MaxLength,
            AcceptsReturn = field.IsMultiline,
            TextWrapping = field.IsMultiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalContentAlignment = field.IsMultiline ? VerticalAlignment.Top : VerticalAlignment.Center,
            TextAlignment = field.Alignment switch { 1 => TextAlignment.Center, 2 => TextAlignment.Right, _ => TextAlignment.Left },
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
        };
        StyleEditor(box, field);
        box.CaretIndex = box.Text.Length;
        box.TextChanged += (_, _) => FormFocus.Edit(box.Text);
        return box;
    }

    private PasswordBox CreatePasswordEditor(FormValue value)
    {
        var box = new PasswordBox { Password = value.Text, VerticalContentAlignment = VerticalAlignment.Center };
        if (FormFocus.Target is { } target)
        {
            StyleEditor(box, target.Field);
            box.MaxLength = target.Field.MaxLength;
        }

        box.PasswordChanged += (_, _) => FormFocus.Edit(box.Password);
        return box;
    }

    private ComboBox CreateComboEditor(FormField field, FormValue value)
    {
        var combo = new ComboBox { IsEditable = field.IsEditableCombo, ItemsSource = field.Options, IsTextSearchEnabled = true };
        StyleEditor(combo, field);
        var index = FormValueLogic.IndexOfOption(field, value.Text);
        if (index >= 0)
        {
            combo.SelectedIndex = index;
        }
        else if (combo.IsEditable)
        {
            combo.Text = value.Text;
        }

        combo.SelectionChanged += (_, _) =>
        {
            if (FormValueLogic.SelectOption(field, combo.SelectedIndex) is { } option && !combo.IsEditable)
            {
                FormFocus.Edit(option);
                CommitFormEdit(); // picking an option from the list is a confirmed value
            }
        };
        combo.DropDownClosed += (_, _) =>
        {
            if (combo.IsEditable && combo.SelectedIndex >= 0)
            {
                FormFocus.Edit(field.Options[combo.SelectedIndex]);
                CommitFormEdit();
            }
        };
        if (combo.IsEditable)
        {
            combo.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => FormFocus.Edit(combo.Text)));
        }

        return combo;
    }

    private ListBox CreateListEditor(FormField field, FormValue value)
    {
        var list = new ListBox { ItemsSource = field.Options, SelectionMode = field.IsMultiSelect ? SelectionMode.Extended : SelectionMode.Single };
        StyleEditor(list, field);
        list.Loaded += (_, _) =>
        {
            foreach (var i in value.Selected.Where(i => i < field.Options.Count))
            {
                list.SelectedItems.Add(list.Items[i]);
            }
        };
        list.SelectionChanged += (_, _) =>
        {
            var indices = list.SelectedItems.Cast<object>().Select(item => list.Items.IndexOf(item));
            FormFocus.Edit(FormValue.OfSelection(indices));
        };
        return list;
    }

    private static void StyleEditor(Control control, FormField field)
    {
        control.FontFamily = new FontFamily("Arial"); // metric-compatible with Helvetica, the usual form font
        control.Background = Brushes.White;
        control.BorderBrush = EditorBorderBrush;
        control.BorderThickness = new Thickness(1);
        control.Padding = new Thickness(1, 0, 1, 0);
        var c = field.TextColor;
        control.Foreground = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        control.Tag = field;
    }

    /// <summary>
    /// Places the editor exactly on the widget: sized in the widget's own (unrotated) orientation at the current zoom and
    /// mapped with the page transform, so it follows scrolling, zooming and page rotation. Called on every frame.
    /// </summary>
    private void PlaceFormEditor()
    {
        if (_editor is null || FormFocus.Target is not { } target || target.DisplayPage >= PageCount)
        {
            return;
        }

        var scale = _layout.Scale;
        var rect = target.Widget.Rect;
        var transform = PageTextTransform(target.DisplayPage, PageViewRect(target.DisplayPage));
        var m = transform.ToViewMatrix();
        var origin = transform.ToView(new PointD(rect.Left, rect.Top));
        _editor.Width = Math.Max(4, rect.Width * scale);
        _editor.Height = Math.Max(4, rect.Height * scale);
        _editor.RenderTransform = new MatrixTransform(m.M11 / scale, m.M12 / scale, m.M21 / scale, m.M22 / scale, origin.X, origin.Y);
        if (_editor is Control control && control.Tag is FormField field)
        {
            control.FontSize = Math.Max(1, FormValueLogic.EditorFontSize(field, rect.Height) * scale);
        }

        Canvas.SetLeft(_editor, 0);
        Canvas.SetTop(_editor, 0);
    }

    private void CloseFormEditor(bool commit)
    {
        if (_editor is not { } editor)
        {
            if (commit)
            {
                CommitFormEdit();
            }

            return;
        }

        _closingEditor = true;
        try
        {
            if (commit)
            {
                CommitFormEdit();
            }

            _editor = null;
            editor.PreviewKeyDown -= OnEditorPreviewKeyDown;
            editor.LostKeyboardFocus -= OnEditorLostKeyboardFocus;
            var hadFocus = editor.IsKeyboardFocusWithin;
            _editorLayer.Children.Remove(editor);
            if (hadFocus)
            {
                Focus();
            }
        }
        finally
        {
            _closingEditor = false;
        }
    }

    private void OnEditorPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var field = FormFocus.Target?.Field;
        switch (key)
        {
            case Key.Tab:
                MoveFormFocus(forward: (Keyboard.Modifiers & ModifierKeys.Shift) == 0);
                e.Handled = true;
                break;
            case Key.Escape:
                if (sender is ComboBox { IsDropDownOpen: true } open)
                {
                    open.IsDropDownOpen = false;
                    e.Handled = true;
                    break;
                }

                EndFormFocus(commit: false); // the pending input is dropped
                e.Handled = true;
                break;
            case Key.Enter when field is { IsMultiline: false } && sender is not ListBox && sender is not ComboBox { IsDropDownOpen: true }:
                EndFormFocus(commit: true);
                e.Handled = true;
                break;
        }
    }

    /// <summary>Focus went elsewhere (click on the page, another control): the value is taken over.</summary>
    private void OnEditorLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_closingEditor || !ReferenceEquals(sender, _editor) || _editor is null)
        {
            return;
        }

        // Inside the editor (e.g. the text box of an editable combo box) or its drop-down: still editing.
        if (_editor.IsKeyboardFocusWithin || (_editor is ComboBox { IsDropDownOpen: true }) || (e.NewFocus is DependencyObject d && IsWithin(d, _editor)))
        {
            return;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (ReferenceEquals(sender, _editor) && !_editor!.IsKeyboardFocusWithin && _editor is not ComboBox { IsDropDownOpen: true })
            {
                EndFormFocus(commit: true);
            }
        });
    }

    private static bool IsWithin(DependencyObject element, DependencyObject ancestor)
    {
        for (var d = element; d is not null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (ReferenceEquals(d, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True if a key event comes from an editor on the editor layer: the form field editor or the hidden input of a text
    /// box. The canvas must not treat their keys as shortcuts (Space would page down, Del delete the selected box).
    /// </summary>
    private bool IsFromEditor(object? source) => source is DependencyObject d && IsWithin(d, _editorLayer);

    /// <summary>Keys for fields when the canvas has the keyboard: Tab, Space on a checkbox, Esc.</summary>
    private bool HandleFormKey(Key key)
    {
        if (Tools.Mode != ToolMode.Select || _session is not { } session)
        {
            return false;
        }

        switch (key)
        {
            case Key.Tab when session.FormModels.Any(m => m.IsEditable && m.HasFields):
                return MoveFormFocus(forward: (Keyboard.Modifiers & ModifierKeys.Shift) == 0);
            case Key.Space when FormFocus.Target is { Field.IsCheckable: true }:
                ToggleFocusedCheckable();
                return true;
            case Key.Escape when FormFocus.HasFocus:
                EndFormFocus(commit: false);
                return true;
            default:
                return false;
        }
    }

    // ---------------------------------------------------------------- drawing

    /// <summary>Dashed frame around the focused widget (checkboxes and radio buttons have no editor to show the focus).</summary>
    private void DrawFormFocus(DrawingContext dc, int page, Rect pageViewRect)
    {
        if (FormFocus.Target is not { } target || target.DisplayPage != page)
        {
            return;
        }

        var r = PageTextTransform(page, pageViewRect).ToView(target.Widget.Rect).Inflate(2, 2);
        dc.DrawRectangle(null, FormFocusPen, new Rect(r.X, r.Y, r.Width, r.Height));
    }

    private void EnsureWidgetVisible(FormTarget target)
    {
        if (target.DisplayPage >= PageCount)
        {
            return;
        }

        EnsureVisible(target.DisplayPage, target.Widget.Rect);
    }

    /// <summary>Scrolls as little as needed to show a rectangle of a page (page coordinates).</summary>
    private void EnsureVisible(int page, RectD pageRect)
    {
        var r = _layout.ToLayoutRect(page, pageRect);
        var visible = VisibleLayoutRect;
        if (r.Top >= visible.Top && r.Bottom <= visible.Bottom && r.Left >= visible.Left && r.Right <= visible.Right)
        {
            return;
        }

        const double margin = 40;
        var y = r.Top < visible.Top || r.Height > visible.Height ? r.Top - margin : r.Bottom > visible.Bottom ? r.Bottom + margin - _viewport.Height : _offset.Y;
        var x = r.Left < visible.Left ? r.Left - margin + HorizontalShift : r.Right > visible.Right ? r.Right + margin - _viewport.Width + HorizontalShift : _offset.X;
        SetOffset(new Vector(x, y));
    }

    // ---------------------------------------------------------------- reset

    /// <summary>"Formular zurücksetzen": every editable field to its default value, one undo step. Returns false if nothing changed.</summary>
    public bool ResetForms()
    {
        if (_session is not { } session || AnnotationsLocked)
        {
            return false;
        }

        EndFormFocus(commit: false);
        return session.Model.SetFormValues(FormValueLogic.ResetValues(session.FormModels), "Formular zurückgesetzt");
    }

    // ---------------------------------------------------------------- UI test access

    /// <summary>Clicks a widget (scripted UI test): view point at the widget's center.</summary>
    internal Point WidgetCenterForTest(int page, FormWidget widget) => PageToViewPoint(page, widget.Rect.Center);

    /// <summary>Simulates a click on a view point through the press path (scripted UI test).</summary>
    internal bool FormPressForTest(Point p) => FormPress(p);
}
