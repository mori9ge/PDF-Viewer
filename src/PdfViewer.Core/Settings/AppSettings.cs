using PdfViewer.Core.Annotations;
using PdfViewer.Core.Printing;
using PdfViewer.Core.Scrolling;
using PdfViewer.Core.Theming;

namespace PdfViewer.Core.Settings;

/// <summary>Where "Datei öffnen" puts a document when the window already shows one (decision 63).</summary>
/// <summary>What the sidebar shows (L5): page thumbnails or the table of contents of the document.</summary>
public enum SidebarView
{
    Thumbnails,

    /// <summary>The outline; documents without one show thumbnails while this choice is kept.</summary>
    Outline,
}

public enum OpenTarget
{
    /// <summary>As a new tab in the same window (default).</summary>
    NewTab,

    /// <summary>In a new window (with several files: one new window with all of them as tabs).</summary>
    NewWindow,
}

/// <summary>
/// User settings, persisted as JSON in <c>%APPDATA%\PdfViewer\settings.json</c> by <see cref="SettingsStore"/>. Missing
/// keys (files of older versions) get the defaults of the property initializers; <see cref="Normalize"/> corrects
/// invalid values. One instance per process is shared by all windows (changes apply everywhere at once).
/// </summary>
public sealed class AppSettings
{
    /// <summary>Version written by this build (older files are migrated when loaded).</summary>
    public const int CurrentVersion = 3;

    public const double MinSidebarWidth = 80;
    public const double MaxSidebarWidth = 520;

    /// <summary>
    /// Format version of the file: 1 (or missing) = before tabs, 2 = with tabs and the settings window, 3 = with
    /// <see cref="ConfirmBeforeOpeningLinks"/> (J4.5).
    /// </summary>
    public int SettingsVersion { get; set; } = CurrentVersion;

    // ---------------------------------------------------------------- display ("Anzeige")

    /// <summary>"Erscheinungsbild": like Windows, light or dark (decision 160).</summary>
    public AppearanceMode Appearance { get; set; } = AppearanceMode.System;

    /// <summary>"Wenn bereits eine PDF geöffnet ist, neue PDF öffnen in": new tab or new window.</summary>
    public OpenTarget OpenNewDocumentsIn { get; set; } = OpenTarget.NewTab;

    /// <summary>Wheel speed of the main view in percent (25..300).</summary>
    public double MainScrollSpeedPercent { get; set; } = ScrollSpeedCalculator.DefaultPercent;

    /// <summary>Wheel speed of the sidebar in percent (25..300).</summary>
    public double SidebarScrollSpeedPercent { get; set; } = ScrollSpeedCalculator.DefaultPercent;

    /// <summary>Short easing of wheel notches (about 120 ms).</summary>
    public bool SmoothScrolling { get; set; } = true;

    /// <summary>Form fields are drawn with a light blue background.</summary>
    public bool HighlightFormFields { get; set; } = true;

    /// <summary>Thumbnail size step of the sidebar: 0 small, 1 medium, 2 large.</summary>
    public int ThumbnailSize { get; set; } = 1;

    // ---------------------------------------------------------------- general ("Allgemein")

    /// <summary>Saving burns form fields into the page content (the fields disappear); off: forms stay fillable where possible.</summary>
    public bool FlattenFormsOnSave { get; set; }

    /// <summary>
    /// "Vor dem Öffnen von Links nachfragen" (J4.4/J4.5): the confirmation dialog before an http(s) link is opened. Off
    /// after "Nicht mehr fragen"; the link policy applies either way, and addresses with a warning are always confirmed.
    /// </summary>
    public bool ConfirmBeforeOpeningLinks { get; set; } = true;

    /// <summary>
    /// "Name in Kommentaren" (decision 185): stands above own comments and is written into the file with them. Empty (default): no name;
    /// the viewer never takes the name of the Windows account on its own.
    /// </summary>
    public string CommentAuthor { get; set; } = string.Empty;

    /// <summary>"Beim Start die zuletzt geöffneten Dateien wieder öffnen" (paths only, no unsaved changes).</summary>
    public bool RestoreOpenFiles { get; set; }

    /// <summary>
    /// "Automatisch nach Updates suchen" (decision 150): on by default, only the installed version ever looks. Off stops the
    /// automatic checks; "Jetzt nach Updates suchen" still works.
    /// </summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>
    /// "Suchindex auf der Festplatte zwischenspeichern" (decision 72): the search text of opened files is kept in
    /// %LOCALAPPDATA% and reused when the unchanged file is opened again. Off by default: the files contain the documents'
    /// text; switching it off deletes them.
    /// </summary>
    public bool CacheSearchIndex { get; set; }

    /// <summary>
    /// Version of the license terms the user agreed to at a start (<see cref="About.LicenseAgreement"/>, decision 156);
    /// 0 = never. Not part of any settings page and never reset by "Auf Standard zurücksetzen".
    /// </summary>
    public int AcceptedLicenseTerms { get; set; }

    /// <summary>Most entries of <see cref="LastOpenFiles"/>: the start reopens each as a tab (decision 110).</summary>
    public const int MaxLastOpenFiles = 100;

    /// <summary>
    /// Files of the window closed last, in tab order (written when the last window closes). Only while
    /// <see cref="RestoreOpenFiles"/> is on, never password-protected files (<see cref="RememberOpenFiles"/>,
    /// <see cref="PrepareForSave"/>, decision 121).
    /// </summary>
    public List<string> LastOpenFiles { get; set; } = new();

    /// <summary>Index of the active tab in <see cref="LastOpenFiles"/> (-1: none).</summary>
    public int LastActiveFile { get; set; } = -1;

    // ---------------------------------------------------------------- remembered without the settings window

    public bool SidebarVisible { get; set; } = true;

    /// <summary>Width of the sidebar column in DIPs.</summary>
    public double SidebarWidth { get; set; } = 190;

    /// <summary>The chosen sidebar view (menu "Anzeige"); used for every document that has an outline (L5).</summary>
    public SidebarView SidebarView { get; set; } = SidebarView.Thumbnails;

    /// <summary>Last chosen highlighter color ("#RRGGBB").</summary>
    public string HighlightColor { get; set; } = AnnotationPalette.DefaultHighlight.ToHex();

    /// <summary>Last chosen pen color ("#RRGGBB").</summary>
    public string PenColor { get; set; } = AnnotationPalette.DefaultPen.ToHex();

    /// <summary>Last chosen pen width in points (0.5..20).</summary>
    public double PenWidth { get; set; } = AnnotationPalette.DefaultPenWidth;

    /// <summary>Last chosen pen opacity (0.1..1; below 1 = marker pen).</summary>
    public double PenOpacity { get; set; } = 1;

    /// <summary>Font size of new text boxes in points (6..96).</summary>
    public double TextBoxFontSize { get; set; } = TextBoxAnnotation.DefaultFontSize;

    /// <summary>Text color of new text boxes ("#RRGGBB").</summary>
    public string TextBoxColor { get; set; } = AnnotationPalette.DefaultPen.ToHex();

    public bool TextBoxBold { get; set; }

    public bool TextBoxItalic { get; set; }

    /// <summary>0 left, 1 centered, 2 right.</summary>
    public int TextBoxAlignment { get; set; }

    /// <summary>Category shown when the settings window opens (the one chosen last).</summary>
    public string SettingsPage { get; set; } = SettingsPages.General;

    /// <summary>Position and size of the window closed last (NaN: not known yet, the system decides).</summary>
    public double WindowLeft { get; set; } = double.NaN;

    public double WindowTop { get; set; } = double.NaN;

    public double WindowWidth { get; set; } = 1100;

    public double WindowHeight { get; set; } = 850;

    public bool WindowMaximized { get; set; }

    // ---------------------------------------------------------------- printing (set in the print dialog)

    /// <summary>Last used printer (null or no longer installed: the Windows default printer).</summary>
    public string? PrintPrinter { get; set; }

    public PrintScaleMode PrintScale { get; set; } = PrintScaleMode.Fit;

    /// <summary>Factor of "Eigener Faktor" in percent (10..400).</summary>
    public double PrintCustomScalePercent { get; set; } = 100;

    public bool PrintCenter { get; set; } = true;

    public PrintOrientation PrintOrientation { get; set; } = PrintOrientation.Auto;

    /// <summary>"Anmerkungen mitdrucken": highlights, ink, text boxes, form values.</summary>
    public bool PrintAnnotations { get; set; } = true;

    /// <summary>"Als Bild drucken" (raster bands instead of vector output).</summary>
    public bool PrintAsImage { get; set; }

    /// <summary>Raster resolution of "Als Bild drucken": 150, 300, 600.</summary>
    public int PrintQualityDpi { get; set; } = 300;

    /// <summary>N-up: pages per sheet (1, 2, 4, 6, 9).</summary>
    public int PrintPagesPerSheet { get; set; } = 1;

    /// <summary>N-up page order: row by row (false) or column by column (true).</summary>
    public bool PrintNUpColumns { get; set; }

    /// <summary>N-up: frame around every page.</summary>
    public bool PrintNUpFrames { get; set; }

    /// <summary>Paper, duplex and color per printer; taken over only while that printer still supports them.</summary>
    public Dictionary<string, PrinterPreferences> PrinterPreferences { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Corrects invalid values (hand-edited or damaged files, other versions): numbers are clamped to their range,
    /// unknown enum values, colors and choices fall back to the default, missing lists are created. Returns the names
    /// of the corrected settings (logged).
    /// </summary>
    public IReadOnlyList<string> Normalize()
    {
        var fixes = new List<string>();
        var d = new AppSettings();

        void Fix(string name, bool invalid, Action reset)
        {
            if (invalid)
            {
                reset();
                fixes.Add(name);
            }
        }

        static bool Bad(double v, double min, double max) => double.IsNaN(v) || v < min || v > max;

        Fix(nameof(Appearance), !Enum.IsDefined(Appearance), () => Appearance = d.Appearance);
        Fix(nameof(OpenNewDocumentsIn), !Enum.IsDefined(OpenNewDocumentsIn), () => OpenNewDocumentsIn = d.OpenNewDocumentsIn);
        Fix(nameof(MainScrollSpeedPercent), Bad(MainScrollSpeedPercent, ScrollSpeedCalculator.MinPercent, ScrollSpeedCalculator.MaxPercent),
            () => MainScrollSpeedPercent = double.IsNaN(MainScrollSpeedPercent) ? d.MainScrollSpeedPercent : ScrollSpeedCalculator.ClampPercent(MainScrollSpeedPercent));
        Fix(nameof(SidebarScrollSpeedPercent), Bad(SidebarScrollSpeedPercent, ScrollSpeedCalculator.MinPercent, ScrollSpeedCalculator.MaxPercent),
            () => SidebarScrollSpeedPercent = double.IsNaN(SidebarScrollSpeedPercent) ? d.SidebarScrollSpeedPercent : ScrollSpeedCalculator.ClampPercent(SidebarScrollSpeedPercent));
        Fix(nameof(ThumbnailSize), ThumbnailSize is < 0 or > 2, () => ThumbnailSize = Math.Clamp(ThumbnailSize, 0, 2));
        Fix(nameof(SidebarView), !Enum.IsDefined(SidebarView), () => SidebarView = d.SidebarView);

        // ConfirmBeforeOpeningLinks: a bool has no invalid value; a file without it (version < 3) keeps the default "on"
        // (SettingsStore.Migrate), so the question appears until the user switches it off.
        // CheckForUpdates: a file of an older version has no such key and keeps the default "on" (decision 150).
        // CacheSearchIndex, FlattenFormsOnSave, RestoreOpenFiles: booleans, every value is valid (a missing key is false).
        // AcceptedLicenseTerms: a missing key is 0 (never agreed, the start asks); a higher version than this build knows
        // was written by a newer build whose terms include these and stays.
        Fix(nameof(AcceptedLicenseTerms), AcceptedLicenseTerms < 0, () => AcceptedLicenseTerms = 0);
        if (LastOpenFiles is null)
        {
            LastOpenFiles = new List<string>(); // "null" in a hand-edited file
            fixes.Add(nameof(LastOpenFiles));
        }

        LastOpenFiles.RemoveAll(string.IsNullOrWhiteSpace);
        if (LastOpenFiles.Count > MaxLastOpenFiles)
        {
            // A hand-edited or damaged file must not open thousands of tabs at the start (decision 110).
            LastOpenFiles.RemoveRange(MaxLastOpenFiles, LastOpenFiles.Count - MaxLastOpenFiles);
            fixes.Add(nameof(LastOpenFiles));
        }

        Fix(nameof(LastActiveFile), LastActiveFile < -1 || LastActiveFile >= LastOpenFiles.Count, () => LastActiveFile = LastOpenFiles.Count > 0 ? 0 : -1);
        Fix(nameof(CommentAuthor), CommentByline.NormalizeName(CommentAuthor) != CommentAuthor, () => CommentAuthor = CommentByline.NormalizeName(CommentAuthor));
        Fix(nameof(SidebarWidth), Bad(SidebarWidth, MinSidebarWidth, MaxSidebarWidth),
            () => SidebarWidth = double.IsNaN(SidebarWidth) ? d.SidebarWidth : Math.Clamp(SidebarWidth, MinSidebarWidth, MaxSidebarWidth));
        Fix(nameof(HighlightColor), !IsColor(HighlightColor), () => HighlightColor = d.HighlightColor);
        Fix(nameof(PenColor), !IsColor(PenColor), () => PenColor = d.PenColor);
        Fix(nameof(PenWidth), Bad(PenWidth, 0.5, 20), () => PenWidth = double.IsNaN(PenWidth) ? d.PenWidth : Math.Clamp(PenWidth, 0.5, 20));
        Fix(nameof(PenOpacity), Bad(PenOpacity, 0.1, 1), () => PenOpacity = double.IsNaN(PenOpacity) ? d.PenOpacity : Math.Clamp(PenOpacity, 0.1, 1));
        Fix(nameof(TextBoxFontSize), Bad(TextBoxFontSize, 6, 96), () => TextBoxFontSize = double.IsNaN(TextBoxFontSize) ? d.TextBoxFontSize : Math.Clamp(TextBoxFontSize, 6, 96));
        Fix(nameof(TextBoxColor), !IsColor(TextBoxColor), () => TextBoxColor = d.TextBoxColor);
        Fix(nameof(TextBoxAlignment), TextBoxAlignment is < 0 or > 2, () => TextBoxAlignment = 0);
        Fix(nameof(SettingsPage), !SettingsPages.All.Contains(SettingsPage ?? string.Empty), () => SettingsPage = d.SettingsPage);
        Fix(nameof(WindowWidth), Bad(WindowWidth, 400, 20000), () => WindowWidth = d.WindowWidth);
        Fix(nameof(WindowHeight), Bad(WindowHeight, 300, 20000), () => WindowHeight = d.WindowHeight);
        Fix(nameof(WindowLeft), double.IsInfinity(WindowLeft) || Math.Abs(WindowLeft) > 100000, () => WindowLeft = double.NaN);
        Fix(nameof(WindowTop), double.IsInfinity(WindowTop) || Math.Abs(WindowTop) > 100000, () => WindowTop = double.NaN);
        Fix(nameof(PrintScale), !Enum.IsDefined(PrintScale), () => PrintScale = d.PrintScale);
        Fix(nameof(PrintCustomScalePercent), Bad(PrintCustomScalePercent, 10, 400),
            () => PrintCustomScalePercent = double.IsNaN(PrintCustomScalePercent) ? d.PrintCustomScalePercent : Math.Clamp(PrintCustomScalePercent, 10, 400));
        Fix(nameof(PrintOrientation), !Enum.IsDefined(PrintOrientation), () => PrintOrientation = d.PrintOrientation);
        Fix(nameof(PrintQualityDpi), PrintQualityDpi is not (150 or 300 or 600), () => PrintQualityDpi = PrintQualityDpi <= 150 ? 150 : PrintQualityDpi >= 600 ? 600 : 300);
        Fix(nameof(PrintPagesPerSheet), PrintPagesPerSheet is not (1 or 2 or 4 or 6 or 9), () => PrintPagesPerSheet = 1);
        if (PrinterPreferences is null)
        {
            PrinterPreferences = new(StringComparer.OrdinalIgnoreCase);
            fixes.Add(nameof(PrinterPreferences));
        }
        else if (!Equals(PrinterPreferences.Comparer, StringComparer.OrdinalIgnoreCase))
        {
            // Deserialized dictionaries compare case-sensitively; printer names do not.
            var copy = new Dictionary<string, PrinterPreferences>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, prefs) in PrinterPreferences)
            {
                if (prefs is not null)
                {
                    copy[name] = prefs;
                }
            }

            PrinterPreferences = copy;
        }

        foreach (var prefs in PrinterPreferences.Values)
        {
            if (!Enum.IsDefined(prefs.Duplex))
            {
                prefs.Duplex = PrintDuplex.None;
                fixes.Add(nameof(PrinterPreferences));
            }
        }

        return fixes;
    }

    /// <summary>
    /// The last window closes with <paramref name="files"/> open (tab order) and <paramref name="activeFile"/> active:
    /// remembered for "Beim Start die zuletzt geöffneten Dateien wieder öffnen" only while that option is on, and without
    /// the files <paramref name="isProtected"/> names (password-protected, decision 121). With the option off the list
    /// is emptied.
    /// </summary>
    public void RememberOpenFiles(IEnumerable<string> files, string? activeFile, Func<string, bool> isProtected)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(isProtected);
        if (!RestoreOpenFiles)
        {
            ForgetOpenFiles();
            return;
        }

        LastOpenFiles = files.Where(f => !string.IsNullOrWhiteSpace(f) && !isProtected(f)).Take(MaxLastOpenFiles).ToList();
        LastActiveFile = activeFile is null ? -1 : LastOpenFiles.FindIndex(f => string.Equals(f, activeFile, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Right before the file is written (<see cref="SettingsStore.Save"/>): with <see cref="RestoreOpenFiles"/> off no
    /// paths are kept, also not the ones an older version or an earlier session wrote; protected files are removed in
    /// any case (they may have been registered after the list was made). The active index follows its file.
    /// </summary>
    public void PrepareForSave(Func<string, bool> isProtected)
    {
        ArgumentNullException.ThrowIfNull(isProtected);
        if (!RestoreOpenFiles)
        {
            ForgetOpenFiles();
            return;
        }

        LastOpenFiles ??= new List<string>();
        var active = LastActiveFile >= 0 && LastActiveFile < LastOpenFiles.Count ? LastOpenFiles[LastActiveFile] : null;
        if (LastOpenFiles.RemoveAll(f => string.IsNullOrWhiteSpace(f) || isProtected(f)) > 0)
        {
            LastActiveFile = active is null ? -1 : LastOpenFiles.IndexOf(active);
        }
    }

    private void ForgetOpenFiles()
    {
        LastOpenFiles = new List<string>();
        LastActiveFile = -1;
    }

    /// <summary>
    /// Resets the settings of one category of the settings window to their defaults ("Auf Standard zurücksetzen"); the
    /// other settings stay.
    /// </summary>
    public void ResetPage(string page)
    {
        var d = new AppSettings();
        switch (page)
        {
            case SettingsPages.Display:
                Appearance = d.Appearance;
                OpenNewDocumentsIn = d.OpenNewDocumentsIn;
                MainScrollSpeedPercent = d.MainScrollSpeedPercent;
                SidebarScrollSpeedPercent = d.SidebarScrollSpeedPercent;
                SmoothScrolling = d.SmoothScrolling;
                HighlightFormFields = d.HighlightFormFields;
                ThumbnailSize = d.ThumbnailSize;
                break;
            case SettingsPages.General:
                FlattenFormsOnSave = d.FlattenFormsOnSave;
                RestoreOpenFiles = d.RestoreOpenFiles;
                CheckForUpdates = d.CheckForUpdates;
                CommentAuthor = d.CommentAuthor;
                break;
            case SettingsPages.Search:
                CacheSearchIndex = d.CacheSearchIndex;
                break;
            case SettingsPages.Links:
                ConfirmBeforeOpeningLinks = d.ConfirmBeforeOpeningLinks;
                break;
        }
    }

    private static bool IsColor(string? hex) =>
        hex is { Length: 7 } && hex[0] == '#' && hex.Skip(1).All(Uri.IsHexDigit);
}

/// <summary>Paper, duplex and color of one printer (print dialog, H3.3).</summary>
public sealed class PrinterPreferences
{
    /// <summary>Paper name as the driver reports it.</summary>
    public string? Paper { get; set; }

    public PrintDuplex Duplex { get; set; }

    /// <summary>Color (true) or grayscale (false); null: the driver's default.</summary>
    public bool? Color { get; set; }
}

/// <summary>
/// Categories of the settings window (their keys are stored as the last chosen one). M7 split "Suche" and "Links" off
/// "Allgemein"; a stored key of an earlier version stays valid ("Allgemein", "Anzeige"). "Drucken" has no category: the
/// print dialog keeps its own values.
/// </summary>
public static class SettingsPages
{
    public const string General = "Allgemein";
    public const string Display = "Anzeige";
    public const string Search = "Suche";
    public const string Links = "Links";

    /// <summary>All categories in display order.</summary>
    public static IReadOnlyList<string> All { get; } = new[] { General, Display, Search, Links };
}
