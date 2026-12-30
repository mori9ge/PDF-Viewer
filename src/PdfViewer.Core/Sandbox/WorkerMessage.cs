namespace PdfViewer.Core.Sandbox;

/// <summary>Kinds of messages between the app and a PDF worker (decision 165). The numbers are the wire format.</summary>
public enum WorkerMessage : byte
{
    None = 0,

    // App to worker; the worker answers each with <see cref="Done"/> or <see cref="Failed"/>.
    Open = 1,
    PageSizes = 2,
    Render = 3,
    Text = 4,
    Links = 5,
    Resolve = 6,
    Outline = 7,
    FormPage = 8,
    VerifyOwner = 9,
    Annotations = 10,

    /// <summary>Puts pages of the sources together into a new file (a writing worker, decision 171).</summary>
    Assemble = 11,

    /// <summary>Puts the pages of a print job together and keeps them (a print worker, decision 175).</summary>
    PreparePrint = 12,

    /// <summary>Draws one of them as vectors.</summary>
    PrintPage = 13,

    /// <summary>Renders some rows of one of them.</summary>
    PrintBand = 14,

    /// <summary>Like <see cref="Assemble"/>, as PDF/A (decision 190).</summary>
    Archive = 15,

    /// <summary>Checks a file against PDF/A (decision 192).</summary>
    CheckArchive = 16,

    // App to worker, without an answer.
    ReleasePages = 20,
    SetFormModel = 21,
    SetFormValues = 22,
    ReleaseBuffer = 23,
    Cancel = 24,
    AddSource = 25,
    AddAnnotations = 26,

    // Worker to app.
    /// <summary>First message: the worker runs and PDFium is loaded.</summary>
    Hello = 40,

    /// <summary>The answer to a request; what the payload holds follows from the request.</summary>
    Done = 41,

    /// <summary>The request failed; the payload is one <see cref="WorkerError"/>, never text.</summary>
    Failed = 42,

    /// <summary>Annotations the viewer took over from a page that was loaded for the first time (sent before the answer).</summary>
    AnnotationsRead = 43,

    /// <summary>How far an assembly is; also the sign that the worker is alive.</summary>
    Progress = 44,

    /// <summary>The next bytes of the assembled file or of a drawn page (sent before the answer).</summary>
    Output = 45,

    /// <summary>
    /// Never sent as a message: <see cref="WireFrame.Read"/> reports it when plain text comes instead. The worker's error output is
    /// the same pipe, and the .NET runtime writes its last words there when the process crashes ("Fatal error. …").
    /// </summary>
    CrashText = 60,
}

/// <summary>Why a request failed. The app has its own message for each; the worker never sends text about an error.</summary>
public enum WorkerError : byte
{
    None = 0,
    Canceled = 1,

    /// <summary>PDFium cannot load the page.</summary>
    PageUnreadable = 2,

    /// <summary>The page is too large for the requested scale.</summary>
    TooLarge = 3,

    /// <summary>Any other error of this request; the worker goes on.</summary>
    Other = 4,

    /// <summary>Assembling: a source cannot be opened.</summary>
    SourceUnreadable = 5,

    /// <summary>Assembling: PDFium could not copy, order or change pages.</summary>
    PagesNotCopied = 6,

    /// <summary>Assembling: PDFium could not write the file.</summary>
    NotWritten = 7,

    /// <summary>Printing: the page draws something the app does not accept from a worker (decision 174).</summary>
    NotPrintable = 8,
}

/// <summary>What the worker does first (lower first, decision 165): the tiles in view before everything else.</summary>
public enum WorkPriority : byte
{
    /// <summary>State the next requests need (form values), opening, the page in view.</summary>
    Visible = 0,

    /// <summary>Text, links and outline for the page in view.</summary>
    Normal = 1,
    Thumbnail = 2,

    /// <summary>The search index.</summary>
    Background = 3,
}
