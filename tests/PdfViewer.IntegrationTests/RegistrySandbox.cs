using Microsoft.Win32;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// A key of its own below <c>HKCU\Software</c> that stands in for HKEY_CURRENT_USER (decision 149): plans run below it, so
/// not even shared keys such as <c>Software\Classes\.pdf</c> or <c>RegisteredApplications</c> of the real profile are opened.
/// Disposing removes it completely.
/// </summary>
internal sealed class RegistrySandbox : IDisposable
{
    public const string ParentPath = @"Software\PdfViewer.Tests";

    private readonly string _name = Guid.NewGuid().ToString("N");

    public RegistrySandbox() => Root = Registry.CurrentUser.CreateSubKey(Path, writable: true);

    public string Path => $@"{ParentPath}\{_name}";

    public RegistryKey Root { get; }

    public void Set(string key, string name, object data, RegistryValueKind kind = RegistryValueKind.String)
    {
        using var opened = Root.CreateSubKey(key, writable: true);
        opened.SetValue(name, data, kind);
    }

    public string? Get(string key, string name)
    {
        using var opened = Root.OpenSubKey(key);
        return opened?.GetValue(name) as string;
    }

    /// <summary>Every key and value below the sandbox, sorted.</summary>
    public List<string> Dump() => Dump(Root);

    /// <summary>Every key and value below <paramref name="root"/>, sorted; empty for a missing key.</summary>
    public static List<string> Dump(RegistryKey? root)
    {
        var lines = new List<string>();
        if (root is not null)
        {
            Collect(root, string.Empty, lines);
        }

        lines.Sort(StringComparer.Ordinal);
        return lines;
    }

    public void Dispose()
    {
        Root.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(Path, throwOnMissingSubKey: false);
        using (var parent = Registry.CurrentUser.OpenSubKey(ParentPath))
        {
            if (parent is null || parent.SubKeyCount > 0 || parent.ValueCount > 0)
            {
                return; // another test process is still working
            }
        }

        try
        {
            Registry.CurrentUser.DeleteSubKey(ParentPath, throwOnMissingSubKey: false);
        }
        catch (InvalidOperationException)
        {
            // another test process has just created its sandbox
        }
    }

    private static void Collect(RegistryKey key, string path, List<string> lines)
    {
        foreach (var name in key.GetValueNames())
        {
            lines.Add($"{path}|{name}={key.GetValueKind(name)}:{key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)}");
        }

        foreach (var name in key.GetSubKeyNames())
        {
            var sub = path + @"\" + name;
            lines.Add(sub);
            using var opened = key.OpenSubKey(name);
            if (opened is not null)
            {
                Collect(opened, sub, lines);
            }
        }
    }
}
