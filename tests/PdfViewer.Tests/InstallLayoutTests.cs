using PdfViewer.Core.Search;
using PdfViewer.Core.Sessions;
using PdfViewer.Core.Settings;
using PdfViewer.Core.Setup;

namespace PdfViewer.Tests;

/// <summary>Decisions 144, 145: when a start talks to Velopack, and the package id that names the installation folder.</summary>
public sealed class InstallLayoutTests
{
    private const string Installed = @"C:\Users\u\AppData\Local\PDF-Viewer\current";

    [Theory]
    [InlineData("--veloapp-install")]
    [InlineData("--veloapp-updated")]
    [InlineData("--veloapp-obsolete")]
    [InlineData("--veloapp-uninstall")]
    [InlineData("--VELOAPP-INSTALL")]
    [InlineData("--squirrel-install")]
    [InlineData("--squirrel-uninstall")]
    public void HookSwitchWithVersionIsAHook(string hook)
    {
        var args = new[] { hook, "1.2.0" };

        Assert.True(InstallLayout.IsHook(args));
        Assert.True(InstallLayout.ShouldRunVelopack(args, @"C:\Portable", _ => false)); // Velopack answers it and ends the process
        Assert.Empty(StartArguments.Files(args)); // never opened as a file, should it ever get that far
    }

    [Theory]
    [InlineData("")]
    [InlineData("--veloapp-install")] // Velopack needs the version too
    [InlineData(@"C:\a.pdf|--veloapp-install|1.0.0")]
    [InlineData("--veloapp-installer|1.0.0")]
    [InlineData("--uitest|1.0.0")]
    [InlineData(@"C:\a.pdf")]
    public void OtherCommandLinesAreNoHook(string commandLine)
    {
        var args = commandLine.Length == 0 ? Array.Empty<string>() : commandLine.Split('|');
        Assert.False(InstallLayout.IsHook(args));
    }

    [Fact]
    public void InstalledLayoutRunsVelopack()
    {
        var asked = new List<string>();
        Assert.True(InstallLayout.ShouldRunVelopack(new[] { @"C:\a.pdf" }, Installed, p => { asked.Add(p); return true; }));
        Assert.Equal(new[] { @"C:\Users\u\AppData\Local\PDF-Viewer\Update.exe" }, asked);
    }

    [Theory]
    [InlineData(@"C:\Users\u\source\repos\PDF-Viewer\src\PdfViewer.App\bin\Debug\net10.0-windows10.0.19041.0")]
    [InlineData(@"D:\Tools\PdfViewer-1.1.0-win-x64")]
    [InlineData(@"C:\")]
    public void WithoutUpdateExeNothingTalksToVelopack(string folder)
    {
        Assert.False(InstallLayout.ShouldRunVelopack(Array.Empty<string>(), folder, _ => false));
        Assert.False(InstallLayout.ShouldRunVelopack(new[] { @"C:\a.pdf" }, folder, _ => false));
    }

    [Fact]
    public void UpdateExeOfAFolderWithTrailingSeparator() =>
        Assert.Equal(@"C:\Users\u\AppData\Local\PDF-Viewer\Update.exe", InstallLayout.UpdateExePath(Installed + @"\"));

    [Fact]
    public void PackageIdDiffersFromTheDataFolders()
    {
        // Setup installs into %LOCALAPPDATA%\<id> and uninstall deletes it; the search index and the settings must
        // live elsewhere (Windows compares folder names without case).
        var index = Path.GetFileName(Path.GetDirectoryName(SearchIndexStore.DefaultFolder));
        var settings = Path.GetFileName(Path.GetDirectoryName(SettingsStore.DefaultPath));
        Assert.Equal("PdfViewer", index);
        Assert.NotEqual(InstallLayout.PackageId, index, StringComparer.OrdinalIgnoreCase);
        Assert.NotEqual(InstallLayout.PackageId, settings, StringComparer.OrdinalIgnoreCase);
        Assert.Matches("^[A-Za-z0-9][A-Za-z0-9._-]*$", InstallLayout.PackageId); // a valid NuGet/Velopack id
    }
}
