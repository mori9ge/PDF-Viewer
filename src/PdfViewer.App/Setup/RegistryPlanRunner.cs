using Microsoft.Win32;
using PdfViewer.Core.Setup;

namespace PdfViewer.App.Setup;

/// <summary>A step that failed: which one and the type of the exception, no key, path or message (decision 149).</summary>
internal sealed record RegistryStepFailure(int Step, string Operation, string ExceptionType);

/// <summary>What a run did: how many steps changed something and which ones failed.</summary>
internal sealed record RegistryPlanResult(int Steps, int Changed, IReadOnlyList<RegistryStepFailure> Failures);

/// <summary>
/// Carries out the steps of a <see cref="FileAssociationPlan"/> below a registry key: <see cref="Registry.CurrentUser"/> in
/// the install hooks, a key of their own in the tests. It decides nothing: what is written and deleted stands in the plan.
/// A step that fails never stops the others.
/// </summary>
internal static class RegistryPlanRunner
{
    public static RegistryPlanResult Run(RegistryKey root, IReadOnlyList<RegistryOperation> operations)
    {
        var changed = 0;
        var failures = new List<RegistryStepFailure>();
        for (var i = 0; i < operations.Count; i++)
        {
            try
            {
                if (Execute(root, operations[i]))
                {
                    changed++;
                }
            }
#pragma warning disable CA1031 // access denied, a key marked for deletion, a policy …: the other steps still run
            catch (Exception ex)
#pragma warning restore CA1031
            {
                failures.Add(new RegistryStepFailure(i + 1, operations[i].GetType().Name, ex.GetType().Name));
            }
        }

        return new RegistryPlanResult(operations.Count, changed, failures);
    }

    /// <summary>One step; true if it changed the registry.</summary>
    private static bool Execute(RegistryKey root, RegistryOperation operation) => operation switch
    {
        SetRegistryValue set => Set(root, set),
        DeleteRegistryValue value => DeleteValue(root, value),
        DeleteRegistryTree tree => DeleteTree(root, tree.Key),
        DeleteEmptyRegistryKey empty => DeleteIfEmpty(root, empty.Key),
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };

    private static bool Set(RegistryKey root, SetRegistryValue set)
    {
        using var key = root.CreateSubKey(set.Key, writable: true);
        if (key.GetValue(set.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string current
            && current == set.Data
            && key.GetValueKind(set.Name) == RegistryValueKind.String)
        {
            return false;
        }

        key.SetValue(set.Name, set.Data, RegistryValueKind.String);
        return true;
    }

    private static bool DeleteValue(RegistryKey root, DeleteRegistryValue value)
    {
        using var key = root.OpenSubKey(value.Key, writable: true);
        if (key?.GetValue(value.Name) is null)
        {
            return false;
        }

        key.DeleteValue(value.Name, throwOnMissingValue: false);
        return true;
    }

    private static bool DeleteTree(RegistryKey root, string path)
    {
        if (!Exists(root, path))
        {
            return false;
        }

        root.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        return true;
    }

    private static bool DeleteIfEmpty(RegistryKey root, string path)
    {
        using (var key = root.OpenSubKey(path))
        {
            if (key is null || key.ValueCount > 0 || key.SubKeyCount > 0)
            {
                return false;
            }
        }

        root.DeleteSubKey(path, throwOnMissingSubKey: false); // refuses a key with subkeys by itself
        return true;
    }

    private static bool Exists(RegistryKey root, string path)
    {
        using var key = root.OpenSubKey(path);
        return key is not null;
    }
}
