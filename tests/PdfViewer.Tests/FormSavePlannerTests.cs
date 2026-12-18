using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using static PdfViewer.Tests.FormModelTests;

namespace PdfViewer.Tests;

/// <summary>G1.2/G5: when the field tree is kept and when the form is flattened (decision 43).</summary>
public class FormSavePlannerTests
{
    // Source 1: a form with fields on pages 0 and 2 (page 1 has none). Source 2: a second form. Source 3: no form.
    private static readonly FormModel Form = Model(1, Text("a", 0, 50), Text("b", 2, 50));
    private static readonly FormModel Other = Model(2, Text("a", 0, 50));

    private static FormModel? ModelOf(int id) => id switch
    {
        1 => Form,
        2 => Other,
        3 => FormModel.Empty(3),
        _ => null,
    };

    private static PageRef[] Pages(params (int Source, int Page)[] pages) => pages.Select(p => new PageRef(p.Source, p.Page)).ToArray();

    [Fact]
    public void No_fields_means_nothing_to_do()
    {
        Assert.Equal(FormSavePlan.NoForms, FormSavePlanner.Plan(Pages((3, 0), (3, 1)), ModelOf, flattenAlways: true));
        Assert.Equal(FormSaveMode.None, FormSavePlanner.Plan(Pages((9, 0)), ModelOf, false).Mode);
    }

    [Fact]
    public void Whole_form_is_preserved_also_reordered_rotated_and_with_other_pages()
    {
        var plan = FormSavePlanner.Plan(Pages((1, 2), (3, 0), (1, 1), (1, 0)), ModelOf, false);
        Assert.Equal(FormSaveMode.Preserve, plan.Mode);
        Assert.Equal(1, plan.FormSourceId);
        Assert.Null(plan.Reason);

        var rotated = Pages((1, 0), (1, 1), (1, 2));
        rotated[1] = rotated[1].Rotated(90);
        Assert.Equal(FormSaveMode.Preserve, FormSavePlanner.Plan(rotated, ModelOf, false).Mode);
    }

    [Fact]
    public void Deleting_a_page_without_fields_keeps_the_form()
    {
        Assert.Equal(FormSaveMode.Preserve, FormSavePlanner.Plan(Pages((1, 0), (1, 2)), ModelOf, false).Mode);
    }

    [Fact]
    public void Missing_page_with_fields_flattens()
    {
        var plan = FormSavePlanner.Plan(Pages((1, 0), (1, 1)), ModelOf, false);
        Assert.Equal(FormSaveMode.Flatten, plan.Mode);
        Assert.True(plan.IsAutomatic);
        Assert.Contains("3", plan.Reason, StringComparison.Ordinal); // page 3 (index 2) is missing
    }

    [Fact]
    public void Duplicated_pages_flatten()
    {
        var withFields = FormSavePlanner.Plan(Pages((1, 0), (1, 1), (1, 2), (1, 0)), ModelOf, false);
        Assert.Equal(FormSaveMode.Flatten, withFields.Mode);
        Assert.Contains("doppelte Feldnamen", withFields.Reason, StringComparison.Ordinal);
        var withoutFields = FormSavePlanner.Plan(Pages((1, 0), (1, 1), (1, 1), (1, 2)), ModelOf, false);
        Assert.Equal(FormSaveMode.Flatten, withoutFields.Mode);
    }

    [Fact]
    public void Two_forms_flatten()
    {
        var plan = FormSavePlanner.Plan(Pages((1, 0), (1, 1), (1, 2), (2, 0)), ModelOf, false);
        Assert.Equal(FormSaveMode.Flatten, plan.Mode);
        Assert.Contains("mehreren Formularen", plan.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Setting_flattens_without_automatic_notice()
    {
        var plan = FormSavePlanner.Plan(Pages((1, 0), (1, 1), (1, 2)), ModelOf, flattenAlways: true);
        Assert.Equal(FormSaveMode.Flatten, plan.Mode);
        Assert.False(plan.IsAutomatic);
        Assert.Contains("Einstellung", plan.Reason, StringComparison.Ordinal);
    }
}
