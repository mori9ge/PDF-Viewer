using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.Json;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Phase R4/R5 (decision 122): diagnostic and test code (UI test, selftest, search benchmark, OleDropSimulator, input and
/// drop diagnostics, the start switches) is compiled only into builds with diagnostics (Debug). Checked three ways: the
/// assemblies of this test run by reflection and by their string constants (in Debug the code must be there, which
/// shows that the checks find it; under <c>dotnet test -c Release</c> it must be missing), and the Release configuration
/// of the App project by an MSBuild evaluation in every run.
/// </summary>
public sealed class ReleaseBuildTests
{
    private static readonly string[] Switches = { "--uitest", "--selftest", "--searchbench" };

    private static readonly string[] DiagnosticTypes =
        { "UiTest", "SelfTest", "SearchBench", "OleDropSimulator", "InputDiagnostics", "DropDiagnostics", "DiagnosticModes" };

    private static Assembly AppAssembly => typeof(App.App).Assembly;

    [Fact]
    public void Diagnostic_types_exist_only_in_builds_with_diagnostics()
    {
        var types = AppAssembly.GetTypes()
            .Where(t => t.Namespace?.StartsWith("PdfViewer.App.Diagnostics", StringComparison.Ordinal) == true)
            .Select(t => t.Name)
            .ToHashSet(StringComparer.Ordinal);

#if PDFVIEWER_DIAGNOSTICS
        Assert.All(DiagnosticTypes, name => Assert.Contains(name, types));
#else
        Assert.Empty(types);
#endif
    }

    [Fact]
    public void Start_switches_are_in_the_binaries_only_with_diagnostics()
    {
        var app = UserStrings(AppAssembly.Location);
        var others = UserStrings(typeof(Core.Sessions.StartArguments).Assembly.Location)
            .Concat(UserStrings(typeof(Pdfium.PdfiumDocument).Assembly.Location))
            .ToList();

        Assert.DoesNotContain(others, s => Switches.Any(sw => s.Contains(sw, StringComparison.Ordinal)));
#if PDFVIEWER_DIAGNOSTICS
        Assert.All(Switches, sw => Assert.Contains(sw, app));
#else
        Assert.DoesNotContain(app, s => Switches.Any(sw => s.Contains(sw, StringComparison.Ordinal)));
        Assert.DoesNotContain(app, s => s.Contains("uitest", StringComparison.OrdinalIgnoreCase));
#endif
    }

    [Fact]
    public void Release_configuration_compiles_no_diagnostic_code()
    {
        var release = Evaluate("Release");
        Assert.Equal("false", release.Diagnostics);
        Assert.DoesNotContain("PDFVIEWER_DIAGNOSTICS", release.Constants, StringComparison.Ordinal);
        Assert.DoesNotContain(release.Compile, f => f.StartsWith(@"Diagnostics\", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(release.Compile, f => f.Equals("App.xaml.cs", StringComparison.OrdinalIgnoreCase)); // the query sees the sources

        // The same query on Debug finds the folder: the check above is not vacuous.
        var debug = Evaluate("Debug");
        Assert.Equal("true", debug.Diagnostics);
        Assert.Contains("PDFVIEWER_DIAGNOSTICS", debug.Constants, StringComparison.Ordinal);
        Assert.Contains(debug.Compile, f => f.Equals(@"Diagnostics\UiTest.cs", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(debug.Compile, f => f.Equals(@"Diagnostics\OleDropSimulator.cs", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>All string literals (#US heap) of an assembly file.</summary>
    private static List<string> UserStrings(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        var reader = pe.GetMetadataReader();
        var strings = new List<string>();
        var handle = MetadataTokens.UserStringHandle(1);
        while (!handle.IsNil)
        {
            strings.Add(reader.GetUserString(handle));
            handle = reader.GetNextHandle(handle);
        }

        return strings;
    }

    /// <summary>Evaluates the App project in a configuration (no build): the diagnostics switch, constants and compiled files.</summary>
    private static (string Diagnostics, string Constants, List<string> Compile) Evaluate(string configuration)
    {
        var project = Path.Combine(RepositoryRoot(), "src", "PdfViewer.App", "PdfViewer.App.csproj");
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in new[] { "msbuild", project, "-nologo", $"-p:Configuration={configuration}", "-getProperty:PdfViewerDiagnostics", "-getProperty:DefineConstants", "-getItem:Compile" })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var stderr = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        Assert.True(process.WaitForExit(TimeSpan.FromMinutes(2)), "msbuild evaluation did not finish");
        Assert.True(process.ExitCode == 0, $"msbuild failed ({process.ExitCode}): {output} {stderr.Result}");

        var root = JsonElement.Parse(output);
        var properties = root.GetProperty("Properties");
        var compile = root.GetProperty("Items").GetProperty("Compile").EnumerateArray()
            .Select(i => i.GetProperty("Identity").GetString() ?? string.Empty)
            .ToList();
        return (properties.GetProperty("PdfViewerDiagnostics").GetString() ?? string.Empty,
            properties.GetProperty("DefineConstants").GetString() ?? string.Empty,
            compile);
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "PdfViewer.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("PdfViewer.sln not found above the test output");
    }
}
