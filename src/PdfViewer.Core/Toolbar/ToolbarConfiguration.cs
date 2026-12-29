namespace PdfViewer.Core.Toolbar;

/// <summary>The groups of the main toolbar (phase O2, decision 101).</summary>
public enum ToolbarGroup
{
    /// <summary>Show/hide the sidebar; lives in the sidebar's header while the sidebar is shown.</summary>
    Sidebar,
    Rotate,
    Zoom,
    History,
    Page,

    /// <summary>Format of a text box (only while the text box tool is active or a text box is selected).</summary>
    TextFormat,

    /// <summary>Form fields (only for documents with form fields).</summary>
    Forms,

    /// <summary>Pen, highlighter, comment, eraser, text box.</summary>
    Tools,
    Search,
}

/// <summary>Left part (after the window edge or the sidebar) or right-aligned part of the toolbar.</summary>
public enum ToolbarSide
{
    Left,
    Right,
}

/// <summary>
/// One element of the toolbar: the x:Name of the WPF element, the name for screen readers and the tooltip (first line:
/// name and shortcut; optional second line: what it does). <see cref="IsButton"/> is false for the zoom and page fields
/// and the "von N" text, which keep their text.
/// </summary>
public sealed record ToolbarItem(string ElementName, string Name, string? Shortcut = null, string? Hint = null, bool IsButton = true)
{
    /// <summary>"Rückgängig (Strg+Z)", with the hint on a second line.</summary>
    public string ToolTip => Title + (Hint is null ? string.Empty : "\n" + Hint);

    /// <summary>"Rückgängig (Strg+Z)" or "Radieren".</summary>
    public string Title => Shortcut is null ? Name : $"{Name} ({Shortcut})";
}

/// <summary>
/// A group of the toolbar. Higher <see cref="Priority"/> stays visible longer when the window is narrow; groups with
/// <see cref="ToolbarConfiguration.Pinned"/> never move into the overflow menu. Contextual groups are shown only when
/// needed.
/// </summary>
public sealed record ToolbarGroupSpec(ToolbarGroup Group, string ElementName, ToolbarSide Side, int Priority, bool Contextual, IReadOnlyList<ToolbarItem> Items);

/// <summary>
/// The main toolbar as data (phase O2): order of the groups and elements from left to right, priorities for narrow
/// windows, names and tooltips. The app builds nothing from it but applies names and tooltips and checks the order of
/// its elements against it (UI test); <c>ToolbarConfigurationTests</c> pin the order.
/// </summary>
public static class ToolbarConfiguration
{
    /// <summary>Priority of groups that never overflow.</summary>
    public const int Pinned = 100;

    public static IReadOnlyList<ToolbarGroupSpec> Groups { get; } = new[]
    {
        new ToolbarGroupSpec(ToolbarGroup.Sidebar, "SidebarToggleHost", ToolbarSide.Left, Pinned, false, new[]
        {
            new ToolbarItem("SidebarToggle", "Seitenleiste ein-/ausblenden", "F9"),
        }),
        new ToolbarGroupSpec(ToolbarGroup.Rotate, "RotateGroup", ToolbarSide.Left, 30, false, new[]
        {
            new ToolbarItem("RotateButton", "Drehen", "Strg+R", "Markierte Seiten der Leiste, sonst die angezeigte Seite um 90° nach rechts"),
            new ToolbarItem("RotateMenuButton", "Weitere Drehungen", Hint: "Links (Strg+L), 180°, alle Seiten"),
        }),
        new ToolbarGroupSpec(ToolbarGroup.Zoom, "ZoomGroup", ToolbarSide.Left, 50, false, new[]
        {
            new ToolbarItem("ZoomOutButton", "Verkleinern", "Strg+-"),
            new ToolbarItem("ZoomBox", "Zoom", Hint: "Zoom in Prozent, Enter übernimmt, Esc stellt den alten Wert wieder her", IsButton: false),
            new ToolbarItem("ZoomInButton", "Vergrößern", "Strg++"),
        }),
        new ToolbarGroupSpec(ToolbarGroup.History, "HistoryGroup", ToolbarSide.Left, 40, false, new[]
        {
            new ToolbarItem("UndoButton", "Rückgängig", "Strg+Z"),
            new ToolbarItem("RedoButton", "Wiederherstellen", "Strg+Y"),
        }),
        new ToolbarGroupSpec(ToolbarGroup.Page, "PageGroup", ToolbarSide.Left, Pinned, false, new[]
        {
            new ToolbarItem("PageBox", "Seitenzahl", Hint: "Seitenzahl eingeben, Enter springt, Esc stellt den alten Wert wieder her", IsButton: false),
            new ToolbarItem("PageCountText", "Seitenanzahl", IsButton: false),
        }),
        new ToolbarGroupSpec(ToolbarGroup.TextFormat, "TextFormatGroup", ToolbarSide.Left, 70, true, new[]
        {
            new ToolbarItem("TextBoxSizeBox", "Schriftgröße", Hint: "In pt (6 bis 96)", IsButton: false),
            new ToolbarItem("TextBoxSizeUp", "Schrift größer"),
            new ToolbarItem("TextBoxSizeDown", "Schrift kleiner"),
            new ToolbarItem("TextBoxColorButton", "Schriftfarbe"),
            new ToolbarItem("TextBoxBoldButton", "Fett", Hint: "Helvetica-Bold"),
            new ToolbarItem("TextBoxItalicButton", "Kursiv", Hint: "Helvetica-Oblique"),
            new ToolbarItem("TextBoxAlignLeft", "Linksbündig"),
            new ToolbarItem("TextBoxAlignCenter", "Zentriert"),
            new ToolbarItem("TextBoxAlignRight", "Rechtsbündig"),
        }),
        new ToolbarGroupSpec(ToolbarGroup.Forms, "FormsGroup", ToolbarSide.Left, 60, true, new[]
        {
            new ToolbarItem("FormHighlightButton", "Formularfelder hervorheben", Hint: "Hellblauer Hintergrund für alle Felder"),
            new ToolbarItem("FormResetButton", "Formular zurücksetzen", Hint: "Alle Felder auf ihre Standardwerte (mit Rückfrage, Strg+Z macht es rückgängig)"),
        }),
        new ToolbarGroupSpec(ToolbarGroup.Tools, "ToolsGroup", ToolbarSide.Right, 80, false, new[]
        {
            new ToolbarItem("PenButton", "Stift", Hint: "Freihand zeichnen (Maus, Stift oder Touch); Esc beendet"),
            new ToolbarItem("PenMenuButton", "Stifteinstellungen", Hint: "Farbe, Strichstärke und Deckkraft"),
            new ToolbarItem("HighlighterButton", "Textmarker", "Strg+H", "Markiert die Textauswahl; ohne Auswahl Textmarker-Modus ein/aus (Esc beendet)"),
            new ToolbarItem("HighlighterMenuButton", "Textmarkerfarbe"),
            new ToolbarItem("CommentButton", "Kommentar", "Strg+M", "Kommentiert die Textauswahl; ohne Auswahl einen Bereich aufziehen (Esc beendet)"),
            new ToolbarItem("EraserButton", "Radieren", Hint: "Klick oder Ziehen über einen Strich entfernt ihn ganz; Esc beendet"),
            new ToolbarItem("TextBoxButton", "Textfeld", Hint: "Rechteck aufziehen (Klick: Standardgröße) und Text eingeben; Esc bestätigt, erneut Esc beendet"),
        }),
        new ToolbarGroupSpec(ToolbarGroup.Search, "SearchGroup", ToolbarSide.Right, Pinned, false, new[]
        {
            new ToolbarItem("SearchButton", "Suchen", "Strg+F"),
            new ToolbarItem("CommentPaneButton", "Alle Kommentare", "F8", "Kommentarleiste rechts neben der Seite ein-/ausblenden"),
        }),
    };

    /// <summary>All elements from left to right (left part, then the right part).</summary>
    public static IEnumerable<ToolbarItem> Items =>
        Groups.OrderBy(g => g.Side).SelectMany(g => g.Items);

    public static ToolbarGroupSpec Get(ToolbarGroup group) => Groups.First(g => g.Group == group);

    public static ToolbarItem Item(string elementName) => Items.First(i => i.ElementName == elementName);
}
