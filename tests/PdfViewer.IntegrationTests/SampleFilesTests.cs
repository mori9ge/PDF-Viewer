using System.Diagnostics;
using System.IO;
using System.Text;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decision 126: the repository ships no PDF under samples/ (no third-party material, everything is written by
/// <c>samples/New-SamplePdfs.ps1</c>), and the script writes the scan sample that replaces the former real scan.
/// </summary>
public class SampleFilesTests
{
    /// <summary>PDFs under samples/ that may be checked in on purpose. Empty: every sample is generated.</summary>
    private static readonly string[] AllowedCheckedInPdfs = Array.Empty<string>();

    [RequiresFact(TestRequirement.GitWorkingCopy)]
    public void No_pdf_under_samples_is_checked_in()
    {
        var listed = Git("ls-files", "-z", "--", "samples");
        Assert.NotNull(listed);
        var pdfs = listed.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Where(f => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            .Where(f => !AllowedCheckedInPdfs.Contains(f, StringComparer.OrdinalIgnoreCase))
            .ToList();
        Assert.True(pdfs.Count == 0, "checked-in PDFs under samples/ (generate them with New-SamplePdfs.ps1 instead): " + string.Join(", ", pdfs));
    }

    [RequiresTheory(TestRequirement.GitWorkingCopy)]
    [InlineData(SampleScript.WatermarkScan)]
    [InlineData(SampleScript.RegistrationForm)]
    public void Generated_samples_are_ignored_by_git(string name)
    {
        // check-ignore exits with 0 if the path is ignored, 1 if not.
        Assert.True(Git("check-ignore", "--no-index", "-q", "samples/" + name) is not null, $"samples/{name} is not covered by .gitignore");
    }

    [Fact]
    public void Script_writes_the_watermark_scan_and_its_text_can_be_read()
    {
        var path = SampleScript.Get(SampleScript.WatermarkScan);

        using var doc = PdfiumDocument.Open(path);
        Assert.Equal(1, doc.PageCount);
        Assert.Equal(270, doc.GetPageRotation(0));
        var text = doc.GetPageText(0, CancellationToken.None);
        Assert.True(text.IsScanWithTextLayer);
        Assert.Contains("Fahrradtechnik / Teil 2 / Bremsen", text.Text, StringComparison.Ordinal);
        Assert.Contains("Eine Felgenbremse arbeitet nur dann sicher", text.Text, StringComparison.Ordinal);
        // "$ 12" of the layer is corrected to a section sign when it is read (decision 159).
        Assert.All(text.Text, c => Assert.True(c < 128 || c == (char)0xA7, $"non-ASCII character U+{(int)c:X4} in the text layer"));

        // Neutral metadata: a title and the script as producer, no author.
        var raw = Encoding.Latin1.GetString(File.ReadAllBytes(path));
        Assert.Contains("/Producer (samples/New-SamplePdfs.ps1)", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("/Author", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("/Creator", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("xmpmeta", raw, StringComparison.Ordinal);
    }

    [Fact]
    public void Sample_script_is_plain_ascii()
    {
        var bytes = File.ReadAllBytes(SampleScript.ScriptPath);
        var start = bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }) ? 3 : 0;
        var line = 1;
        for (var i = start; i < bytes.Length; i++)
        {
            Assert.True(bytes[i] < 128, $"non-ASCII byte 0x{bytes[i]:X2} in New-SamplePdfs.ps1, line {line}");
            if (bytes[i] == '\n')
            {
                line++;
            }
        }
    }

    /// <summary>Standard output of a Git command in the repository; null if Git is missing or the command fails.</summary>
    private static string? Git(params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = SampleScript.RepositoryRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEndAsync();
            process.StandardError.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0 ? output.Result : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null; // git not installed
        }
    }
}
