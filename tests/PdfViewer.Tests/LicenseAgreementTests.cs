using System.Security.Cryptography;
using System.Text;
using PdfViewer.Core.About;

namespace PdfViewer.Tests;

/// <summary>Decision 156: the license terms every user agrees to at the first start.</summary>
public sealed class LicenseAgreementTests
{
    /// <summary>
    /// SHA-256 of the terms of version <see cref="LicenseAgreement.CurrentVersion"/> (paragraphs joined with "\n").
    /// A change of the text must raise the version, so that users who agreed to the old text are asked again; then
    /// update this value.
    /// </summary>
    private const string TermsHashOfCurrentVersion = "6d5d66f9b05af83306b1ce95e13485270fdf7a43a1d8f406aa3e8c569f4033d6";

    [Fact]
    public void Only_the_current_or_a_newer_version_counts_as_accepted()
    {
        Assert.False(LicenseAgreement.IsAccepted(0));
        Assert.False(LicenseAgreement.IsAccepted(-1));
        Assert.False(LicenseAgreement.IsAccepted(LicenseAgreement.CurrentVersion - 1));
        Assert.True(LicenseAgreement.IsAccepted(LicenseAgreement.CurrentVersion));
        Assert.True(LicenseAgreement.IsAccepted(LicenseAgreement.CurrentVersion + 1)); // written by a newer build
        Assert.True(LicenseAgreement.CurrentVersion >= 1);
    }

    [Fact]
    public void Changing_the_terms_raises_the_version()
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", LicenseAgreement.Paragraphs))));
        Assert.True(hash == TermsHashOfCurrentVersion,
            $"The terms changed: raise LicenseAgreement.CurrentVersion (now {LicenseAgreement.CurrentVersion}) and set the hash to {hash}.");
    }

    [Fact]
    public void Terms_cover_the_requirements_of_the_windows_sdk_license()
    {
        // Section 2.a(ii)/(iii) and the scope of license of the Windows SDK terms (licenses/windows-sdk/sdk_license.rtf).
        var text = LicenseAgreement.Text;
        foreach (var part in new[]
        {
            "Microsoft.Windows.SDK.NET.dll",
            "MIT-Lizenz",
            "nur als Teil von PDF-Viewer",
            "Microsoft Windows",
            "nicht verändern",
            "zurückentwickeln, dekompilieren oder disassemblieren",
            "Urheberrechts-, Marken- und Patenthinweise",
            "vermieten, verleasen oder verleihen",
            "Software-Hosting",
            "nur zusammen mit diesen Bedingungen",
            "ebenfalls zustimmen",
            "Ausfuhrbestimmungen",
            "„wie besehen“",
            "licenses/windows-sdk",
        })
        {
            Assert.Contains(part, text, StringComparison.Ordinal);
        }

        Assert.All(LicenseAgreement.Paragraphs, p => Assert.False(string.IsNullOrWhiteSpace(p)));
        Assert.Contains(LicenseAgreement.MicrosoftTermsPath, ThirdPartyLicenses.Files.Select(f => f.Path));
    }

    [Fact]
    public void Dialog_texts_name_the_consent()
    {
        Assert.Contains("zustimmen", LicenseAgreement.Introduction, StringComparison.Ordinal);
        Assert.Contains("stimme ihnen zu", LicenseAgreement.ConsentLabel, StringComparison.Ordinal);
        Assert.Contains("Zustimmen", LicenseAgreement.AcceptButton, StringComparison.Ordinal);
        Assert.Contains("beenden", LicenseAgreement.DeclineButton, StringComparison.Ordinal);

        // The accept button's text is quoted in the terms (without the access key).
        Assert.Contains("„" + LicenseAgreement.AcceptButton.Replace("_", string.Empty, StringComparison.Ordinal) + "“", LicenseAgreement.Text, StringComparison.Ordinal);
    }
}
