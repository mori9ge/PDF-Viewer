using PdfViewer.Core.IO;

namespace PdfViewer.Tests;

public sealed class AppTempFolderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "PdfViewerTempTest-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Subfolders_are_unique_and_cleanup_removes_everything()
    {
        var temp = new AppTempFolder(_root);
        var a = temp.CreateSubfolder("drag");
        var b = temp.CreateSubfolder("drag");
        File.WriteAllText(Path.Combine(a, "x.pdf"), "x");
        File.WriteAllText(Path.Combine(b, "x.pdf"), "y");

        Assert.NotEqual(a, b);
        Assert.Equal(2, temp.CleanUp());
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    [Fact]
    public void Files_in_use_are_skipped()
    {
        var temp = new AppTempFolder(_root);
        var dir = temp.CreateSubfolder("drag");
        var locked = Path.Combine(dir, "offen.pdf");
        File.WriteAllText(Path.Combine(dir, "frei.pdf"), "x");
        using (new FileStream(locked, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            Assert.Equal(1, temp.CleanUp());
            Assert.True(File.Exists(locked));
        }

        Assert.Equal(1, temp.CleanUp());
    }

    [Fact]
    public void Cleanup_of_a_missing_root_does_nothing() =>
        Assert.Equal(0, new AppTempFolder(_root).CleanUp());

    [Theory]
    [InlineData("Bericht: Q3/2026?", "Bericht_ Q3_2026_")]
    [InlineData("  ", "Dokument")]
    [InlineData("name.", "name")]
    public void Safe_file_names(string input, string expected) =>
        Assert.Equal(expected, AppTempFolder.SafeFileName(input));

    // ---------------------------------------------------------------- decision 116: never through a reparse point

    [Theory]
    [InlineData(FileAttributes.Normal, TempEntryAction.DeleteFile)]
    [InlineData(FileAttributes.Archive, TempEntryAction.DeleteFile)]
    [InlineData(FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System, TempEntryAction.DeleteFile)]
    [InlineData(FileAttributes.Directory, TempEntryAction.Descend)]
    [InlineData(FileAttributes.Directory | FileAttributes.ReadOnly | FileAttributes.Hidden, TempEntryAction.Descend)]
    [InlineData(FileAttributes.Directory | FileAttributes.ReparsePoint, TempEntryAction.Skip)] // junction, directory link, mount point
    [InlineData(FileAttributes.ReparsePoint, TempEntryAction.Skip)] // file link
    [InlineData(FileAttributes.Archive | FileAttributes.ReparsePoint | FileAttributes.Offline, TempEntryAction.Skip)] // cloud placeholder
    public void Classify_SkipsEveryReparsePoint(FileAttributes attributes, TempEntryAction expected) =>
        Assert.Equal(expected, AppTempFolder.Classify(attributes));

    [Fact]
    public void MayClean_OnlyWithoutReparsePointsAboveTheEntries()
    {
        Assert.True(AppTempFolder.MayClean(new FileAttributes?[] { FileAttributes.Directory, FileAttributes.Directory }));
        Assert.True(AppTempFolder.MayClean(new FileAttributes?[] { null, FileAttributes.Directory })); // not created yet
        Assert.False(AppTempFolder.MayClean(new FileAttributes?[] { FileAttributes.Directory | FileAttributes.ReparsePoint, FileAttributes.Directory }));
        Assert.False(AppTempFolder.MayClean(new FileAttributes?[] { FileAttributes.Directory, FileAttributes.Directory | FileAttributes.ReparsePoint }));
        Assert.True(AppTempFolder.MayClean(Array.Empty<FileAttributes?>()));
    }

    [Fact]
    public void ReadOnly_files_and_nested_folders_are_deleted()
    {
        var temp = new AppTempFolder(_root);
        var dir = Path.Combine(temp.CreateSubfolder("print"), "a", "b");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "x.pdf");
        File.WriteAllText(file, "x");
        File.SetAttributes(file, FileAttributes.ReadOnly);

        Assert.Equal(1, temp.CleanUp());
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    [Fact]
    public void TryDeleteFolder_removes_one_subfolder_and_keeps_the_others()
    {
        var temp = new AppTempFolder(_root);
        var a = temp.CreateSubfolder("drag");
        var b = temp.CreateSubfolder("drag");
        File.WriteAllText(Path.Combine(a, "x.pdf"), "x");
        File.WriteAllText(Path.Combine(b, "y.pdf"), "y");

        Assert.True(AppTempFolder.TryDeleteFolder(a));
        Assert.False(Directory.Exists(a));
        Assert.True(File.Exists(Path.Combine(b, "y.pdf")));
        Assert.True(AppTempFolder.TryDeleteFolder(a)); // gone counts as deleted
    }

    [Fact]
    public void TryDeleteFolder_keeps_a_file_in_use_and_reports_it()
    {
        var temp = new AppTempFolder(_root);
        var dir = temp.CreateSubfolder("drag");
        var locked = Path.Combine(dir, "offen.pdf");
        using (new FileStream(locked, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            Assert.False(AppTempFolder.TryDeleteFolder(dir));
            Assert.True(File.Exists(locked));
        }

        Assert.True(AppTempFolder.TryDeleteFolder(dir));
    }
}
