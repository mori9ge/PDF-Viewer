using PdfViewer.Core.Annotations;
using PdfViewer.Core.Forms;

namespace PdfViewer.Core.Sandbox;

/// <summary>Form widgets and values on the wire (decision 165), used in both directions.</summary>
internal static class FormCodec
{
    private const int MaxFieldNumber = 1 << 30;

    /// <summary>Least bytes of one widget (all texts empty).</summary>
    private const int WidgetBytes = 90;

    public static void WriteWidgets(WireWriter writer, IReadOnlyList<FormWidgetData> widgets)
    {
        writer.Number(widgets.Count);
        foreach (var w in widgets)
        {
            writer.Text(w.Name).Small((byte)w.Type).Number((int)w.Flags).Number(w.PageIndex).Rect(w.Rect).Number(Bound(w.ControlIndex))
                .Text(w.ExportValue).Text(w.Value).Text(w.DefaultValue).Flag(w.IsChecked);
            writer.Number(w.Options.Count);
            foreach (var option in w.Options)
            {
                writer.Text(option);
            }

            WriteNumbers(writer, w.SelectedOptions);
            writer.Coordinate(w.FontSize).Small(w.TextColor.R).Small(w.TextColor.G).Small(w.TextColor.B)
                .Number(Bound(w.Alignment)).Number(Bound(w.MaxLength)).Flag(w.HasJavaScript).Number(Bound(w.Order));
        }
    }

    /// <param name="pageCount">Pages of the document: every widget must be on one of them.</param>
    /// <param name="maxCount">Most widgets the message may hold.</param>
    public static List<FormWidgetData> ReadWidgets(ref WireReader reader, int pageCount, int maxCount)
    {
        var count = reader.Count(maxCount, WidgetBytes, "widget");
        var result = new List<FormWidgetData>(count);
        for (var i = 0; i < count; i++)
        {
            var name = reader.Text(WireLimits.MaxTextLength, "field name");
            var type = (FormFieldType)reader.Choice((int)FormFieldType.Signature, "field type");
            var flags = (FormFieldAttributes)reader.Number();
            var page = reader.Number(0, pageCount - 1, "widget page");
            var rect = reader.Rect("widget");
            var control = reader.Number(0, MaxFieldNumber, "control index");
            var export = reader.Text(WireLimits.MaxTextLength, "export value");
            var value = reader.Text(WireLimits.MaxTextLength, "field value");
            var defaultValue = reader.Text(WireLimits.MaxTextLength, "default value");
            var isChecked = reader.Flag();
            var options = new string[reader.Count(WireLimits.MaxOptionsPerField, 4, "option")];
            for (var k = 0; k < options.Length; k++)
            {
                options[k] = reader.Text(WireLimits.MaxTextLength, "option");
            }

            var selected = ReadNumbers(ref reader, options.Length);
            result.Add(new FormWidgetData(
                name, type, flags, page, rect, control, export, value, defaultValue, isChecked, options, selected,
                (float)reader.Coordinate("font size"), new AnnotationColor(reader.Small(), reader.Small(), reader.Small()),
                reader.Number(-MaxFieldNumber, MaxFieldNumber, "alignment"), reader.Number(-MaxFieldNumber, MaxFieldNumber, "maximum length"), reader.Flag(), reader.Number(0, MaxFieldNumber, "order")));
        }

        return result;
    }

    public static void WriteValues(WireWriter writer, IReadOnlyList<(string Name, FormValue Value)> values)
    {
        writer.Number(values.Count);
        foreach (var (name, value) in values)
        {
            writer.Text(name).Text(value.Text);
            WriteNumbers(writer, value.Selected);
        }
    }

    public static List<(string Name, FormValue Value)> ReadValues(ref WireReader reader)
    {
        var count = reader.Count(int.MaxValue, 12, "value");
        var result = new List<(string, FormValue)>(count);
        for (var i = 0; i < count; i++)
        {
            var name = reader.Text(WireLimits.MaxTextLength, "field name");
            var text = reader.Text(int.MaxValue / 2, "value"); // typed by the user: no limit of its own
            var selected = ReadNumbers(ref reader, int.MaxValue);
            result.Add((name, selected.Length > 0 ? FormValue.OfSelection(selected) : FormValue.OfText(text)));
        }

        return result;
    }

    private static int Bound(int value) => Math.Clamp(value, -MaxFieldNumber, MaxFieldNumber);

    private static void WriteNumbers(WireWriter writer, IReadOnlyList<int> numbers)
    {
        writer.Number(numbers.Count);
        foreach (var number in numbers)
        {
            writer.Number(number);
        }
    }

    private static int[] ReadNumbers(ref WireReader reader, int limit)
    {
        var numbers = new int[reader.Count(limit, 4, "selection")];
        for (var i = 0; i < numbers.Length; i++)
        {
            numbers[i] = reader.Number(0, limit - 1, "selection");
        }

        return numbers;
    }
}
