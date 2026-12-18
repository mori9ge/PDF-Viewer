using System.Diagnostics;
using System.IO;
using PdfViewer.Core.IO;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decision 116: cleaning the app's temp folder never follows junctions or symbolic links. Real links on Windows:
/// junctions need no privilege (<c>mklink /J</c>); symbolic links need developer mode or elevation and are checked only
/// where they can be created. Before the fix, .NET's recursive enumeration went through a junction under <c>Work</c>
/// and deleted the files of its target, read-only ones included.
/// </summary>
public sealed class TempCleanupTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "PdfViewerJunctionTest-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string _target;
    private readonly List<string> _links = new();

    public TempCleanupTests()
    {
        _target = Path.Combine(_base, "fremd");
        Directory.CreateDirectory(Path.Combine(_target, "unter"));
        File.WriteAllText(Path.Combine(_target, "wichtig.txt"), "nicht löschen");
        File.WriteAllText(Path.Combine(_target, "unter", "auch.txt"), "nicht löschen");
        File.WriteAllText(Path.Combine(_target, "schreibgeschuetzt.txt"), "nicht löschen");
        File.SetAttributes(Path.Combine(_target, "schreibgeschuetzt.txt"), FileAttributes.ReadOnly);
    }

    public void Dispose()
    {
        // Links first (removing a link never touches its target), then the rest.
        foreach (var link in _links.Where(l => Directory.Exists(l) || File.Exists(l)))
        {
            if ((File.GetAttributes(link) & FileAttributes.Directory) != 0)
            {
                Directory.Delete(link, recursive: false);
            }
            else
            {
                File.Delete(link);
            }
        }

        File.SetAttributes(Path.Combine(_target, "schreibgeschuetzt.txt"), FileAttributes.Normal);
        Directory.Delete(_base, recursive: true);
    }

    [Fact]
    public void Cleanup_skips_a_junction_below_the_root_and_deletes_everything_else()
    {
        var temp = new AppTempFolder(Path.Combine(_base, "Work"));
        var drag = temp.CreateSubfolder("drag");
        File.WriteAllText(Path.Combine(drag, "Seiten.pdf"), "x");
        var junction = Junction(Path.Combine(drag, "verweis"), _target);
        var topJunction = Junction(Path.Combine(temp.Root, "verweis-oben"), _target);

        var deleted = temp.CleanUp();

        Assert.Equal(1, deleted); // only Seiten.pdf
        AssertTargetUntouched();
        Assert.True(Directory.Exists(junction) && Directory.Exists(topJunction)); // skipped, not deleted through
        Assert.False(File.Exists(Path.Combine(drag, "Seiten.pdf")));
    }

    [Fact]
    public void Cleanup_of_a_root_that_is_a_junction_deletes_nothing()
    {
        var root = Junction(Path.Combine(_base, "Work"), _target);

        Assert.Equal(0, new AppTempFolder(root).CleanUp());
        AssertTargetUntouched();
    }

    [Fact]
    public void Cleanup_below_a_parent_junction_deletes_nothing()
    {
        // %TEMP%\PdfViewer is a junction, Work below it is an ordinary folder of the target.
        var app = Junction(Path.Combine(_base, "PdfViewer"), _target);
        var root = Path.Combine(app, "unter");

        Assert.Equal(0, new AppTempFolder(root).CleanUp());
        AssertTargetUntouched();
    }

    [Fact]
    public void Deleting_a_subfolder_that_is_or_holds_a_junction_keeps_the_target()
    {
        var temp = new AppTempFolder(Path.Combine(_base, "Work"));
        var swapped = Junction(Path.Combine(temp.Root, "drag-ersetzt"), _target);
        Assert.False(AppTempFolder.TryDeleteFolder(swapped));

        var print = temp.CreateSubfolder("print");
        File.WriteAllText(Path.Combine(print, "Druck.pdf"), "x");
        Junction(Path.Combine(print, "verweis"), _target);
        Assert.False(AppTempFolder.TryDeleteFolder(print)); // the link stays, so the folder is not empty
        Assert.False(File.Exists(Path.Combine(print, "Druck.pdf")));

        AssertTargetUntouched();
    }

    [RequiresFact(TestRequirement.SymbolicLinks)]
    public void Cleanup_skips_symbolic_links_to_files_and_folders()
    {
        var temp = new AppTempFolder(Path.Combine(_base, "Work"));
        var drag = temp.CreateSubfolder("drag");
        var fileLink = Path.Combine(drag, "link.pdf");
        var folderLink = Path.Combine(drag, "ordnerlink");
        File.CreateSymbolicLink(fileLink, Path.Combine(_target, "schreibgeschuetzt.txt"));
        _links.Add(fileLink);
        Directory.CreateSymbolicLink(folderLink, _target);
        _links.Add(folderLink);

        temp.CleanUp();

        AssertTargetUntouched(); // also the read-only attribute of the file behind the file link
        Assert.True(File.Exists(fileLink) && Directory.Exists(folderLink));
    }

    private void AssertTargetUntouched()
    {
        Assert.True(File.Exists(Path.Combine(_target, "wichtig.txt")));
        Assert.True(File.Exists(Path.Combine(_target, "unter", "auch.txt")));
        var readOnly = Path.Combine(_target, "schreibgeschuetzt.txt");
        Assert.True(File.Exists(readOnly));
        Assert.True((File.GetAttributes(readOnly) & FileAttributes.ReadOnly) != 0);
    }

    private string Junction(string link, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        var start = new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add("mklink");
        start.ArgumentList.Add("/J");
        start.ArgumentList.Add(link);
        start.ArgumentList.Add(target);
        using var process = Process.Start(start)!;
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, process.StandardError.ReadToEnd());
        Assert.True((File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0);
        _links.Add(link);
        return link;
    }
}
