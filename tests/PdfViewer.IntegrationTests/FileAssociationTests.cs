using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using PdfViewer.App;
using PdfViewer.App.Setup;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Sessions;
using PdfViewer.Core.Setup;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decision 149: the plan of the file association carried out against the registry of the current user, below a
/// <see cref="RegistrySandbox"/> and with a ProgID and app name of the test, so nothing of a real installation or of Windows
/// is touched. Errors go to the log without content and never stop the other steps or a hook.
/// </summary>
[Collection(AppLogTestGroup.Name)]
public sealed class FileAssociationTests
{
    private const string Exe = @"C:\Users\Jürgen Größe\AppData\Local\PDF-Viewer Test\current\PdfViewer.exe";
    private const string OpenWith = @"Software\Classes\.pdf\OpenWithProgids";
    private const string Registered = @"Software\RegisteredApplications";

    private static readonly FileAssociation TestApp = FileAssociation.ForPdf(Exe) with
    {
        ProgId = "PdfViewerTest.Document.1",
        ApplicationKey = "PDF-Viewer Test",
        ApplicationName = "PDF-Viewer Test",
    };

    [RequiresFact(TestRequirement.UserRegistry)]
    public void Register_twice_and_remove_restores_the_registry()
    {
        using var sandbox = new RegistrySandbox();
        FillWithOthers(sandbox);
        var before = sandbox.Dump();
        var notified = 0;

        InstallHooks.Apply(FileAssociationPlan.Register(TestApp), sandbox.Root, () => notified++);
        var registered = sandbox.Dump();
        Assert.Equal($"\"{Exe}\" \"%1\"", sandbox.Get(@"Software\Classes\PdfViewerTest.Document.1\shell\open\command", ""));
        Assert.Equal($"\"{Exe}\",0", sandbox.Get(@"Software\Classes\PdfViewerTest.Document.1\DefaultIcon", ""));
        Assert.Equal("PdfViewerTest.Document.1", sandbox.Get(@"Software\PDF-Viewer Test\Capabilities\FileAssociations", ".pdf"));
        Assert.Equal(string.Empty, sandbox.Get(OpenWith, "PdfViewerTest.Document.1"));
        Assert.Equal(@"Software\PDF-Viewer Test\Capabilities", sandbox.Get(Registered, "PDF-Viewer Test"));
        Assert.All(before, entry => Assert.Contains(entry, registered)); // nothing of others overwritten

        var again = RegistryPlanRunner.Run(sandbox.Root, FileAssociationPlan.Register(TestApp).Operations);
        Assert.Equal(0, again.Changed);
        Assert.Empty(again.Failures);
        Assert.Equal(registered, sandbox.Dump());

        InstallHooks.Apply(FileAssociationPlan.Unregister(TestApp), sandbox.Root, () => notified++);
        Assert.Equal(before, sandbox.Dump());
        Assert.Equal(2, notified);

        var removedAgain = RegistryPlanRunner.Run(sandbox.Root, FileAssociationPlan.Unregister(TestApp).Operations);
        Assert.Equal(0, removedAgain.Changed);
        Assert.Empty(removedAgain.Failures);
    }

    [RequiresFact(TestRequirement.UserRegistry)]
    public void Removal_in_a_profile_without_other_programs_leaves_no_key()
    {
        using var sandbox = new RegistrySandbox();
        sandbox.Root.CreateSubKey(@"Software\Classes").Dispose(); // exists in every profile
        var before = sandbox.Dump();

        Assert.Empty(RegistryPlanRunner.Run(sandbox.Root, FileAssociationPlan.Register(TestApp).Operations).Failures);
        Assert.Empty(RegistryPlanRunner.Run(sandbox.Root, FileAssociationPlan.Unregister(TestApp).Operations).Failures);

        Assert.Equal(before, sandbox.Dump());
    }

    [RequiresFact(TestRequirement.UserRegistry)]
    public void An_update_repairs_damaged_and_outdated_entries()
    {
        using var sandbox = new RegistrySandbox();
        RegistryPlanRunner.Run(sandbox.Root, FileAssociationPlan.Register(TestApp).Operations);
        var good = sandbox.Dump();

        sandbox.Set(@"Software\Classes\PdfViewerTest.Document.1\shell\open\command", "", @"""D:\alt\PdfViewer.exe"" ""%1""");
        sandbox.Set(@"Software\Classes\PdfViewerTest.Document.1\DefaultIcon", "", $"\"{Exe}\",0", RegistryValueKind.ExpandString);
        sandbox.Root.DeleteSubKeyTree(@"Software\PDF-Viewer Test");

        var result = RegistryPlanRunner.Run(sandbox.Root, FileAssociationPlan.Register(TestApp).Operations);

        Assert.Equal(6, result.Changed); // command, icon, three capabilities, the extension
        Assert.Equal(good, sandbox.Dump());
    }

    [RequiresFact(TestRequirement.UserRegistry)]
    public void A_failed_step_does_not_stop_the_others_and_is_logged_without_content()
    {
        using var log = new LogCapture(LogPolicy.Release);
        using var sandbox = new RegistrySandbox();
        RegistryPlanRunner.Run(sandbox.Root, FileAssociationPlan.Register(TestApp).Operations);
        var plan = FileAssociationPlan.Register(TestApp with { ExecutablePath = @"C:\Neu\current\PdfViewer.exe" });
        var notified = 0;

        using (var readOnly = Registry.CurrentUser.OpenSubKey(sandbox.Path, writable: false)!)
        {
            InstallHooks.Apply(plan, readOnly, () => notified++); // access denied for every step
        }

        Assert.Equal(1, notified);
        var text = log.Text();
        Assert.Equal(plan.Operations.Count, text.Split('\n').Count(l => l.Contains("setup: file association, step", StringComparison.Ordinal)));
        Assert.Contains("(SetRegistryValue) failed: UnauthorizedAccessException", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Jürgen", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Neu", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Software", text, StringComparison.Ordinal);
    }

    [RequiresFact(TestRequirement.UserRegistry)]
    public void The_steps_after_a_failed_one_still_run()
    {
        using var sandbox = new RegistrySandbox();
        var tooLong = new SetRegistryValue(@"Software\" + new string('x', 300), "", "a"); // key names end at 255 characters
        var operations = FileAssociationPlan.Register(TestApp).Operations.Prepend(tooLong).ToList();

        var result = RegistryPlanRunner.Run(sandbox.Root, operations);

        var failure = Assert.Single(result.Failures);
        Assert.Equal(1, failure.Step);
        Assert.Equal(operations.Count - 1, result.Changed);
        Assert.NotNull(sandbox.Get(Registered, "PDF-Viewer Test"));
    }

    [Fact]
    public void A_hook_never_throws_and_does_nothing_without_an_installation()
    {
        using var log = new LogCapture(LogPolicy.Release);
        var ran = false;

        InstallHooks.RunInstalled(() => ran = true); // Velopack was never started in this process

        Assert.False(ran);
        Assert.DoesNotContain(":\\", log.Text(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_refused_plan_changes_nothing_and_is_logged_by_its_reason()
    {
        using var log = new LogCapture(LogPolicy.Release);
        var notified = false;

        InstallHooks.Apply(FileAssociationPlan.Register(TestApp with { ExecutablePath = "x.exe" }), Registry.CurrentUser, () => notified = true);

        Assert.False(notified);
        Assert.Contains("setup: file association refused: ExecutablePath", log.Text(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"C:\Ordner mit Leerzeichen\Bericht 2026.pdf")]
    [InlineData(@"C:\Übergröße\Ä ö ü ß & (x), 'y' 100%.pdf")]
    [InlineData(@"\\server\freigabe\Ordner A\Prüfung.pdf")]
    public async Task A_double_click_reaches_the_running_instance(string file)
    {
        // What Windows does with the command, how the new process splits it, what StartArguments makes of it, and the pipe.
        var commandLine = FileAssociationPlan.OpenCommand(Exe).Replace("%1", file, StringComparison.Ordinal);
        var arguments = Split(commandLine);
        Assert.Equal(new[] { Exe, file }, arguments);
        var files = StartArguments.Files(arguments.Skip(1).ToList());

        InstanceChannel.PipeNameForTest = "PdfViewer.Test." + Guid.NewGuid().ToString("N");
        try
        {
            var received = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
            InstanceChannel.StartServer(f => received.TrySetResult(f));
            var sent = false;
            for (var i = 0; i < 50 && !sent; i++) // the server starts listening on a worker
            {
                sent = InstanceChannel.TrySend(files);
            }

            Assert.True(sent);
            Assert.Equal(new[] { file }, await received.Task.WaitAsync(TimeSpan.FromSeconds(30)));
        }
        finally
        {
            InstanceChannel.StopServer();
            InstanceChannel.PipeNameForTest = null;
        }
    }

    [Theory]
    [InlineData(Exe)]
    [InlineData(@"C:\a, b\current\PdfViewer.exe")]
    public void Windows_reads_the_icon_location_back(string exe)
    {
        var value = FileAssociationPlan.Register(TestApp with { ExecutablePath = exe, IconPath = exe }).Operations
            .OfType<SetRegistryValue>().Single(o => o.Key.EndsWith("DefaultIcon", StringComparison.Ordinal)).Data;

        var buffer = (value + "\0").PadRight(1024, '\0').ToCharArray();
        var index = PathParseIconLocationW(buffer);

        Assert.Equal(0, index);
        Assert.Equal(exe, new string(buffer, 0, Array.IndexOf(buffer, '\0')));
    }

    [Fact]
    public void The_program_carries_its_icon_at_index_0()
    {
        Assert.True(ExtractIconExW(Path.Combine(AppContext.BaseDirectory, "PdfViewer.exe"), -1, 0, 0, 0) >= 1);
    }

    /// <summary>Entries of Windows and other programs in the keys the app shares with them.</summary>
    private static void FillWithOthers(RegistrySandbox sandbox)
    {
        sandbox.Set(@"Software\Classes\.pdf", "", "Other.Pdf");
        sandbox.Set(@"Software\Classes\.pdf", "PerceivedType", "document");
        sandbox.Set(@"Software\Classes\.pdf\ShellNew", "NullFile", "");
        sandbox.Set(OpenWith, "Other.Pdf", Array.Empty<byte>(), RegistryValueKind.None); // how many programs enter themselves
        sandbox.Set(@"Software\Classes\Other.Pdf\shell\open\command", "", @"%ProgramFiles%\other.exe ""%1""", RegistryValueKind.ExpandString);
        sandbox.Set(@"Software\Classes\PdfViewerTest.Document.10", "", "similar name");
        sandbox.Set(@"Software\PDF-Viewer Test", "Foreign", 1, RegistryValueKind.DWord);
        sandbox.Set(Registered, "Other", @"Software\Other\Capabilities");
        sandbox.Set(@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.pdf\UserChoice", "ProgId", "PdfViewerTest.Document.1");
    }

    private static string[] Split(string commandLine)
    {
        var pointer = CommandLineToArgvW(commandLine, out var count);
        if (pointer == 0)
        {
            throw new Win32Exception();
        }

        try
        {
            return Enumerable.Range(0, count).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(pointer, i * nint.Size))!).ToArray();
        }
        finally
        {
            Marshal.FreeHGlobal(pointer); // LocalFree
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CommandLineToArgvW(string commandLine, out int count);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int PathParseIconLocationW([In, Out] char[] iconFile);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconExW(string file, int index, nint large, nint small, uint count);
}
