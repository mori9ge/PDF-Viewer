using PdfViewer.Core.Documents;

namespace PdfViewer.Core.Forms;

/// <summary>How a page list with form fields is written (decision 43).</summary>
public enum FormSaveMode
{
    /// <summary>No page carries form fields.</summary>
    None,

    /// <summary>The form stays fillable: the file is assembled from a working copy of its form source.</summary>
    Preserve,

    /// <summary>The widgets are burned into the page content with their current appearance; the fields disappear.</summary>
    Flatten,
}

/// <summary>The decision for one save or export.</summary>
/// <param name="FormSourceId">The source whose working copy is the base (<see cref="FormSaveMode.Preserve"/>).</param>
/// <param name="Reason">Why the form is flattened (user-facing, German), or null.</param>
/// <param name="IsAutomatic">Flattened by the rules, not by the setting (the app points it out).</param>
public sealed record FormSavePlan(FormSaveMode Mode, int? FormSourceId = null, string? Reason = null, bool IsAutomatic = false)
{
    public static readonly FormSavePlan NoForms = new(FormSaveMode.None);
}

/// <summary>
/// Decides whether the editable field tree can be kept when a page list is written (decision 43, tested). The fields of
/// a document live in its catalog (/AcroForm), not on the pages; PDFium's page import does not copy the catalog.
/// <list type="bullet">
/// <item><b>Preserve</b> if exactly one source of the list has fields, none of its pages appears twice and none of its
/// pages with fields is missing (deleted, or not part of an export) and flattening is not requested.</item>
/// <item><b>Flatten</b> otherwise when fields are involved: two form sources (field names could clash), duplicated
/// pages (duplicate field names), a missing page with fields (its fields would stay invisible in the file), or the
/// setting "Formular beim Speichern flachklopfen".</item>
/// </list>
/// </summary>
public static class FormSavePlanner
{
    public static FormSavePlan Plan(IReadOnlyList<PageRef> pages, Func<int, FormModel?> modelOf, bool flattenAlways)
    {
        var formSources = pages.Select(p => p.SourceId).Distinct().Where(id => modelOf(id) is { HasFields: true }).ToList();
        if (formSources.Count == 0)
        {
            return FormSavePlan.NoForms;
        }

        if (flattenAlways)
        {
            return new FormSavePlan(FormSaveMode.Flatten, Reason: "Einstellung „Formular beim Speichern flachklopfen“");
        }

        if (formSources.Count > 1)
        {
            return Automatic("die Seiten stammen aus mehreren Formularen (gleiche Feldnamen möglich)");
        }

        var sourceId = formSources[0];
        var model = modelOf(sourceId)!;
        var used = pages.Where(p => p.SourceId == sourceId).Select(p => p.SourcePageIndex).ToList();
        if (used.Count != used.Distinct().Count() && used.GroupBy(i => i).Any(g => g.Count() > 1 && model.HasWidgetsOn(g.Key)))
        {
            return Automatic("eine Seite mit Formularfeldern kommt mehrfach vor (doppelte Feldnamen)");
        }

        if (used.Count != used.Distinct().Count())
        {
            // A duplicated page without fields: the working copy holds every page once, so this is not preservable either.
            return Automatic("eine Seite des Formulars kommt mehrfach vor");
        }

        var missing = model.PagesWithWidgets.Where(i => !used.Contains(i)).Order().ToList();
        if (missing.Count > 0)
        {
            var list = string.Join(", ", missing.Take(5).Select(i => (i + 1).ToString(System.Globalization.CultureInfo.CurrentCulture)));
            return Automatic(missing.Count == 1 ? $"die Formularseite {list} fehlt" : $"die Formularseiten {list}{(missing.Count > 5 ? " …" : string.Empty)} fehlen");
        }

        return new FormSavePlan(FormSaveMode.Preserve, sourceId);
    }

    private static FormSavePlan Automatic(string reason) => new(FormSaveMode.Flatten, Reason: reason, IsAutomatic: true);
}
