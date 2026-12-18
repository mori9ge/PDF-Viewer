using System.Text.Json;
using PdfViewer.Core.Settings;

namespace PdfViewer.Tests;

/// <summary>
/// Phase R4 (decision 121): settings.json remembers open files only with "Beim Start die zuletzt geöffneten Dateien
/// wieder öffnen", never password-protected ones; paths written by older versions or earlier sessions disappear with
/// the next save when the option is off.
/// </summary>
public sealed class RecentFilesSettingsTests : IDisposable
{
    private const string Plain = @"C:\Users\Max\Dokumente\Angebot.pdf";
    private const string Second = @"D:\Projekte\Plan B.pdf";
    private const string Secret = @"C:\Users\Max\Privat\Gehalt.pdf";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "PdfViewerRecent-" + Guid.NewGuid().ToString("N"));

    public RecentFilesSettingsTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static bool IsSecret(string path) => string.Equals(path, Secret, StringComparison.OrdinalIgnoreCase);

    private SettingsStore Store() => new(Path.Combine(_dir, "settings.json")) { IsProtected = IsSecret };

    [Fact]
    public void Option_off_remembers_nothing()
    {
        var s = new AppSettings { RestoreOpenFiles = false };

        s.RememberOpenFiles(new[] { Plain, Second }, Second, IsSecret);

        Assert.Empty(s.LastOpenFiles);
        Assert.Equal(-1, s.LastActiveFile);
    }

    [Fact]
    public void Option_off_settings_file_contains_no_paths()
    {
        var store = Store();
        var s = new AppSettings { RestoreOpenFiles = false, LastOpenFiles = new List<string> { Plain, Second }, LastActiveFile = 1 };

        Assert.True(store.Save(s));

        var json = File.ReadAllText(store.FilePath);
        Assert.DoesNotContain("Angebot", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Plan B", json, StringComparison.Ordinal);
        Assert.DoesNotContain(@":\\", json, StringComparison.Ordinal);
        var root = JsonElement.Parse(json);
        Assert.Equal(0, root.GetProperty(nameof(AppSettings.LastOpenFiles)).GetArrayLength());
        Assert.Equal(-1, root.GetProperty(nameof(AppSettings.LastActiveFile)).GetInt32());
    }

    [Theory]
    [InlineData("""{ "LastOpenFiles": [ "C:\\Users\\Max\\Dokumente\\Angebot.pdf" ], "LastActiveFile": 0 }""")] // version 1, before tabs
    [InlineData("""{ "SettingsVersion": 2, "RestoreOpenFiles": false, "LastOpenFiles": [ "C:\\Users\\Max\\Dokumente\\Angebot.pdf" ], "LastActiveFile": 0 }""")]
    [InlineData("""{ "SettingsVersion": 3, "RestoreOpenFiles": false, "LastOpenFiles": [ "C:\\Users\\Max\\Dokumente\\Angebot.pdf", "C:\\Users\\Max\\Privat\\Gehalt.pdf" ], "LastActiveFile": 1 }""")]
    public void Older_files_lose_their_paths_with_the_next_save_when_the_option_is_off(string older)
    {
        var store = Store();
        File.WriteAllText(store.FilePath, older);

        var s = store.Load();
        Assert.False(s.RestoreOpenFiles);
        Assert.True(store.Save(s)); // any save: sidebar width, colors, the last window closing

        var json = File.ReadAllText(store.FilePath);
        Assert.DoesNotContain(".pdf", json, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(store.Load().LastOpenFiles);
    }

    [Fact]
    public void Option_on_remembers_files_in_tab_order_without_protected_ones()
    {
        var s = new AppSettings { RestoreOpenFiles = true };

        s.RememberOpenFiles(new[] { Plain, Secret, Second }, Second, IsSecret);

        Assert.Equal(new[] { Plain, Second }, s.LastOpenFiles);
        Assert.Equal(1, s.LastActiveFile);
    }

    [Fact]
    public void Protected_active_tab_leaves_no_active_file()
    {
        var s = new AppSettings { RestoreOpenFiles = true };

        s.RememberOpenFiles(new[] { Plain, Secret }, Secret, IsSecret);

        Assert.Equal(new[] { Plain }, s.LastOpenFiles);
        Assert.Equal(-1, s.LastActiveFile);
    }

    [Fact]
    public void File_protected_after_the_list_was_made_is_removed_on_save()
    {
        // Older version or an earlier window wrote the protected file; it turned out protected in this session.
        var store = Store();
        var s = new AppSettings { RestoreOpenFiles = true, LastOpenFiles = new List<string> { Secret, Plain, Second }, LastActiveFile = 2 };

        Assert.True(store.Save(s));

        var back = store.Load();
        Assert.Equal(new[] { Plain, Second }, back.LastOpenFiles);
        Assert.Equal(1, back.LastActiveFile); // still points at "Plan B"
        Assert.DoesNotContain("Gehalt", File.ReadAllText(store.FilePath), StringComparison.Ordinal);
    }

    [Fact]
    public void Option_on_keeps_the_list_unchanged_on_save()
    {
        var store = Store();
        var s = new AppSettings { RestoreOpenFiles = true, LastOpenFiles = new List<string> { Plain, Second }, LastActiveFile = 1 };

        Assert.True(store.Save(s));

        var back = store.Load();
        Assert.Equal(new[] { Plain, Second }, back.LastOpenFiles);
        Assert.Equal(1, back.LastActiveFile);
    }

    [Fact]
    public void Switching_the_option_off_and_on_again_starts_with_an_empty_list()
    {
        var store = Store();
        var s = new AppSettings { RestoreOpenFiles = true };
        s.RememberOpenFiles(new[] { Plain }, Plain, IsSecret);
        Assert.True(store.Save(s));

        s.RestoreOpenFiles = false; // settings window
        Assert.True(store.Save(s));
        Assert.Empty(store.Load().LastOpenFiles);

        s.RestoreOpenFiles = true; // on again: nothing to restore until a window closes with files
        Assert.True(store.Save(s));
        Assert.Empty(store.Load().LastOpenFiles);
    }

    [Fact]
    public void Default_store_uses_the_process_registry_of_protected_files()
    {
        var path = Path.Combine(_dir, "Registriert " + Guid.NewGuid().ToString("N") + ".pdf");
        PdfViewer.Core.Diagnostics.ProtectedDocuments.Shared.Register(path);
        var store = new SettingsStore(Path.Combine(_dir, "default.json"));
        var s = new AppSettings { RestoreOpenFiles = true, LastOpenFiles = new List<string> { Plain, path }, LastActiveFile = 0 };

        Assert.True(store.Save(s));

        Assert.Equal(new[] { Plain }, store.Load().LastOpenFiles);
    }

    [Fact]
    public void Arguments_are_checked()
    {
        var s = new AppSettings();
        Assert.Throws<ArgumentNullException>(() => s.RememberOpenFiles(null!, null, IsSecret));
        Assert.Throws<ArgumentNullException>(() => s.RememberOpenFiles(Array.Empty<string>(), null, null!));
        Assert.Throws<ArgumentNullException>(() => s.PrepareForSave(null!));
    }
}
