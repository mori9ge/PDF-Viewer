using PdfViewer.Core.Forms;
using PdfViewer.Core.Links;

namespace PdfViewer.Core.Sandbox;

/// <summary>
/// A request of the app to its PDF worker (decision 165). <see cref="Write"/> and <see cref="Read"/> are the two sides of the
/// wire format. The worker checks what it reads as well, although the app is trusted: a broken message ends the worker.
/// </summary>
public abstract record WorkerRequest(WorkPriority Priority)
{
    public abstract WorkerMessage Kind { get; }

    /// <summary>The payload holds passwords: both sides overwrite their buffers after use (decision 166).</summary>
    public virtual bool IsSensitive => false;

    /// <summary>The complete message. The caller disposes the writer (which overwrites a sensitive one).</summary>
    public WireWriter Write(int requestId)
    {
        var writer = new WireWriter(Kind, requestId, IsSensitive);
        writer.Small((byte)Priority);
        WriteBody(writer);
        return writer;
    }

    protected abstract void WriteBody(WireWriter writer);

    /// <exception cref="WireFormatException">The message breaks the format.</exception>
    public static WorkerRequest Read(WorkerMessage kind, ReadOnlySpan<byte> payload)
    {
        var reader = new WireReader(payload);
        var priority = (WorkPriority)reader.Choice((int)WorkPriority.Background, "priority");
        WorkerRequest request = kind switch
        {
            WorkerMessage.Open => new OpenRequest(reader.LongNumber(), reader.LongNumber(), ReadPasswords(ref reader)),
            WorkerMessage.PageSizes => new PageSizesRequest(),
            WorkerMessage.Render => ReadRender(ref reader, priority),
            WorkerMessage.Text => new TextRequest(priority, ReadPage(ref reader), reader.Rotation(), reader.Flag()),
            WorkerMessage.Links => new LinksRequest(priority, ReadPage(ref reader)),
            WorkerMessage.Resolve => new ResolveRequest(priority, new LinkDestination(ReadPage(ref reader), reader.OptionalCoordinate("x"), reader.OptionalCoordinate("y"))),
            WorkerMessage.Outline => new OutlineRequest(priority),
            WorkerMessage.FormPage => new FormPageRequest(priority, ReadPage(ref reader)),
            WorkerMessage.VerifyOwner => new VerifyOwnerRequest(ReadPasswords(ref reader)),
            WorkerMessage.Annotations => new AnnotationsRequest(priority, ReadPage(ref reader)),
            WorkerMessage.ReleasePages => new ReleasePagesRequest(),
            WorkerMessage.SetFormModel => new SetFormModelRequest((FormKind)reader.Choice((int)FormKind.XfaFull, "form kind"), FormCodec.ReadWidgets(ref reader, int.MaxValue, int.MaxValue)),
            WorkerMessage.SetFormValues => new SetFormValuesRequest(FormCodec.ReadValues(ref reader)),
            WorkerMessage.ReleaseBuffer => new ReleaseBufferRequest(reader.LongNumber()),
            WorkerMessage.Cancel => new CancelRequest(),
            WorkerMessage.AddSource => AddSourceRequest.ReadBody(ref reader),
            WorkerMessage.AddAnnotations => AddAnnotationsRequest.ReadBody(ref reader),
            WorkerMessage.Assemble => AssembleRequest.ReadBody(ref reader),
            WorkerMessage.PreparePrint => new PreparePrintRequest(AssembleRequest.ReadBody(ref reader)),
            WorkerMessage.PrintPage => PrintPageRequest.ReadBody(ref reader),
            WorkerMessage.PrintBand => PrintBandRequest.ReadBody(ref reader),
            WorkerMessage.Archive => ArchiveRequest.ReadBody(ref reader),
            WorkerMessage.CheckArchive => new CheckArchiveRequest(),
            _ => throw new WireFormatException("unknown request"),
        };
        reader.End();
        return request;
    }

    private static int ReadPage(ref WireReader reader) => reader.Number(0, int.MaxValue, "page");

    private static RenderRequest ReadRender(ref WireReader reader, WorkPriority priority)
    {
        var request = new RenderRequest(
            priority, ReadPage(ref reader), reader.Rotation(), reader.Rect("source"), reader.Number(1, int.MaxValue, "width"), reader.Number(1, int.MaxValue, "height"),
            reader.Small(), reader.Flag(), reader.Flag(), reader.LongNumber(), reader.LongNumber());
        return request.BufferBytes is > 0 and <= WireLimits.MaxBitmapBytes && request.BitmapBytes <= request.BufferBytes
            ? request
            : throw new WireFormatException("bitmap does not fit into its buffer");
    }

    private protected static List<byte[]> ReadPasswords(ref WireReader reader)
    {
        var count = reader.Count(WireLimits.MaxPasswords, 4, "password");
        var result = new List<byte[]>(count);
        for (var i = 0; i < count; i++)
        {
            result.Add(reader.Bytes(WireLimits.MaxPasswordBytes, "password"));
        }

        return result;
    }

    private protected static void WritePasswords(WireWriter writer, IReadOnlyList<byte[]> passwords)
    {
        writer.Number(passwords.Count);
        foreach (var password in passwords)
        {
            writer.Bytes(password);
        }
    }
}

/// <summary>
/// Opens the document: a read-only section with the file (its handle in the worker) and the password forms to try in order
/// (<see cref="Security.PasswordRules.OpenEncodings"/>); none: without a password.
/// </summary>
public sealed record OpenRequest(long DocumentHandle, long Length, IReadOnlyList<byte[]> Passwords) : WorkerRequest(WorkPriority.Visible)
{
    public override WorkerMessage Kind => WorkerMessage.Open;

    public override bool IsSensitive => true;

    protected override void WriteBody(WireWriter writer)
    {
        writer.LongNumber(DocumentHandle).LongNumber(Length);
        WritePasswords(writer, Passwords);
    }

    public override string ToString() => "Open"; // never the passwords
}

/// <summary>The display size of every page.</summary>
public sealed record PageSizesRequest() : WorkerRequest(WorkPriority.Visible)
{
    public override WorkerMessage Kind => WorkerMessage.PageSizes;

    protected override void WriteBody(WireWriter writer)
    {
    }
}

/// <summary>
/// Renders a part of a page into a shared buffer (BGRA, with the margin PDFium needs for clean seams; both sides compute it from
/// these numbers). The app chooses size and buffer; the answer carries nothing the app would have to believe.
/// </summary>
public sealed record RenderRequest(
    WorkPriority Priority, int Page, int Rotation, RectD Source, int Width, int Height, byte Mode, bool WithForms, bool HighlightFields, long BufferHandle, long BufferBytes)
    : WorkerRequest(Priority)
{
    public override WorkerMessage Kind => WorkerMessage.Render;

    public long BitmapBytes => (long)Width * Height * 4;

    protected override void WriteBody(WireWriter writer) => writer
        .Number(Page).Number(Rotation).Rect(Source).Number(Width).Number(Height).Small(Mode).Flag(WithForms).Flag(HighlightFields).LongNumber(BufferHandle).LongNumber(BufferBytes);
}

public sealed record TextRequest(WorkPriority Priority, int Page, int Rotation, bool KeepPageOpen) : WorkerRequest(Priority)
{
    public override WorkerMessage Kind => WorkerMessage.Text;

    protected override void WriteBody(WireWriter writer) => writer.Number(Page).Number(Rotation).Flag(KeepPageOpen);
}

public sealed record LinksRequest(WorkPriority Priority, int Page) : WorkerRequest(Priority)
{
    public override WorkerMessage Kind => WorkerMessage.Links;

    protected override void WriteBody(WireWriter writer) => writer.Number(Page);
}

public sealed record ResolveRequest(WorkPriority Priority, LinkDestination Destination) : WorkerRequest(Priority)
{
    public override WorkerMessage Kind => WorkerMessage.Resolve;

    protected override void WriteBody(WireWriter writer) => writer.Number(Destination.PageIndex).OptionalCoordinate(Destination.UserX).OptionalCoordinate(Destination.UserY);
}

public sealed record OutlineRequest(WorkPriority Priority) : WorkerRequest(Priority)
{
    public override WorkerMessage Kind => WorkerMessage.Outline;

    protected override void WriteBody(WireWriter writer)
    {
    }
}

/// <summary>The form widgets of one page: page by page, so tiles are rendered in between.</summary>
public sealed record FormPageRequest(WorkPriority Priority, int Page) : WorkerRequest(Priority)
{
    public override WorkerMessage Kind => WorkerMessage.FormPage;

    protected override void WriteBody(WireWriter writer) => writer.Number(Page);
}

/// <summary>Whether a password opens the file with owner rights.</summary>
public sealed record VerifyOwnerRequest(IReadOnlyList<byte[]> Passwords) : WorkerRequest(WorkPriority.Visible)
{
    public override WorkerMessage Kind => WorkerMessage.VerifyOwner;

    public override bool IsSensitive => true;

    protected override void WriteBody(WireWriter writer) => WritePasswords(writer, Passwords);

    public override string ToString() => "VerifyOwner"; // never the passwords
}

/// <summary>Loads a page, so its annotations are taken over (<see cref="WorkerMessage.AnnotationsRead"/>).</summary>
public sealed record AnnotationsRequest(WorkPriority Priority, int Page) : WorkerRequest(Priority)
{
    public override WorkerMessage Kind => WorkerMessage.Annotations;

    protected override void WriteBody(WireWriter writer) => writer.Number(Page);
}

/// <summary>Closes the pages kept open for rendering (the tab was left). No answer.</summary>
public sealed record ReleasePagesRequest() : WorkerRequest(WorkPriority.Background)
{
    public override WorkerMessage Kind => WorkerMessage.ReleasePages;

    protected override void WriteBody(WireWriter writer)
    {
    }
}

/// <summary>The form of the document as the app read it page by page: needed to set values, also after a restart. No answer.</summary>
public sealed record SetFormModelRequest(FormKind FormKind, IReadOnlyList<FormWidgetData> Widgets) : WorkerRequest(WorkPriority.Visible)
{
    public override WorkerMessage Kind => WorkerMessage.SetFormModel;

    protected override void WriteBody(WireWriter writer)
    {
        writer.Small((byte)FormKind);
        FormCodec.WriteWidgets(writer, Widgets);
    }
}

/// <summary>The edited values that all render requests after this message show. No answer.</summary>
public sealed record SetFormValuesRequest(IReadOnlyList<(string Name, FormValue Value)> Values) : WorkerRequest(WorkPriority.Visible)
{
    public override WorkerMessage Kind => WorkerMessage.SetFormValues;

    protected override void WriteBody(WireWriter writer) => FormCodec.WriteValues(writer, Values);
}

/// <summary>The app no longer uses a shared buffer: the worker unmaps it and closes its handle. No answer.</summary>
public sealed record ReleaseBufferRequest(long BufferHandle) : WorkerRequest(WorkPriority.Background)
{
    public override WorkerMessage Kind => WorkerMessage.ReleaseBuffer;

    protected override void WriteBody(WireWriter writer) => writer.LongNumber(BufferHandle);
}

/// <summary>Cancels the request with the id of this message: a waiting one never runs, a running one ends early if it can.</summary>
public sealed record CancelRequest() : WorkerRequest(WorkPriority.Visible)
{
    public override WorkerMessage Kind => WorkerMessage.Cancel;

    protected override void WriteBody(WireWriter writer)
    {
    }
}
