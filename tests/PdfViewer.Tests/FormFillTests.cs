using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using static PdfViewer.Tests.FormModelTests;

namespace PdfViewer.Tests;

/// <summary>G3: value logic, tab navigation over page boundaries, focus with commit/cancel, undo/redo.</summary>
public class FormFillTests
{
    private static readonly FormField Agree = new("agree", FormFieldType.CheckBox, FormFieldAttributes.None,
        new[] { new FormWidget(0, new RectD(100, 100, 14, 14), 0, "Ja") }, FormValue.Empty);

    private static FormField Combo(bool editable) => new("country", FormFieldType.ComboBox,
        FormFieldAttributes.Combo | (editable ? FormFieldAttributes.Edit : FormFieldAttributes.None),
        new[] { new FormWidget(0, new RectD(100, 200, 200, 20), 0, string.Empty) }, FormValue.OfText("Deutschland"),
        options: new[] { "Deutschland", "Österreich", "Schweiz" });

    private static FormField List(bool multi) => new("langs", FormFieldType.ListBox, multi ? FormFieldAttributes.MultiSelect : FormFieldAttributes.None,
        new[] { new FormWidget(0, new RectD(100, 300, 200, 60), 0, string.Empty) }, FormValue.Empty,
        options: new[] { "a", "b", "c", "d", "e" });

    [Fact]
    public void Checkbox_toggles()
    {
        var on = FormValueLogic.ToggleCheckBox(Agree, FormValue.Empty, 0);
        Assert.Equal(0, on.CheckedControl);
        Assert.Equal(FormValue.Empty, FormValueLogic.ToggleCheckBox(Agree, on, 0));
        var readOnly = new FormField("ro", FormFieldType.CheckBox, FormFieldAttributes.ReadOnly, Agree.Widgets, FormValue.Empty);
        Assert.Equal(FormValue.Empty, FormValueLogic.ToggleCheckBox(readOnly, FormValue.Empty, 0));
    }

    [Fact]
    public void Radio_buttons_are_exclusive_and_respect_NoToggleToOff()
    {
        var free = Radio("size", 0, 0, FormFieldAttributes.None, "S", "M", "L");
        var strict = Radio("color", 0, 0, FormFieldAttributes.NoToggleToOff, "r", "g", "b");

        var m = FormValueLogic.ClickRadio(free, FormValue.Empty, 1);
        Assert.Equal(new[] { 1 }, m.Selected); // one value: the others are off
        var l = FormValueLogic.ClickRadio(free, m, 2);
        Assert.Equal(new[] { 2 }, l.Selected);
        Assert.Equal(FormValue.Empty, FormValueLogic.ClickRadio(free, l, 2)); // toggles off

        var g = FormValueLogic.ClickRadio(strict, FormValue.Empty, 1);
        Assert.Equal(g, FormValueLogic.ClickRadio(strict, g, 1)); // NoToggleToOff: stays on
        Assert.Equal(2, FormValueLogic.ClickRadio(strict, g, 2).CheckedControl);
        Assert.Equal(1, FormValueLogic.Click(strict, FormValue.Empty, 1).CheckedControl);
    }

    [Fact]
    public void Text_respects_single_line_max_length_and_comb()
    {
        var single = Text("name", 0, 0);
        Assert.Equal("a b", FormValueLogic.NormalizeText(single, "a\r\nb"));
        Assert.Equal("Grüße ß €", FormValueLogic.TextValue(single, "Grüße ß €")!.Text);

        var multi = Text("notes", 0, 0, FormFieldAttributes.Multiline);
        Assert.Equal("a\nb\nc", FormValueLogic.NormalizeText(multi, "a\r\nb\rc"));

        var code = Text("code", 0, 0, maxLength: 4);
        Assert.Equal("1234", FormValueLogic.NormalizeText(code, "123456"));
        var comb = Text("zip", 0, 0, FormFieldAttributes.Comb, maxLength: 5);
        Assert.True(comb.IsComb);
        Assert.Equal("12345", FormValueLogic.TextValue(comb, "12345678")!.Text);

        Assert.Null(FormValueLogic.TextValue(Text("ro", 0, 0, FormFieldAttributes.ReadOnly), "x"));
        Assert.Null(FormValueLogic.TextValue(Agree, "x"));
    }

    [Fact]
    public void Combo_box_takes_options_and_free_text_only_if_editable()
    {
        var fixedCombo = Combo(editable: false);
        Assert.Equal("Österreich", FormValueLogic.SelectOption(fixedCombo, 1)!.Text);
        Assert.Null(FormValueLogic.SelectOption(fixedCombo, 3));
        Assert.Equal("Schweiz", FormValueLogic.TextValue(fixedCombo, "Schweiz")!.Text);
        Assert.Null(FormValueLogic.TextValue(fixedCombo, "Frankreich"));
        Assert.Equal("Frankreich", FormValueLogic.TextValue(Combo(editable: true), "Frankreich")!.Text);
        Assert.Equal(2, FormValueLogic.IndexOfOption(fixedCombo, "Schweiz"));
    }

    [Fact]
    public void List_box_selection_with_ctrl_and_shift()
    {
        var single = List(multi: false);
        Assert.Equal(new[] { 2 }, FormValueLogic.ListClick(single, FormValue.OfSelection(new[] { 1 }), 2, ctrl: true, shift: false, anchor: 1).Selected);

        var multi = List(multi: true);
        var v = FormValueLogic.ListClick(multi, FormValue.Empty, 1, false, false, -1);
        Assert.Equal(new[] { 1 }, v.Selected);
        v = FormValueLogic.ListClick(multi, v, 3, ctrl: true, shift: false, anchor: 1);
        Assert.Equal(new[] { 1, 3 }, v.Selected);
        v = FormValueLogic.ListClick(multi, v, 1, ctrl: true, shift: false, anchor: 3);
        Assert.Equal(new[] { 3 }, v.Selected);
        v = FormValueLogic.ListClick(multi, v, 0, ctrl: false, shift: true, anchor: 2);
        Assert.Equal(new[] { 0, 1, 2 }, v.Selected);
        v = FormValueLogic.ListClick(multi, FormValue.OfSelection(new[] { 4 }), 0, ctrl: true, shift: true, anchor: 1);
        Assert.Equal(new[] { 0, 1, 4 }, v.Selected);
    }

    [Fact]
    public void Reset_sets_editable_fields_to_their_defaults()
    {
        var withDefault = new FormField("d", FormFieldType.Text, FormFieldAttributes.None, Text("d", 0, 0).Widgets, FormValue.OfText("Datei"), FormValue.OfText("Standard"));
        var model = Model(3, withDefault, Text("ro", 0, 30, FormFieldAttributes.ReadOnly), Agree);
        var reset = FormValueLogic.ResetValues(new[] { model, FormModel.Empty(4, FormKind.XfaFull) });
        Assert.Equal(new[] { "d", "agree" }, reset.Select(r => r.Name));
        Assert.Equal("Standard", reset[0].Value.Text);
        Assert.Equal(FormValue.Empty, reset[1].Value);
        Assert.All(reset, r => Assert.Equal(3, r.SourceId));
    }

    [Fact]
    public void Auto_font_size_fits_the_field()
    {
        Assert.Equal(10, FormValueLogic.EditorFontSize(new FormField("f", FormFieldType.Text, FormFieldAttributes.None, Array.Empty<FormWidget>(), FormValue.Empty, fontSize: 10), 20));
        Assert.Equal(12, FormValueLogic.EditorFontSize(Text("n", 0, 0, FormFieldAttributes.Multiline), 80));
        var auto = FormValueLogic.EditorFontSize(Text("a", 0, 0), 20);
        Assert.InRange(auto, 12, 16);
        Assert.Equal(4, FormValueLogic.EditorFontSize(Text("a", 0, 0), 2));
        Assert.Equal(24, FormValueLogic.EditorFontSize(Text("a", 0, 0), 200));
    }

    private static (IReadOnlyList<PageRef> Pages, Func<int, FormModel?> ModelOf) TwoPages()
    {
        var model = Model(1,
            Text("p1a", 0, 50, order: 0), Text("p1b", 0, 100, order: 1), Text("ro", 0, 150, FormFieldAttributes.ReadOnly, order: 2),
            Radio("color", 1, 40, FormFieldAttributes.None, "r", "g", "b"),
            Text("p2a", 1, 50, order: 0), Text("p2b", 1, 100, order: 1));
        return (new[] { new PageRef(1, 0), new PageRef(1, 1) }, id => id == 1 ? model : null);
    }

    [Fact]
    public void Tab_goes_across_pages_and_wraps()
    {
        var (pages, modelOf) = TwoPages();
        var order = FormNavigator.TabOrder(pages, modelOf, FormFieldValueStore.Empty);

        // Read-only fields are skipped; the radio group is one stop.
        Assert.Equal(new[] { "p1a", "p1b", "p2a", "p2b", "color" }, order.Select(t => t.Field.Name));
        Assert.Equal(new[] { 0, 0, 1, 1, 1 }, order.Select(t => t.DisplayPage));

        var t = FormNavigator.Next(order, null, forward: true)!.Value;
        Assert.Equal("p1a", t.Field.Name);
        t = FormNavigator.Next(order, t, true)!.Value;
        t = FormNavigator.Next(order, t, true)!.Value;
        Assert.Equal(("p2a", 1), (t.Field.Name, t.DisplayPage)); // over the page break
        t = FormNavigator.Next(order, t, false)!.Value;
        Assert.Equal("p1b", t.Field.Name); // Shift+Tab back
        Assert.Equal("color", FormNavigator.Next(order, order[0], false)!.Value.Field.Name); // wraps backwards
        Assert.Equal("p1a", FormNavigator.Next(order, order[^1], true)!.Value.Field.Name); // wraps forwards

        // Without focus: the first stop on or after the current page, backwards the last one before it.
        Assert.Equal("p2a", FormNavigator.Next(order, null, true, fromPage: 1)!.Value.Field.Name);
        Assert.Equal("p1b", FormNavigator.Next(order, null, false, fromPage: 1)!.Value.Field.Name);
        Assert.Null(FormNavigator.Next(Array.Empty<FormTarget>(), null, true));
    }

    [Fact]
    public void Tab_follows_the_displayed_page_order()
    {
        var (pages, modelOf) = TwoPages();
        var swapped = new[] { pages[1], pages[0] };
        var order = FormNavigator.TabOrder(swapped, modelOf, FormFieldValueStore.Empty);
        Assert.Equal(new[] { "p2a", "p2b", "color", "p1a", "p1b" }, order.Select(t => t.Field.Name));

        // A page shown twice is visited twice; radio group stop = checked button.
        var twice = new[] { pages[1], pages[1] };
        var values = FormFieldValueStore.Empty.Set(1, "color", FormValue.OfChecked(2));
        order = FormNavigator.TabOrder(twice, modelOf, values);
        Assert.Equal(6, order.Count);
        Assert.Equal(2, order.First(o => o.Field.Name == "color").Widget.ControlIndex);
    }

    [Fact]
    public void Focus_commits_changes_once_and_cancels_with_escape()
    {
        var (pages, modelOf) = TwoPages();
        var target = FormNavigator.TabOrder(pages, modelOf, FormFieldValueStore.Empty)[0];
        var focus = new FormFocus();
        var changed = 0;
        focus.Changed += (_, _) => changed++;

        Assert.True(focus.Focus(target, FormValue.OfText("alt")));
        Assert.True(focus.Focus(target, FormValue.OfText("alt"))); // same widget: no change event
        Assert.Equal(1, changed);

        focus.Edit("alt");
        Assert.Null(focus.Commit()); // unchanged: no undo step

        focus.Edit("neu ä");
        var commit = focus.Commit()!.Value;
        Assert.Equal("neu ä", commit.Value.Text);
        Assert.Equal("p1a", commit.Target.Field.Name);
        Assert.Null(focus.Commit()); // nothing pending any more

        focus.Edit("verworfen");
        Assert.True(focus.Cancel());
        Assert.False(focus.HasFocus);
        Assert.Null(focus.Commit());
        Assert.Equal(2, changed);

        var readOnly = new FormTarget(0, 1, Text("ro", 0, 0, FormFieldAttributes.ReadOnly), Text("ro", 0, 0).Widgets[0]);
        Assert.False(focus.Focus(readOnly, FormValue.Empty));
    }

    [Fact]
    public void Committed_values_are_undo_steps()
    {
        var model = new PageListModel();
        model.Reset(new[] { new PageRef(1, 0) });
        var focus = new FormFocus();
        var target = new FormTarget(0, 1, Text("name", 0, 0), Text("name", 0, 0).Widgets[0]);
        focus.Focus(target, model.FormValues.ValueOf(1, target.Field));
        focus.Edit("Erster");
        var c = focus.Commit()!.Value;
        Assert.True(model.SetFormValue(c.Target.SourceId, c.Target.Field.Name, c.Value));
        focus.Edit("Zweiter");
        c = focus.Commit()!.Value;
        Assert.True(model.SetFormValue(c.Target.SourceId, c.Target.Field.Name, c.Value));

        Assert.True(model.Undo());
        Assert.Equal("Erster", model.FormValues.ValueOf(1, target.Field).Text);
        Assert.True(model.Undo());
        Assert.Equal(string.Empty, model.FormValues.ValueOf(1, target.Field).Text);
        Assert.False(model.IsDirty);
        Assert.True(model.Redo());
        Assert.Equal("Erster", model.FormValues.ValueOf(1, target.Field).Text);

        var toggle = new FormTarget(0, 1, Agree, Agree.Widgets[0]);
        Assert.Equal(0, FormFocus.Toggle(toggle, FormValue.Empty).CheckedControl);
    }
}
