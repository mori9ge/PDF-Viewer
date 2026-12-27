using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using PdfViewer.App.Theme;
using PdfViewer.Core.Annotations;

namespace PdfViewer.App;

/// <summary>
/// The text of the comment card (decision 185): a WPF rich text field that knows exactly what a comment can hold, bold, italic and
/// underlined text. Everything else its base class offers (lists, alignment, font sizes, pasted formats and pictures) is switched off,
/// so nothing appears that would be gone after saving.
/// </summary>
internal sealed class CommentEditor : RichTextBox
{
    private static readonly HashSet<ICommand> Blocked = new()
    {
        EditingCommands.ToggleBullets, EditingCommands.ToggleNumbering, EditingCommands.ToggleSubscript, EditingCommands.ToggleSuperscript,
        EditingCommands.IncreaseFontSize, EditingCommands.DecreaseFontSize, EditingCommands.IncreaseIndentation, EditingCommands.DecreaseIndentation,
        EditingCommands.AlignLeft, EditingCommands.AlignCenter, EditingCommands.AlignRight, EditingCommands.AlignJustify,
    };

    private CommentContent? _comment;

    public CommentEditor()
    {
        var paragraph = new Style(typeof(Paragraph));
        paragraph.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0)));
        Document.Resources.Add(typeof(Paragraph), paragraph);
        Document.PagePadding = new Thickness(0);
        Document.SetResourceReference(TextElement.FontFamilyProperty, ThemeKeys.Font);
        Document.SetResourceReference(TextElement.FontSizeProperty, ThemeKeys.FontSizeBody);
        Document.SetResourceReference(TextElement.ForegroundProperty, ThemeKeys.TextPrimary);
        DataObject.AddPastingHandler(this, OnPasting);
        CommandManager.AddPreviewCanExecuteHandler(this, OnPreviewCanExecute);
    }

    /// <summary>What the field shows. Setting it forgets the undo steps: those of another comment must not come back.</summary>
    public CommentContent Comment
    {
        get => _comment ??= Read();
        set
        {
            Document.Blocks.Clear();
            var line = new Paragraph();
            Document.Blocks.Add(line);
            foreach (var (text, style) in value.Pieces())
            {
                var parts = text.Split('\n');
                for (var i = 0; i < parts.Length; i++)
                {
                    if (i > 0)
                    {
                        line = new Paragraph();
                        Document.Blocks.Add(line);
                    }

                    if (parts[i].Length > 0)
                    {
                        line.Inlines.Add(Format(new Run(parts[i]), style));
                    }
                }
            }

            CaretPosition = Document.ContentEnd;
            var undo = IsUndoEnabled;
            IsUndoEnabled = false;
            IsUndoEnabled = undo;
        }
    }

    /// <summary>The text without its formats; setting it removes them (UI test).</summary>
    public string Text
    {
        get => Comment.Text;
        set => Comment = CommentContent.Create(value, Array.Empty<CommentRun>());
    }

    /// <summary>The formats that all of the selection has, or that typed text will get.</summary>
    public CommentStyle SelectedStyle
    {
        get
        {
            var style = Selection.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight weight && weight >= FontWeights.SemiBold ? CommentStyle.Bold : CommentStyle.None;
            style |= Selection.GetPropertyValue(TextElement.FontStyleProperty) is FontStyle font && font != FontStyles.Normal ? CommentStyle.Italic : CommentStyle.None;
            return style | (IsUnderlined(Selection.GetPropertyValue(Inline.TextDecorationsProperty)) ? CommentStyle.Underline : CommentStyle.None);
        }
    }

    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        _comment = null;
        base.OnTextChanged(e);
    }

    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        e.Handled = Room < 1;
        base.OnPreviewTextInput(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift && !IsReadOnly && Room < 1)
        {
            e.Handled = true; // neither is a text input
        }

        base.OnPreviewKeyDown(e);
    }

    /// <summary>How many characters still fit when the selection is replaced.</summary>
    private int Room => CommentText.MaxLength - Comment.Text.Length + (Selection.IsEmpty ? 0 : Selection.Text.Length);

    internal static Run Format(Run run, CommentStyle style)
    {
        if (style.HasFlag(CommentStyle.Bold))
        {
            run.FontWeight = FontWeights.Bold;
        }

        if (style.HasFlag(CommentStyle.Italic))
        {
            run.FontStyle = FontStyles.Italic;
        }

        if (style.HasFlag(CommentStyle.Underline))
        {
            run.TextDecorations = TextDecorations.Underline;
        }

        return run;
    }

    private static bool IsUnderlined(object? decorations) =>
        decorations is TextDecorationCollection list && list.Any(d => d.Location == TextDecorationLocation.Underline);

    private CommentContent Read()
    {
        var text = new System.Text.StringBuilder();
        var runs = new List<CommentRun>();
        void Add(string piece, CommentStyle style)
        {
            text.Append(piece);
            runs.Add(new CommentRun(piece.Length, style));
        }

        void AddInlines(InlineCollection inlines, CommentStyle underline)
        {
            foreach (var inline in inlines)
            {
                var decoration = IsUnderlined(inline.TextDecorations) ? CommentStyle.Underline : underline; // the only format that is not inherited
                switch (inline)
                {
                    case Run run:
                        Add(run.Text, decoration | (run.FontWeight >= FontWeights.SemiBold ? CommentStyle.Bold : 0) | (run.FontStyle != FontStyles.Normal ? CommentStyle.Italic : 0));
                        break;
                    case LineBreak:
                        Add("\n", CommentStyle.None);
                        break;
                    case Span span:
                        AddInlines(span.Inlines, decoration);
                        break;
                }
            }
        }

        var first = true;
        foreach (var line in Document.Blocks.OfType<Paragraph>())
        {
            if (!first)
            {
                Add("\n", CommentStyle.None);
            }

            first = false;
            AddInlines(line.Inlines, CommentStyle.None);
        }

        return CommentContent.Create(text.ToString(), runs);
    }

    private static void OnPreviewCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        if (Blocked.Contains(e.Command))
        {
            e.CanExecute = false;
            e.Handled = true;
        }
    }

    /// <summary>Only text comes in, in the format of the place, and only as much as fits.</summary>
    private void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.SourceDataObject.GetData(DataFormats.UnicodeText, autoConvert: true) is not string { Length: > 0 } text)
        {
            e.CancelCommand();
            return;
        }

        text = CommentText.Normalize(text);
        var room = Math.Max(0, Room);
        var fits = text.Length <= room ? text : text[..(room > 0 && char.IsHighSurrogate(text[room - 1]) ? room - 1 : room)];
        e.DataObject = new DataObject(DataFormats.UnicodeText, fits.Replace("\n", "\r\n", StringComparison.Ordinal));
        e.FormatToApply = DataFormats.UnicodeText;
    }
}
