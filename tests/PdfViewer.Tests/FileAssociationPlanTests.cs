using PdfViewer.Core.Sessions;
using PdfViewer.Core.Setup;

namespace PdfViewer.Tests;

/// <summary>
/// Decision 148: which registry entries make the app selectable for .pdf, and that removing them touches nothing else. The
/// plans run against <see cref="FakeRegistry"/>; the real registry is tested in the integration tests.
/// </summary>
public sealed class FileAssociationPlanTests
{
    private const string Exe = @"C:\Users\u\AppData\Local\PDF-Viewer\current\PdfViewer.exe";
    private const string ProgId = @"Software\Classes\PdfViewer.Document.1";
    private const string Capabilities = @"Software\PDF-Viewer\Capabilities";
    private const string OpenWith = @"Software\Classes\.pdf\OpenWithProgids";
    private const string Registered = @"Software\RegisteredApplications";

    [Fact]
    public void Registration_holds_exactly_these_entries()
    {
        var plan = FileAssociationPlan.Register(FileAssociation.ForPdf(Exe));

        Assert.Equal(FileAssociationProblem.None, plan.Problem);
        Assert.Equal(
            new RegistryOperation[]
            {
                new SetRegistryValue(ProgId, "", "PDF-Dokument"),
                new SetRegistryValue(ProgId + @"\DefaultIcon", "", $"\"{Exe}\",0"),
                new SetRegistryValue(ProgId + @"\shell\open\command", "", $"\"{Exe}\" \"%1\""),
                new SetRegistryValue(Capabilities, "ApplicationName", "PDF-Viewer"),
                new SetRegistryValue(Capabilities, "ApplicationDescription", "PDF-Dateien lesen, durchsuchen, bearbeiten, ausfüllen und drucken"),
                new SetRegistryValue(Capabilities, "ApplicationIcon", $"\"{Exe}\",0"),
                new SetRegistryValue(Capabilities + @"\FileAssociations", ".pdf", "PdfViewer.Document.1"),
                new SetRegistryValue(OpenWith, "PdfViewer.Document.1", ""),
                new SetRegistryValue(Registered, "PDF-Viewer", Capabilities),
            },
            plan.Operations);
    }

    [Fact]
    public void Removal_holds_exactly_these_steps()
    {
        var plan = FileAssociationPlan.Unregister(FileAssociation.ForPdf(Exe));

        Assert.Equal(FileAssociationProblem.None, plan.Problem);
        Assert.Equal(
            new RegistryOperation[]
            {
                new DeleteRegistryValue(Registered, "PDF-Viewer"),
                new DeleteEmptyRegistryKey(Registered),
                new DeleteRegistryValue(OpenWith, "PdfViewer.Document.1"),
                new DeleteEmptyRegistryKey(OpenWith),
                new DeleteEmptyRegistryKey(@"Software\Classes\.pdf"),
                new DeleteRegistryTree(Capabilities),
                new DeleteEmptyRegistryKey(@"Software\PDF-Viewer"),
                new DeleteRegistryTree(ProgId),
            },
            plan.Operations);
    }

    [Fact]
    public void The_app_never_makes_itself_the_default()
    {
        var all = FileAssociationPlan.Register(FileAssociation.ForPdf(Exe)).Operations
            .Concat(FileAssociationPlan.Unregister(FileAssociation.ForPdf(Exe)).Operations)
            .ToList();

        Assert.DoesNotContain(all, o => o.Key.Contains("UserChoice", StringComparison.OrdinalIgnoreCase) || o.Key.Contains("FileExts", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(all.OfType<SetRegistryValue>(), o => o.Key == @"Software\Classes\.pdf"); // default program of the extension
    }

    [Fact]
    public void Same_input_same_plan_and_a_second_run_changes_nothing()
    {
        var app = FileAssociation.ForPdf(Exe);
        Assert.Equal(FileAssociationPlan.Register(app).Operations, FileAssociationPlan.Register(app).Operations);
        Assert.Equal(FileAssociationPlan.Unregister(app).Operations, FileAssociationPlan.Unregister(app).Operations);

        var registry = new FakeRegistry();
        registry.Run(FileAssociationPlan.Register(app));
        var once = registry.Dump();
        registry.Run(FileAssociationPlan.Register(app));
        Assert.Equal(once, registry.Dump());

        registry.Run(FileAssociationPlan.Unregister(app));
        var removed = registry.Dump();
        registry.Run(FileAssociationPlan.Unregister(app));
        Assert.Equal(removed, registry.Dump());
    }

    [Fact]
    public void Registering_again_repairs_path_and_icon()
    {
        var registry = new FakeRegistry();
        registry.Run(FileAssociationPlan.Register(FileAssociation.ForPdf(@"D:\alt\current\PdfViewer.exe")));
        registry.Run(FileAssociationPlan.Register(FileAssociation.ForPdf(Exe)));

        var fresh = new FakeRegistry();
        fresh.Run(FileAssociationPlan.Register(FileAssociation.ForPdf(Exe)));
        Assert.Equal(fresh.Dump(), registry.Dump());
    }

    [Fact]
    public void Removal_mirrors_the_registration_on_an_empty_registry()
    {
        var registry = new FakeRegistry();
        registry.Run(FileAssociationPlan.Register(FileAssociation.ForPdf(Exe)));
        Assert.NotEmpty(registry.Dump());

        registry.Run(FileAssociationPlan.Unregister(FileAssociation.ForPdf(Exe)));
        Assert.Empty(registry.Dump());
    }

    [Fact]
    public void Removal_leaves_everything_of_others()
    {
        var registry = new FakeRegistry();
        registry.Set(@"Software\Classes\.pdf", "", "Other.Pdf");
        registry.Set(@"Software\Classes\.pdf", "Content Type", "application/pdf");
        registry.Set(@"Software\Classes\.pdf\ShellNew", "NullFile", "");
        registry.Set(OpenWith, "Other.Pdf", "");
        registry.Set(@"Software\Classes\Other.Pdf\shell\open\command", "", "other.exe");
        registry.Set(@"Software\Classes\PdfViewer.Document.10", "", "similar name");
        registry.Set(@"Software\PDF-Viewer", "Foreign", "value next to the capabilities");
        registry.Set(@"Software\PDF-Viewer 2\Capabilities", "ApplicationName", "similar name");
        registry.Set(Registered, "Other", @"Software\Other\Capabilities");
        registry.Set(@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.pdf\UserChoice", "ProgId", "PdfViewer.Document.1");
        var before = registry.Dump();

        registry.Run(FileAssociationPlan.Register(FileAssociation.ForPdf(Exe)));
        Assert.All(before, entry => Assert.Contains(entry, registry.Dump())); // registering overwrites nothing either
        registry.Run(FileAssociationPlan.Unregister(FileAssociation.ForPdf(Exe)));

        Assert.Equal(before, registry.Dump());
    }

    [Theory]
    [InlineData(@"C:\Programme mit Leerzeichen\current\PdfViewer.exe")]
    [InlineData(@"C:\Users\Jürgen Größe\AppData\Local\PDF-Viewer\current\PdfViewer.exe")]
    [InlineData(@"C:\Users\A & B (x86), #1 'ok' ^!;=+\current\PdfViewer.exe")]
    [InlineData(@"C:\Users\用户\current\PdfViewer.exe")]
    [InlineData(@"\\server\freigabe $\current\PdfViewer.EXE")]
    public void Unusual_paths_stand_quoted_in_command_and_icon(string path)
    {
        var plan = FileAssociationPlan.Register(FileAssociation.ForPdf(path));

        Assert.Equal(FileAssociationProblem.None, plan.Problem);
        var values = plan.Operations.OfType<SetRegistryValue>().ToDictionary(o => (o.Key, o.Name), o => o.Data);
        Assert.Equal($"\"{path}\" \"%1\"", values[(ProgId + @"\shell\open\command", "")]);
        Assert.Equal($"\"{path}\",0", values[(ProgId + @"\DefaultIcon", "")]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("PdfViewer.exe")] // relative
    [InlineData(@"\current\PdfViewer.exe")] // no drive
    [InlineData(@"C:PdfViewer.exe")]
    [InlineData(@"C:\a\..\PdfViewer.exe")] // not normalized
    [InlineData(@"C:/a/PdfViewer.exe")]
    [InlineData("C:\\a\" --x \"\\PdfViewer.exe")] // would leave the quotation marks
    [InlineData(@"C:\100%1\PdfViewer.exe")] // placeholder of the shell
    [InlineData("C:\\a\n\\PdfViewer.exe")]
    [InlineData("C:\\a\0\\PdfViewer.exe")]
    [InlineData(@"C:\a|b\PdfViewer.exe")]
    [InlineData(@"C:\a*\PdfViewer.exe")]
    [InlineData(@"\\?\C:\a\PdfViewer.exe")]
    [InlineData(@"C:\a\PdfViewer.dll")]
    [InlineData(@"C:\a\")]
    public void Unusable_program_path_gives_no_plan_but_never_blocks_the_removal(string path)
    {
        var app = FileAssociation.ForPdf(path);

        var plan = FileAssociationPlan.Register(app);
        Assert.Equal(FileAssociationProblem.ExecutablePath, plan.Problem);
        Assert.Empty(plan.Operations);

        Assert.Equal(FileAssociationPlan.Unregister(FileAssociation.ForPdf(Exe)).Operations, FileAssociationPlan.Unregister(app).Operations);
    }

    [Theory]
    [InlineData("")]
    [InlineData("PdfViewer")] // no component
    [InlineData("PdfViewer.")]
    [InlineData(".pdf")]
    [InlineData("1Pdf.Document")]
    [InlineData("Pdf-Viewer.Document")]
    [InlineData("Pdf Viewer.Document")]
    [InlineData(@"PdfViewer.Document\shell")]
    [InlineData("PdfViewer.Document\n")]
    [InlineData("PdfViewer.Document.WithMoreThan39Characters1")]
    public void Invalid_ProgId_is_refused_for_both_plans(string progId) =>
        AssertNamesRefused(FileAssociation.ForPdf(Exe) with { ProgId = progId }, FileAssociationProblem.ProgId);

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(@"PDF-Viewer\Sub")]
    [InlineData(@"\")]
    [InlineData("..")]
    [InlineData("PDF-Viewer ")]
    public void Invalid_application_key_is_refused_for_both_plans(string key) =>
        AssertNamesRefused(FileAssociation.ForPdf(Exe) with { ApplicationKey = key }, FileAssociationProblem.ApplicationKey);

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("pdf")]
    [InlineData(".PDF")]
    [InlineData(@".pdf\x")]
    [InlineData(".*")]
    public void Invalid_extension_is_refused_for_both_plans(string extension) =>
        AssertNamesRefused(FileAssociation.ForPdf(Exe) with { Extension = extension }, FileAssociationProblem.Extension);

    [Fact]
    public void Invalid_texts_and_icon_are_refused()
    {
        var app = FileAssociation.ForPdf(Exe);
        Assert.Equal(FileAssociationProblem.DisplayText, FileAssociationPlan.Register(app with { ApplicationName = " " }).Problem);
        Assert.Equal(FileAssociationProblem.DisplayText, FileAssociationPlan.Register(app with { ApplicationDescription = "a\nb" }).Problem);
        Assert.Equal(FileAssociationProblem.DisplayText, FileAssociationPlan.Register(app with { FileTypeName = "@shell32.dll,-1" }).Problem);
        Assert.Equal(FileAssociationProblem.IconPath, FileAssociationPlan.Register(app with { IconPath = "icon.ico" }).Problem);

        var plan = FileAssociationPlan.Register(app with { IconPath = @"C:\i\a.ico", IconIndex = -101 });
        Assert.Contains(new SetRegistryValue(ProgId + @"\DefaultIcon", "", "\"C:\\i\\a.ico\",-101"), plan.Operations);
    }

    [Theory]
    [InlineData(@"C:\Ordner mit Leerzeichen\Bericht 2026.pdf")]
    [InlineData(@"C:\Übergröße\Ä ö ü ß.pdf")]
    [InlineData(@"\\server\freigabe\Ordner A\datei.pdf")]
    [InlineData(@"C:\a\-strich.pdf")]
    public void The_path_of_the_command_is_a_file_to_open(string path) =>
        Assert.Equal(new[] { path }, StartArguments.Files(new[] { path }));

    [Theory]
    [InlineData(Exe, true)]
    [InlineData(@"C:\x\Current\PdfViewer.exe", true)]
    [InlineData(@"C:\x\app-1.2.0\PdfViewer.exe", false)]
    [InlineData(@"C:\x\current\sub\PdfViewer.exe", false)]
    [InlineData(@"C:\PdfViewer.exe", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_the_current_folder_is_a_stable_path(string? path, bool stable) =>
        Assert.Equal(stable, InstallLayout.IsStableProgramPath(path));

    private static void AssertNamesRefused(FileAssociation app, FileAssociationProblem problem)
    {
        foreach (var plan in new[] { FileAssociationPlan.Register(app), FileAssociationPlan.Unregister(app) })
        {
            Assert.Equal(problem, plan.Problem);
            Assert.Empty(plan.Operations); // above all: no "delete Software\Classes\" from an empty name
        }
    }

    /// <summary>Keys with values in memory, names compared without case as in the registry.</summary>
    private sealed class FakeRegistry
    {
        private readonly SortedDictionary<string, SortedDictionary<string, string>> _keys = new(StringComparer.OrdinalIgnoreCase);

        public void Set(string key, string name, string data)
        {
            var parts = key.Split('\\');
            for (var i = 2; i <= parts.Length; i++) // "Software" itself always exists
            {
                var path = string.Join('\\', parts[..i]);
                if (!_keys.ContainsKey(path))
                {
                    _keys[path] = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
            }

            _keys[key][name] = data;
        }

        public void Run(FileAssociationPlan plan)
        {
            foreach (var operation in plan.Operations)
            {
                switch (operation)
                {
                    case SetRegistryValue set:
                        Set(set.Key, set.Name, set.Data);
                        break;
                    case DeleteRegistryValue value when _keys.TryGetValue(value.Key, out var values):
                        values.Remove(value.Name);
                        break;
                    case DeleteRegistryTree tree:
                        Remove(k => k.Equals(tree.Key, StringComparison.OrdinalIgnoreCase) || IsBelow(k, tree.Key));
                        break;
                    case DeleteEmptyRegistryKey empty when _keys.TryGetValue(empty.Key, out var values) && values.Count == 0 && !_keys.Keys.Any(k => IsBelow(k, empty.Key)):
                        _keys.Remove(empty.Key);
                        break;
                }
            }
        }

        /// <summary>All keys and values; <c>Software\Classes</c> exists in every profile and is left out while it is empty.</summary>
        public List<string> Dump() => _keys
            .Where(k => k.Key != @"Software\Classes" || k.Value.Count > 0)
            .SelectMany(k => k.Value.Select(v => $"{k.Key}|{v.Key}={v.Value}").Prepend(k.Key))
            .ToList();

        private static bool IsBelow(string key, string parent) => key.StartsWith(parent + @"\", StringComparison.OrdinalIgnoreCase);

        private void Remove(Func<string, bool> match)
        {
            foreach (var key in _keys.Keys.Where(match).ToList())
            {
                _keys.Remove(key);
            }
        }
    }
}
