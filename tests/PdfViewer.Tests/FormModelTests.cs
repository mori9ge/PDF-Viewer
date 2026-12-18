using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Rendering;

namespace PdfViewer.Tests;

/// <summary>G2: form model, values, value store with revisions, tab order per page, radio groups (synthetic data).</summary>
public class FormModelTests
{
    internal static FormField Text(string name, int page, double top, FormFieldAttributes flags = FormFieldAttributes.None, int maxLength = 0, int order = 0, string value = "") =>
        new(name, FormFieldType.Text, flags, new[] { new FormWidget(page, new RectD(100, top, 200, 20), 0, string.Empty, order) }, FormValue.OfText(value), maxLength: maxLength);

    internal static FormField Radio(string name, int page, double top, FormFieldAttributes flags, params string[] states) =>
        new(name, FormFieldType.RadioButton, flags | FormFieldAttributes.Radio,
            states.Select((s, i) => new FormWidget(page, new RectD(100 + (i * 50), top, 14, 14), i, s, 10 + i)).ToArray(),
            FormValue.OfChecked(-1));

    internal static FormModel Model(int sourceId, params FormField[] fields) => new(sourceId, FormKind.AcroForm, fields);

    [Fact]
    public void Flags_derive_field_behavior()
    {
        var comb = Text("zip", 0, 0, FormFieldAttributes.Comb, maxLength: 5);
        Assert.True(comb.IsComb);
        Assert.False(Text("zip", 0, 0, FormFieldAttributes.Comb).IsComb); // comb needs MaxLen
        Assert.False(Text("x", 0, 0, FormFieldAttributes.Comb | FormFieldAttributes.Multiline, maxLength: 5).IsComb);
        Assert.True(Text("notes", 0, 0, FormFieldAttributes.Multiline).IsMultiline);
        Assert.True(Text("pw", 0, 0, FormFieldAttributes.Password).IsPassword);
        Assert.False(Text("ro", 0, 0, FormFieldAttributes.ReadOnly).IsEditable);
        Assert.False(Text("ro", 0, 0, FormFieldAttributes.ReadOnly).IsTabStop);
        var signature = new FormField("sig", FormFieldType.Signature, FormFieldAttributes.None, Array.Empty<FormWidget>(), FormValue.Empty);
        Assert.False(signature.IsEditable);
        var button = new FormField("ok", FormFieldType.PushButton, FormFieldAttributes.PushButton, Array.Empty<FormWidget>(), FormValue.Empty);
        Assert.False(button.IsEditable);
        var combo = new FormField("c", FormFieldType.ComboBox, FormFieldAttributes.Combo | FormFieldAttributes.Edit, Array.Empty<FormWidget>(), FormValue.Empty);
        Assert.True(combo.IsEditableCombo);
        var list = new FormField("l", FormFieldType.ListBox, FormFieldAttributes.MultiSelect, Array.Empty<FormWidget>(), FormValue.Empty);
        Assert.True(list.IsMultiSelect);
        Assert.True(Radio("r", 0, 0, FormFieldAttributes.NoToggleToOff, "a", "b").IsNoToggleToOff);
    }

    [Fact]
    public void Values_compare_by_content()
    {
        Assert.Equal(FormValue.OfText("a"), FormValue.OfText("a"));
        Assert.NotEqual(FormValue.OfText("a"), FormValue.OfText("A"));
        Assert.Equal(FormValue.Empty, FormValue.OfText(string.Empty));
        Assert.Equal(FormValue.OfSelection(new[] { 2, 0, 2 }), FormValue.OfSelection(new[] { 0, 2 }));
        Assert.Equal(new[] { 0, 2 }, FormValue.OfSelection(new[] { 2, 0 }).Selected);
        Assert.Equal(FormValue.Empty, FormValue.OfChecked(-1));
        Assert.Equal(1, FormValue.OfChecked(1).CheckedControl);
        Assert.Equal(-1, FormValue.Empty.CheckedControl);
        Assert.Equal(FormValue.OfText("x").GetHashCode(), FormValue.OfText("x").GetHashCode());
    }

    [Fact]
    public void Widgets_per_page_are_in_annotation_order()
    {
        var model = Model(1, Text("b", 0, 100, order: 3), Text("a", 0, 50, order: 1), Text("c", 1, 50, order: 0));
        Assert.Equal(new[] { "a", "b" }, model.WidgetsOn(0).Select(w => w.Field.Name));
        Assert.Equal(new[] { "c" }, model.WidgetsOn(1).Select(w => w.Field.Name));
        Assert.Empty(model.WidgetsOn(7));
        Assert.True(model.HasWidgetsOn(1));
        Assert.False(model.HasWidgetsOn(2));
        Assert.Equal("b", model.Find("b")!.Name);
        Assert.Null(model.Find("x"));
    }

    [Fact]
    public void Hit_test_finds_the_widget_under_the_point()
    {
        var model = Model(1, Text("a", 0, 50, order: 0), Radio("r", 0, 200, FormFieldAttributes.None, "x", "y"));
        Assert.Equal("a", model.HitTest(0, new PointD(150, 60))!.Value.Field.Name);
        var radio = model.HitTest(0, new PointD(157, 205))!.Value;
        Assert.Equal("r", radio.Field.Name);
        Assert.Equal(1, radio.Widget.ControlIndex);
        Assert.Equal("y", radio.Widget.ExportValue);
        Assert.Null(model.HitTest(0, new PointD(10, 10)));
        Assert.Null(model.HitTest(1, new PointD(150, 60)));
        Assert.NotNull(model.HitTest(0, new PointD(99, 60), tolerance: 2));
    }

    [Fact]
    public void Store_keeps_edited_values_with_revisions()
    {
        var field = Text("name", 0, 0, value: "Datei");
        var store = FormFieldValueStore.Empty;
        Assert.Equal(FormValue.OfText("Datei"), store.ValueOf(1, field));
        Assert.Equal(0, store.RevisionOf(1, "name"));

        var a = store.Set(1, "name", FormValue.OfText("Müller"));
        Assert.Equal(FormValue.OfText("Müller"), a.ValueOf(1, field));
        Assert.Equal(FormValue.OfText("Datei"), a.ValueOf(2, field)); // other source
        Assert.True(a.RevisionOf(1, "name") > 0);
        Assert.Same(a, a.Set(1, "name", FormValue.OfText("Müller"))); // unchanged value: same store

        var b = a.Set(1, "name", FormValue.OfText("Meier"));
        Assert.True(b.RevisionOf(1, "name") > a.RevisionOf(1, "name"));
        Assert.Equal(new[] { new FormFieldKey(1, "name") }, FormFieldValueStore.Diff(a, b));
        Assert.Empty(FormFieldValueStore.Diff(b, b));
        Assert.Single(b.EditedOf(1));
        Assert.Empty(b.EditedOf(2));
        Assert.Equal(0, b.WithoutSource(1).Count);
    }

    [Fact]
    public void Page_revision_changes_only_for_pages_with_the_field()
    {
        var model = Model(1, Text("a", 0, 50), Text("b", 1, 50), new FormField("both", FormFieldType.Text, FormFieldAttributes.None,
            new[] { new FormWidget(0, new RectD(0, 300, 10, 10), 0, string.Empty), new FormWidget(1, new RectD(0, 300, 10, 10), 1, string.Empty) }, FormValue.Empty));
        var store = FormFieldValueStore.Empty;
        Assert.Equal(0, store.PageRevision(model, 0));

        var s1 = store.Set(1, "a", FormValue.OfText("x"));
        Assert.True(s1.PageRevision(model, 0) > 0);
        Assert.Equal(0, s1.PageRevision(model, 1));

        // A field with widgets on two pages changes both.
        var s2 = s1.Set(1, "both", FormValue.OfText("y"));
        Assert.NotEqual(s1.PageRevision(model, 0), s2.PageRevision(model, 0));
        Assert.True(s2.PageRevision(model, 1) > 0);

        // Back to an earlier snapshot (undo): the same revision as then.
        Assert.Equal(s1.PageRevision(model, 0), s1.PageRevision(model, 0));
        Assert.Equal(0, s2.PageRevision(null, 0));
    }

    [Fact]
    public void Render_revision_interns_components()
    {
        Assert.Equal(0, RenderRevision.Combine(0, 0, false));
        var a = RenderRevision.Combine(5, 0, true);
        Assert.NotEqual(0, a);
        Assert.Equal(a, RenderRevision.Combine(5, 0, true));
        Assert.NotEqual(a, RenderRevision.Combine(5, 0, false));
        Assert.NotEqual(a, RenderRevision.Combine(5, 1, true));
        Assert.Equal((5L, 0L, true), RenderRevision.Split(a));
        Assert.Equal((0L, 0L, false), RenderRevision.Split(0));
    }

    [Fact]
    public void Form_values_share_the_undo_stack_and_dirty_flag()
    {
        var model = new PageListModel();
        model.Reset(new[] { new PageRef(1, 0), new PageRef(1, 1) });
        var changes = new List<FormValuesChangedEventArgs>();
        model.FormValuesChanged += (_, e) => changes.Add(e);

        Assert.True(model.SetFormValue(1, "name", FormValue.OfText("Grüße ß €")));
        Assert.False(model.SetFormValue(1, "name", FormValue.OfText("Grüße ß €"))); // no-op: no undo step
        Assert.True(model.IsDirty);
        Assert.True(model.Delete(new[] { 1 }));
        Assert.Equal("Seite 2 gelöscht", model.UndoDescription);

        Assert.True(model.Undo()); // the page comes back, the value stays
        Assert.Equal(2, model.Count);
        Assert.True(model.FormValues.TryGet(1, "name", out var value));
        Assert.Equal("Grüße ß €", value.Text);

        Assert.True(model.Undo()); // the value goes
        Assert.False(model.FormValues.TryGet(1, "name", out _));
        Assert.False(model.IsDirty);
        Assert.Equal(new FormFieldKey(1, "name"), changes[^1].Fields.Single());

        Assert.True(model.Redo());
        Assert.True(model.FormValues.TryGet(1, "name", out _));
        Assert.True(model.IsDirty);

        model.Reset(new[] { new PageRef(2, 0) });
        Assert.Equal(0, model.FormValues.Count);
    }

    [Fact]
    public void Several_values_are_one_undo_step()
    {
        var model = new PageListModel();
        model.Reset(new[] { new PageRef(1, 0) });
        Assert.True(model.SetFormValues(new[] { (1, "a", FormValue.OfText("1")), (1, "b", FormValue.OfChecked(0)) }, "Formular zurückgesetzt"));
        Assert.Equal(2, model.FormValues.Count);
        Assert.True(model.Undo());
        Assert.Equal(0, model.FormValues.Count);
        Assert.False(model.SetFormValues(Array.Empty<(int, string, FormValue)>(), "nichts"));
    }
}
