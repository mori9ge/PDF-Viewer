namespace PdfViewer.IntegrationTests;

/// <summary>Decision 138: when a test is skipped and with which reason (pure logic, no printer, no OCR, no window).</summary>
public class TestRequirementsTests
{
    public static TheoryData<TestRequirement, string> Reasons => new()
    {
        { TestRequirement.PdfPrinter, "Microsoft Print to PDF" },
        { TestRequirement.OcrLanguage, "OCR-Sprache" },
        { TestRequirement.GermanOcr, "nicht Deutsch" },
        { TestRequirement.InteractiveDesktop, "interaktive Sitzung" },
        { TestRequirement.GitWorkingCopy, "Git" },
        { TestRequirement.SymbolicLinks, "symbolische Links" },
        { TestRequirement.UserRegistry, "HKCU" },
        { TestRequirement.Sandbox, "abgeschotteten Leseprozess" },
    };

    [Theory]
    [MemberData(nameof(Reasons))]
    public void A_missing_requirement_skips_with_a_readable_reason(TestRequirement requirement, string expected)
    {
        Assert.Contains(expected, TestRequirements.SkipReason(requirement, available: false, onGitHubRunner: false), StringComparison.Ordinal);
        Assert.EndsWith("(GitHub-Runner)", TestRequirements.SkipReason(requirement, available: false, onGitHubRunner: true), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Reasons))]
    public void An_available_requirement_never_skips(TestRequirement requirement, string expected)
    {
        Assert.NotEmpty(expected);
        Assert.Null(TestRequirements.SkipReason(requirement, available: true, onGitHubRunner: false));
        Assert.Null(TestRequirements.SkipReason(requirement, available: true, onGitHubRunner: true));
    }

    [Fact]
    public void Every_requirement_has_a_reason() =>
        Assert.Equal(Enum.GetValues<TestRequirement>(), Reasons.Select(r => (TestRequirement)r[0]).Order());

    [Fact]
    public void The_first_missing_requirement_is_named_and_later_ones_are_not_asked()
    {
        var asked = new List<TestRequirement>();
        var reason = TestRequirements.SkipReason(
            new[] { TestRequirement.GitWorkingCopy, TestRequirement.OcrLanguage, TestRequirement.PdfPrinter },
            r =>
            {
                asked.Add(r);
                return r == TestRequirement.GitWorkingCopy;
            },
            onGitHubRunner: false);

        Assert.Contains("OCR-Sprache", reason, StringComparison.Ordinal);
        Assert.Equal(new[] { TestRequirement.GitWorkingCopy, TestRequirement.OcrLanguage }, asked);
        Assert.Null(TestRequirements.SkipReason(Array.Empty<TestRequirement>(), _ => false, onGitHubRunner: false));
    }

    [Fact]
    public void A_missing_sample_names_the_file_and_the_script()
    {
        Assert.Null(TestRequirements.SampleSkipReason("form.pdf", exists: true, onGitHubRunner: true));
        var reason = TestRequirements.SampleSkipReason("form.pdf", exists: false, onGitHubRunner: false);
        Assert.Contains("samples/form.pdf", reason, StringComparison.Ordinal);
        Assert.Contains("New-SamplePdfs.ps1", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_test_on_request_runs_only_with_its_variable()
    {
        Assert.Null(TestRequirements.OnRequestSkipReason("X", "1", "Zweck"));
        Assert.Equal("Nur auf Anforderung: Zweck (Umgebungsvariable X)", TestRequirements.OnRequestSkipReason("X", null, "Zweck"));
        Assert.NotNull(TestRequirements.OnRequestSkipReason("X", string.Empty, "Zweck"));
        Assert.Null(TestRequirements.OnRequestSkipReason("X", "1", "Zweck", expected: "1"));
        Assert.Equal("Nur auf Anforderung: Zweck (Umgebungsvariable X=1)", TestRequirements.OnRequestSkipReason("X", "0", "Zweck", expected: "1"));
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("True", true)]
    [InlineData("false", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void The_github_variable_is_read_like_github_sets_it(string? value, bool expected) =>
        Assert.Equal(expected, TestRequirements.IsGitHubRunner(value));
}
