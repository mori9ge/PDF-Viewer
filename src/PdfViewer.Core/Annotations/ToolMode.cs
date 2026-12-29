namespace PdfViewer.Core.Annotations;

/// <summary>Exclusive tool modes of the main view.</summary>
public enum ToolMode
{
    /// <summary>Normal: select text, click annotations to select them.</summary>
    Select,

    /// <summary>Every text selection is highlighted when the mouse is released.</summary>
    Highlighter,

    /// <summary>Dragging draws a freehand stroke; text selection is off.</summary>
    Pen,

    /// <summary>Clicking or dragging over strokes removes them; text selection is off.</summary>
    Eraser,

    /// <summary>Dragging draws a text box (a click gives the default size); text selection is off.</summary>
    TextBox,

    /// <summary>Dragging marks an area to comment on (scans, figures); text selection is off.</summary>
    Comment,
}

/// <summary>
/// State machine of the tool modes: exactly one is active. Choosing the active mode again or pressing Esc returns to
/// <see cref="ToolMode.Select"/>. The app shows the state (toolbar, cursor); the rules live here and are tested.
/// </summary>
public sealed class ToolModeState
{
    public ToolMode Mode { get; private set; } = ToolMode.Select;

    /// <summary>Raised after the mode changed (old mode as argument).</summary>
    public event EventHandler<ToolMode>? Changed;

    /// <summary>Text can be selected (select and highlighter mode).</summary>
    public bool AllowsTextSelection => Mode is ToolMode.Select or ToolMode.Highlighter;

    /// <summary>The pointer draws or erases instead of selecting.</summary>
    public bool CapturesPointer => Mode is ToolMode.Pen or ToolMode.Eraser or ToolMode.TextBox or ToolMode.Comment;

    /// <summary>Activates <paramref name="mode"/>; activating the current mode (other than Select) toggles back to Select.</summary>
    public void Toggle(ToolMode mode) => Set(mode == Mode ? ToolMode.Select : mode);

    /// <summary>Activates <paramref name="mode"/> (no toggling).</summary>
    public void Set(ToolMode mode)
    {
        if (mode == Mode)
        {
            return;
        }

        var old = Mode;
        Mode = mode;
        Changed?.Invoke(this, old);
    }

    /// <summary>Esc: back to the select mode. Returns true if the mode changed.</summary>
    public bool Escape()
    {
        if (Mode == ToolMode.Select)
        {
            return false;
        }

        Set(ToolMode.Select);
        return true;
    }
}
