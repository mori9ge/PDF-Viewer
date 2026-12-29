using PdfViewer.Core.Archive;
using PdfViewer.Core.Security;

namespace PdfViewer.Tests;

/// <summary>Decision 191: what a conversion to PDF/A means for the user.</summary>
public sealed class ArchivePolicyTests
{
    private static ArchiveFinding[] Of(params ArchiveIssue[] issues) => issues.Select(i => new ArchiveFinding(i, 1)).ToArray();

    [Theory]
    [InlineData(ArchiveVerdict.Faithful)]
    [InlineData(ArchiveVerdict.Faithful, ArchiveIssue.FontsEmbedded, ArchiveIssue.CmykDefined)]
    [InlineData(ArchiveVerdict.WithLosses, ArchiveIssue.FontsEmbedded, ArchiveIssue.Attachments)]
    [InlineData(ArchiveVerdict.WithLosses, ArchiveIssue.AnnotationsPrinted)]
    [InlineData(ArchiveVerdict.WithLosses, ArchiveIssue.Rearranged)]
    [InlineData(ArchiveVerdict.OnlyAsPictures, ArchiveIssue.Attachments, ArchiveIssue.FontNotEmbedded)]
    [InlineData(ArchiveVerdict.OnlyAsPictures, ArchiveIssue.Structure)]
    [InlineData(ArchiveVerdict.OnlyAsPictures, ArchiveIssue.Marking)]
    [InlineData(ArchiveVerdict.Impossible, ArchiveIssue.XfaForm, ArchiveIssue.FontNotEmbedded)]
    [InlineData(ArchiveVerdict.Impossible, ArchiveIssue.TooLarge)]
    public void The_worst_finding_decides(ArchiveVerdict expected, params ArchiveIssue[] issues) => Assert.Equal(expected, ArchivePolicy.Decide(Of(issues)));

    [Fact]
    public void Every_issue_has_a_sentence_of_its_own()
    {
        var sentences = Enum.GetValues<ArchiveIssue>().Select(i => ArchivePolicy.Describe(new ArchiveFinding(i, 1))).ToList();
        Assert.All(sentences, s => Assert.EndsWith(".", s, StringComparison.Ordinal));
        Assert.Equal(sentences.Count, sentences.Distinct().Count());
    }

    [Fact]
    public void Sentences_count_and_name()
    {
        Assert.Equal("3 angehängte Dateien werden entfernt.", ArchivePolicy.Describe(new ArchiveFinding(ArchiveIssue.Attachments, 3)));
        Assert.Equal("Eine angehängte Datei wird entfernt.", ArchivePolicy.Describe(new ArchiveFinding(ArchiveIssue.Attachments, 1)));
        Assert.Equal("Die Schrift Arial wird eingebettet.", ArchivePolicy.Describe(new ArchiveFinding(ArchiveIssue.FontsEmbedded, 1, "Arial")));
        Assert.Equal("Die Schriften Arial, Symbol sind nicht eingebettet, und auf diesem Rechner gibt es keine passenden.", ArchivePolicy.Describe(new ArchiveFinding(ArchiveIssue.FontNotEmbedded, 2, "Arial, Symbol")));
    }

    [Fact]
    public void Findings_are_grouped_and_names_kept_short()
    {
        var findings = new ArchiveFindings();
        foreach (var i in Enumerable.Range(0, 100))
        {
            findings.Add(ArchiveIssue.FontNotEmbedded, $"Schrift {i % 60}");
        }

        findings.Add(ArchiveIssue.Attachments, count: 4);
        var list = findings.ToList();
        Assert.Equal(new[] { (ArchiveIssue.Attachments, 4), (ArchiveIssue.FontNotEmbedded, 100) }, list.Select(f => (f.Issue, f.Count)));
        Assert.Equal(ArchivePolicy.MaxDetail, list[1].Detail.Length);
        Assert.True(findings.IsBlocked);
        Assert.Equal(ArchiveIssue.Attachments, Assert.Single(ArchivePolicy.Of(list, ArchiveEffect.Removed)).Issue);
    }

    /// <summary>PDF/A allows no encryption: always a question, never without owner rights.</summary>
    [Fact]
    public void A_protected_document_needs_owner_rights_and_a_question()
    {
        var owner = new ProtectionState(true, true, true);
        var user = new ProtectionState(true, false, true);
        foreach (var requested in Enum.GetValues<OutputProtection>())
        {
            Assert.Equal(ProtectionVerdict.NotProtected, ProtectionPolicy.Decide(ProtectionState.None, ProtectionOperation.Archive, requested));
            Assert.Equal(ProtectionVerdict.AskUnprotected, ProtectionPolicy.Decide(owner, ProtectionOperation.Archive, requested));
            Assert.Equal(ProtectionVerdict.Blocked, ProtectionPolicy.Decide(user, ProtectionOperation.Archive, requested));
        }

        Assert.True(ProtectionPolicy.CanUnlockWithOwnerPassword(user, ProtectionOperation.Archive, OutputProtection.Unprotected));
        Assert.False(ProtectionPolicy.OffersChoice(owner, ProtectionOperation.Archive));
        Assert.NotEmpty(ProtectionPolicy.BlockedReason(user, ProtectionOperation.Archive, OutputProtection.Unprotected));
    }
}
