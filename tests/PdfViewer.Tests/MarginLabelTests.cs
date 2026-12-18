using PdfViewer.Core;
using PdfViewer.Core.Selection;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>
/// Margin labels ("Lösung:", "Beispiel:" in a box left of the text) form their own stream, so a paragraph next to them
/// is selected and copied without them. Real columns and tables must not be affected.
/// </summary>
public class MarginLabelTests
{
    private const double Pitch = 14;
    private static readonly string[] Body = Enumerable.Range(1, 8).Select(i => $"Zeile {i} des Absatzes mit genug Text darin").ToArray();

    private static PageText LabelledPage()
    {
        var b = new SyntheticPageBuilder();
        for (var i = 0; i < Body.Length; i++)
        {
            if (i == 2)
            {
                b.Line("Lösung:", 20, 100 + (i * Pitch)); // in content order before its row's text
            }

            b.Line(Body[i], 150, 100 + (i * Pitch));
            if (i == 5)
            {
                b.Line("Beispiel:", 20, 100 + (i * Pitch));
            }
        }

        return b.Build();
    }

    [Fact]
    public void Labels_left_of_the_text_column_form_their_own_stream()
    {
        var text = LabelledPage();

        Assert.Equal(2, text.Streams.Count);
        var body = text.Streams[0];
        Assert.Equal(string.Join(" ", Body), text.GetText(body.Start, body.End)); // one paragraph, no labels
        var labels = text.Streams[1];
        Assert.Equal("Lösung:" + Environment.NewLine + "Beispiel:", text.GetText(labels.Start, labels.End));
    }

    [Fact]
    public void Dragging_over_the_paragraph_does_not_copy_the_labels()
    {
        var text = LabelledPage();
        var model = new SelectionModel();
        var from = text.HitTest(new PointD(151, 106))!.Value;
        model.Start(new TextPosition(0, from.Caret), from.Stream);
        var to = text.HitTest(new PointD(150 + (Body[^1].Length * 6) - 1, 100 + (7 * Pitch) + 6), stream: model.Stream)!.Value;
        model.ExtendTo(new TextPosition(0, to.Caret));

        Assert.Equal(string.Join(" ", Body), SelectionText.Build(model, _ => text));
    }

    [Fact]
    public void A_label_can_still_be_selected_on_its_own()
    {
        var text = LabelledPage();

        var hit = text.HitTest(new PointD(25, 100 + (2 * Pitch) + 6))!.Value;

        Assert.Equal(1, hit.Stream);
        Assert.Equal('L', text.Text[hit.CharIndex]);
    }

    [Fact]
    public void Two_columns_stay_one_stream()
    {
        var b = new SyntheticPageBuilder();
        for (var i = 0; i < 10; i++)
        {
            b.Line($"Links {i} ein Text der Spalte", 50, 100 + (i * Pitch));
            b.Line($"Rechts {i} ein etwas laengerer Text", 300, 100 + (i * Pitch));
        }

        var text = b.Build();

        Assert.Single(text.Streams);
    }

    [Fact]
    public void A_table_with_short_cells_at_the_column_edge_stays_one_stream()
    {
        var b = new SyntheticPageBuilder();
        b.Line("Ein Absatz ueber der Tabelle mit viel Text darin", 50, 86);
        for (var i = 0; i < 8; i++)
        {
            b.Line($"Nr. {i}", 50, 100 + (i * Pitch)).Line($"Beschreibung der Zeile {i} in der Tabelle", 200, 100 + (i * Pitch));
        }

        var text = b.Build();

        Assert.Single(text.Streams);
    }

    [Fact]
    public void Detection_can_be_turned_off()
    {
        var b = new SyntheticPageBuilder();
        for (var i = 0; i < Body.Length; i++)
        {
            b.Line(Body[i], 150, 100 + (i * Pitch));
        }

        b.Line("Lösung:", 20, 100 + (2 * Pitch));

        Assert.Equal(2, b.Build().Streams.Count);
        Assert.Single(b.Build(TextLayoutOptions.Default with { MarginLabelMaxChars = 0 }).Streams);
    }
}
