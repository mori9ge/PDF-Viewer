using PdfViewer.Core.Annotations;
using PdfViewer.Core.Forms;

namespace PdfViewer.Core.Sandbox;

/// <summary>One page of the file to write.</summary>
/// <param name="Source">Which <see cref="AddSourceRequest"/> it comes from (0-based, in the order they were sent).</param>
/// <param name="Page">0-based page of that source.</param>
/// <param name="Rotation">Additional clockwise rotation: 0, 90, 180 or 270.</param>
/// <param name="Annotations">Which <see cref="AddAnnotationsRequest"/> changes its annotations; -1: it keeps those of the source.</param>
public readonly record struct AssemblyPage(int Source, int Page, int Rotation, int Annotations);

/// <summary>
/// A source of a writing worker (decision 171): a read-only section with the file, the password forms, the form fields as the app
/// read them (null: no forms are handled) and the edited values. No answer; whether it opens shows when the pages are put together.
/// </summary>
public sealed record AddSourceRequest(
    long DocumentHandle, long Length, IReadOnlyList<byte[]> Passwords, FormKind FormKind, IReadOnlyList<FormWidgetData>? Widgets, IReadOnlyList<(string Name, FormValue Value)> Values)
    : WorkerRequest(WorkPriority.Visible)
{
    public override WorkerMessage Kind => WorkerMessage.AddSource;

    public override bool IsSensitive => true;

    protected override void WriteBody(WireWriter writer)
    {
        writer.LongNumber(DocumentHandle).LongNumber(Length);
        WritePasswords(writer, Passwords);
        writer.Small((byte)FormKind).Flag(Widgets is not null);
        if (Widgets is not null)
        {
            FormCodec.WriteWidgets(writer, Widgets);
        }

        FormCodec.WriteValues(writer, Values);
    }

    internal static AddSourceRequest ReadBody(ref WireReader reader) => new(
        reader.LongNumber(),
        reader.LongNumber(),
        ReadPasswords(ref reader),
        (FormKind)reader.Choice((int)FormKind.XfaFull, "form kind"),
        reader.Flag() ? FormCodec.ReadWidgets(ref reader, int.MaxValue, int.MaxValue) : null,
        FormCodec.ReadValues(ref reader));

    public override string ToString() => "AddSource"; // never the passwords
}

/// <summary>The changes to the annotations of one or more pages (a page refers to them by their order). No answer.</summary>
public sealed record AddAnnotationsRequest(IReadOnlyList<AnnotationEdit> Items) : WorkerRequest(WorkPriority.Visible)
{
    public override WorkerMessage Kind => WorkerMessage.AddAnnotations;

    protected override void WriteBody(WireWriter writer)
    {
        writer.Number(Items.Count);
        foreach (var edit in Items)
        {
            writer.Small((byte)edit.Kind).Number(edit.FileIndex).Flag(edit.NewColor).Flag(edit.NewComment).Flag(edit.NewStatus);
            if (edit.Kind == AnnotationEditKind.UpdateReply)
            {
                WorkerResponse.WriteReply(writer, edit.Reply ?? throw new InvalidOperationException("edit without answer"));
            }
            else if (edit.Kind != AnnotationEditKind.Remove)
            {
                WorkerResponse.WriteAnnotation(writer, edit.Annotation ?? throw new InvalidOperationException("edit without annotation"));
            }
        }
    }

    internal static AddAnnotationsRequest ReadBody(ref WireReader reader)
    {
        var items = new AnnotationEdit[reader.Count(int.MaxValue, 8, "annotation")];
        for (var i = 0; i < items.Length; i++)
        {
            var kind = (AnnotationEditKind)reader.Choice((int)AnnotationEditKind.Remove, "edit");
            var index = reader.Number(-1, int.MaxValue, "file index");
            var (color, comment, status) = (reader.Flag(), reader.Flag(), reader.Flag());
            items[i] = kind == AnnotationEditKind.UpdateReply
                ? new AnnotationEdit(kind, index, null, color, comment) { NewStatus = status, Reply = WorkerResponse.ReadReply(ref reader) }
                : new AnnotationEdit(kind, index, kind == AnnotationEditKind.Remove ? null : WorkerResponse.ReadAnnotation(ref reader), color, comment) { NewStatus = status };
        }

        return new AddAnnotationsRequest(items);
    }

    public override string ToString() => "AddAnnotations"; // never the texts
}

/// <summary>
/// Puts the pages together and sends the file in parts (<see cref="WorkerMessage.Output"/>) before the empty answer.
/// </summary>
/// <param name="Pages">Pages of the result, at least one.</param>
/// <param name="BaseSource">The source whose working copy is the base (its form or structure stays, decisions 43 and 81); -1: a new document.</param>
/// <param name="FlattenForms">Burn the form fields into the pages.</param>
public sealed record AssembleRequest(IReadOnlyList<AssemblyPage> Pages, int BaseSource, bool FlattenForms) : WorkerRequest(WorkPriority.Visible)
{
    public const int NewDocument = -1;

    public override WorkerMessage Kind => WorkerMessage.Assemble;

    protected override void WriteBody(WireWriter writer) => WritePages(writer);

    internal void WritePages(WireWriter writer)
    {
        writer.Number(BaseSource).Flag(FlattenForms).Number(Pages.Count);
        writer.Reserve(checked(Pages.Count * 16));
        foreach (var page in Pages)
        {
            writer.Number(page.Source).Number(page.Page).Number(page.Rotation).Number(page.Annotations);
        }
    }

    internal static AssembleRequest ReadBody(ref WireReader reader)
    {
        var baseSource = reader.Number(NewDocument, int.MaxValue, "base source");
        var flatten = reader.Flag();
        var pages = new AssemblyPage[reader.Count(int.MaxValue, 16, "page")];
        if (pages.Length == 0)
        {
            throw new WireFormatException("no pages");
        }

        for (var i = 0; i < pages.Length; i++)
        {
            pages[i] = new AssemblyPage(reader.Number(0, int.MaxValue, "source"), reader.Number(0, int.MaxValue, "page"), reader.Rotation(), reader.Number(-1, int.MaxValue, "annotations"));
        }

        return new AssembleRequest(pages, baseSource, flatten);
    }
}
