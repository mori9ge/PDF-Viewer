using PdfViewer.Core.Settings;

namespace PdfViewer.Core.Documents;

/// <summary>Where files were dropped (phase O1).</summary>
public enum DropArea
{
    /// <summary>The sidebar, including its header: files become pages of the active document.</summary>
    Sidebar,

    /// <summary>The main view (and every other part of the window): files open as documents.</summary>
    MainView,

    /// <summary>The tab bar: files always open as tabs of this window, at the insertion marker.</summary>
    TabBar,
}

/// <summary>What a drop does.</summary>
public enum DropAction
{
    /// <summary>Nothing (cursor "not allowed"); <see cref="DropDecision.Refusal"/> says why.</summary>
    None,

    /// <summary>Insert <see cref="DropDecision.Accepted"/> as pages at the marker (one undoable step).</summary>
    InsertPages,

    /// <summary>Open <see cref="DropDecision.Pdfs"/> as tabs and <see cref="DropDecision.Images"/> together as one new document.</summary>
    OpenDocuments,
}

/// <summary>Why a drop does nothing.</summary>
public enum DropRefusal
{
    None,

    /// <summary>No file of a supported type (PDF, image).</summary>
    NothingSupported,

    /// <summary>Sidebar without an open document (or while the active tab is still loading).</summary>
    NoDocument,

    /// <summary>The document is being saved, exported or printed: its pages must not change now.</summary>
    Busy,

    /// <summary>The document forbids changes (usage restriction).</summary>
    Restricted,
}

/// <summary>State of the window and its active document that a drop depends on.</summary>
/// <param name="HasDocument">The window shows a loaded document (an active session).</param>
/// <param name="IsBusy">The active document is being saved, exported or printed.</param>
/// <param name="IsRestricted">The active document forbids changes to its pages.</param>
/// <param name="SidebarShowsOutline">The sidebar shows the table of contents instead of the thumbnails.</param>
/// <param name="OpenTarget">Setting "Neue Dokumente öffnen in": tab or window.</param>
public readonly record struct DropContext(
    bool HasDocument,
    bool IsBusy = false,
    bool IsRestricted = false,
    bool SidebarShowsOutline = false,
    OpenTarget OpenTarget = OpenTarget.NewTab);

/// <summary>The outcome of <see cref="DropRouter.Route"/>.</summary>
public sealed class DropDecision
{
    internal DropDecision(DropAction action, DropRefusal refusal, IReadOnlyList<string> accepted, IReadOnlyList<string> rejected, bool inNewWindow, bool switchToThumbnails)
    {
        Action = action;
        Refusal = refusal;
        Accepted = accepted;
        Rejected = rejected;
        InNewWindow = inNewWindow;
        SwitchToThumbnails = switchToThumbnails;
        Pdfs = accepted.Where(f => InsertableFiles.Classify(f) == InsertableKind.Pdf).ToList();
        Images = accepted.Where(f => InsertableFiles.Classify(f) == InsertableKind.Image).ToList();
    }

    public DropAction Action { get; }

    public DropRefusal Refusal { get; }

    /// <summary>Supported files in the order they are used (natural file name order like Explorer).</summary>
    public IReadOnlyList<string> Accepted { get; }

    /// <summary>Files that are ignored (unsupported type; with a refusal: all files), in their original order.</summary>
    public IReadOnlyList<string> Rejected { get; }

    /// <summary>The accepted PDFs.</summary>
    public IReadOnlyList<string> Pdfs { get; }

    /// <summary>The accepted images.</summary>
    public IReadOnlyList<string> Images { get; }

    /// <summary><see cref="DropAction.OpenDocuments"/>: in one new window instead of this one.</summary>
    public bool InNewWindow { get; }

    /// <summary>The sidebar shows the table of contents and must switch to the thumbnails for the insertion marker.</summary>
    public bool SwitchToThumbnails { get; }

    /// <summary>Whether the cursor shows "copy" (true) or "not allowed".</summary>
    public bool IsAllowed => Action != DropAction.None;
}

/// <summary>
/// Decides what happens with files dropped onto the window (phase O1, decision 100). Pure logic; the app reads the
/// file list from the data object, asks here and executes. Rules:
/// <list type="bullet">
/// <item>Sidebar: PDFs and images become pages of the active document at the marker. Not without a document, not while
/// it is saved, exported or printed, not with a usage restriction. In the table-of-contents mode the sidebar switches
/// to the thumbnails.</item>
/// <item>Main view: PDFs open as tabs, or in one new window if the setting says so and the window already shows a
/// document; images together become one new, unsaved document (also next to PDFs).</item>
/// <item>Tab bar: like the main view, but always as tabs of this window.</item>
/// </list>
/// Unsupported files are ignored and reported; extensions are compared case-insensitively.
/// </summary>
public static class DropRouter
{
    public static DropDecision Route(DropArea area, IEnumerable<string> files, DropContext context)
    {
        ArgumentNullException.ThrowIfNull(files);
        var list = files.Where(f => !string.IsNullOrWhiteSpace(f)).ToList();
        var (supported, unsupported) = InsertableFiles.Partition(list);
        if (supported.Count == 0)
        {
            return Refuse(DropRefusal.NothingSupported, list);
        }

        if (area == DropArea.Sidebar)
        {
            var refusal = !context.HasDocument ? DropRefusal.NoDocument
                : context.IsBusy ? DropRefusal.Busy
                : context.IsRestricted ? DropRefusal.Restricted
                : DropRefusal.None;
            return refusal != DropRefusal.None
                ? Refuse(refusal, list)
                : new DropDecision(DropAction.InsertPages, DropRefusal.None, supported, unsupported, inNewWindow: false, switchToThumbnails: context.SidebarShowsOutline);
        }

        var newWindow = area == DropArea.MainView && context.HasDocument && context.OpenTarget == OpenTarget.NewWindow;
        return new DropDecision(DropAction.OpenDocuments, DropRefusal.None, supported, unsupported, newWindow, switchToThumbnails: false);
    }

    /// <summary>Short German hint for the status bar, or null when there is nothing to say.</summary>
    public static string? Hint(DropDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return decision.Refusal switch
        {
            DropRefusal.NothingSupported => "Nur PDFs und Bilder (PNG, JPG, BMP, TIFF, GIF) können eingefügt werden",
            DropRefusal.NoDocument => "Zum Einfügen von Seiten zuerst ein Dokument öffnen – oder die Dateien auf die Hauptansicht ziehen",
            DropRefusal.Busy => "Während das Dokument gespeichert oder gedruckt wird, können keine Seiten eingefügt werden",
            DropRefusal.Restricted => "Das Dokument erlaubt keine Änderungen an seinen Seiten",
            _ => decision.Rejected.Count > 0 ? IgnoredNote(decision.Rejected) : null,
        };
    }

    /// <summary>"Ignoriert (nicht unterstützt): a.txt, b.doc".</summary>
    public static string IgnoredNote(IReadOnlyList<string> rejected)
    {
        ArgumentNullException.ThrowIfNull(rejected);
        return "Ignoriert (nicht unterstützt): " + string.Join(", ", rejected.Select(f => Path.GetFileName(f.TrimEnd('\\', '/'))));
    }

    private static DropDecision Refuse(DropRefusal refusal, IReadOnlyList<string> files) =>
        new(DropAction.None, refusal, Array.Empty<string>(), files, inNewWindow: false, switchToThumbnails: false);
}
