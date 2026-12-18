using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using Microsoft.Win32;
using PdfViewer.App;
using PdfViewer.App.Setup;
using PdfViewer.Core.Setup;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decisions 143, 144: Velopack starts first in the process, before the single-instance pipe, the log, the settings and
/// any window; a start without installation (this test output, the debug build, the ZIP) does not call Velopack at all;
/// Velopack stays out of Core and Pdfium.
/// </summary>
public sealed class VelopackStartTests
{
    private static Assembly AppAssembly => typeof(App.App).Assembly;

    private static string VelopackFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "velopack");

    [Fact]
    public void Program_Main_is_the_only_entry_point()
    {
        var main = typeof(Program).GetMethod(nameof(Program.Main), BindingFlags.Public | BindingFlags.Static)!;
        Assert.Equal(main, AppAssembly.EntryPoint);
        Assert.NotNull(main.GetCustomAttribute<STAThreadAttribute>());

        // App.xaml is a page now: WPF generated no Main of its own.
        Assert.Null(typeof(App.App).GetMethod("Main", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static));
    }

    [Fact]
    public void Main_runs_Velopack_first_and_only_then_creates_the_application()
    {
        var calls = CalledMethods(typeof(Program).GetMethod(nameof(Program.Main))!)
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}")
            .ToList();

        // The layout decides first; VelopackApp.Run() is called in the entry point itself (what vpk pack checks), before
        // the application exists. Pipe, log, settings and windows come later, in App.OnStartup.
        Assert.Equal("AppInstallation.ShouldStartVelopack", calls[0]);
        var run = calls.IndexOf("VelopackApp.Run");
        var app = calls.IndexOf("App..ctor");
        Assert.True(run > 0 && app > run, string.Join(", ", calls));
        Assert.Equal("AppInstallation.ReadFromVelopack", calls[run + 1]);
        Assert.Equal(new[] { "App..ctor", "App.InitializeComponent", "Application.Run" }, calls.Skip(app));
        Assert.Contains("VelopackApp.SetAutoApplyOnStartup", calls);
        Assert.DoesNotContain(calls, c => c.StartsWith("InstanceChannel.", StringComparison.Ordinal) || c.StartsWith("AppLog.", StringComparison.Ordinal));
    }

    [Fact]
    public void A_start_without_installation_leaves_Velopack_alone()
    {
        Assert.False(File.Exists(InstallLayout.UpdateExePath(AppContext.BaseDirectory)), "the test output must not look installed");
        var existed = Directory.Exists(VelopackFolder);

        Assert.False(AppInstallation.ShouldStartVelopack(Array.Empty<string>()));
        Assert.False(AppInstallation.ShouldStartVelopack(new[] { Path.Combine(AppContext.BaseDirectory, "datei.pdf") }));

        Assert.False(AppInstallation.VelopackCalled);
        Assert.False(AppInstallation.Current.IsInstalled);
        Assert.Null(AppInstallation.Current.InstalledVersion);
        Assert.Null(AppInstallation.Current.Channel);
        if (!existed)
        {
            Assert.False(Directory.Exists(VelopackFolder), "Velopack wrote its log although the program is not installed");
        }
    }

    [Theory]
    [InlineData("--veloapp-install")]
    [InlineData("--veloapp-updated")]
    [InlineData("--veloapp-uninstall")]
    public void A_hook_process_ends_before_the_app_starts_and_registers_nothing_without_installation(string hook)
    {
        // Velopack starts the program like this after the setup. If anything before Velopack ran (window, pipe), the
        // process would keep running: a normal start with an option opens an empty window (decision 122).
        var exe = Path.Combine(AppContext.BaseDirectory, "PdfViewer.exe");
        Assert.True(File.Exists(exe), exe);
        var hadFolder = Directory.Exists(VelopackFolder);
        var log = Path.Combine(VelopackFolder, "velopack.log");
        var hadLog = File.Exists(log);
        var entries = RealAssociationEntries();

        var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(hook);
        start.ArgumentList.Add("1.0.0");
        start.Environment["PDFVIEWER_MULTI_INSTANCE"] = "1"; // should it get that far: never talk to a running PdfViewer
        try
        {
            using var process = Process.Start(start)!;
            var ended = process.WaitForExit(TimeSpan.FromMinutes(2));
            if (!ended)
            {
                process.Kill(entireProcessTree: true);
            }

            Assert.True(ended, "the hook process kept running: something started before Velopack");
            Assert.Equal(0, process.ExitCode);

            // It was Velopack that ended it (its log names the hook).
            Assert.Contains("Found fast exit hook: " + hook, File.ReadAllText(log), StringComparison.Ordinal);

            // The test output is no installation: the hooks neither enter it nor remove the entries of a real one (decision 149).
            Assert.Equal(entries, RealAssociationEntries());
        }
        finally
        {
            // Velopack logs every hook (here without installation: velopack.log); remove only what this test created.
            if (!hadLog)
            {
                TryDelete(() => File.Delete(log));
            }

            if (!hadFolder)
            {
                TryDelete(() => Directory.Delete(VelopackFolder));
            }
        }
    }

    [Fact]
    public void Core_and_Pdfium_reference_no_Velopack_WPF_or_PDFium_beyond_their_rules()
    {
        var core = typeof(InstallLayout).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToList();
        Assert.DoesNotContain("Velopack", core);
        Assert.DoesNotContain("Microsoft.Win32.Registry", core); // Core only plans registry entries (decision 148)
        Assert.DoesNotContain(core, n => n is "PresentationFramework" or "PresentationCore" or "WindowsBase" or "PDFiumCore");

        var pdfium = typeof(Pdfium.PdfiumDocument).Assembly.GetReferencedAssemblies().Select(a => a.Name);
        Assert.DoesNotContain("Velopack", pdfium);

        // In the app only the Setup folder and the entry point (with its hook lambdas) use Velopack.
        var users = AppAssembly.GetTypes()
            .Where(t => t.Namespace != "PdfViewer.App.Setup" && t != typeof(Program) && t.DeclaringType != typeof(Program))
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(m => m.GetMethodBody() is not null && CalledMethods(m).Any(c => c.DeclaringType?.Assembly.GetName().Name == "Velopack"))
            .Select(m => $"{m.DeclaringType!.FullName}.{m.Name}")
            .ToList();
        Assert.Empty(users);
    }

    /// <summary>PDF-Viewer's own entries in the real registry; only read.</summary>
    private static List<string> RealAssociationEntries()
    {
        using var progId = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + FileAssociation.PdfProgId);
        using var application = Registry.CurrentUser.OpenSubKey(@"Software\" + InstallLayout.PackageId);
        using var openWith = Registry.CurrentUser.OpenSubKey(@"Software\Classes\.pdf\OpenWithProgids");
        using var registered = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications");
        return RegistrySandbox.Dump(progId)
            .Concat(RegistrySandbox.Dump(application))
            .Append($"open with: {openWith?.GetValue(FileAssociation.PdfProgId) is not null}")
            .Append($"registered: {registered?.GetValue(InstallLayout.PackageId)}")
            .ToList();
    }

#pragma warning disable CA1031 // cleanup of a log file another process may hold
    private static void TryDelete(Action delete)
    {
        try
        {
            delete();
        }
        catch (Exception)
        {
        }
    }
#pragma warning restore CA1031

    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    /// <summary>The methods a method calls or constructs, in IL order (a small IL reader: call, callvirt, newobj).</summary>
    private static List<MethodBase> CalledMethods(MethodBase method)
    {
        var il = method.GetMethodBody()!.GetILAsByteArray()!;
        var result = new List<MethodBase>();
        var i = 0;
        while (i < il.Length)
        {
            short value = il[i++];
            if (value == 0xFE)
            {
                value = (short)(0xFE00 | il[i++]);
            }

            var op = OpCodesByValue[value];
            if (op == OpCodes.Call || op == OpCodes.Callvirt || op == OpCodes.Newobj)
            {
                var token = BitConverter.ToInt32(il, i);
                if (method.Module.ResolveMethod(token, method.DeclaringType?.GetGenericArguments(), method.IsGenericMethod ? method.GetGenericArguments() : null) is { } target)
                {
                    result.Add(target);
                }
            }

            i += op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, i)),
                _ => 4,
            };
        }

        return result;
    }
}
