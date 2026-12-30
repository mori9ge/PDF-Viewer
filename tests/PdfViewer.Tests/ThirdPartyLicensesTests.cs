using System.Text;
using PdfViewer.Core.About;

namespace PdfViewer.Tests;

/// <summary>Decision 106: the list of shipped license texts, the required notices and how the texts are read.</summary>
public sealed class ThirdPartyLicensesTests
{
    [Fact]
    public void Every_file_is_listed_once_below_the_folder()
    {
        var paths = ThirdPartyLicenses.Files.Select(f => f.Path).ToList();
        Assert.Equal(paths.Count, paths.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(ThirdPartyLicenses.Files, f =>
        {
            Assert.False(string.IsNullOrWhiteSpace(f.Component));
            Assert.False(string.IsNullOrWhiteSpace(f.Version));
            Assert.False(string.IsNullOrWhiteSpace(f.License));
            Assert.False(string.IsNullOrWhiteSpace(f.Group));
            Assert.DoesNotContain('\\', f.Path);
            Assert.False(f.Path.StartsWith('/'));
            Assert.DoesNotContain("..", f.Path, StringComparison.Ordinal);
            Assert.NotEqual(ThirdPartyLicenses.IndexFile, f.Path);
        });
    }

    [Fact]
    public void All_required_components_have_a_text()
    {
        var components = string.Join("\n", ThirdPartyLicenses.Files.Select(f => f.Component));
        foreach (var name in new[] { "PDFium", "FreeType", "libjpeg-turbo", "zlib", "Brotli", "Highway", "libyuv", "Little-CMS", "OpenJPEG", "Abseil", "PDFiumCore", "pdfium-binaries", "CppSharp", "C#/WinRT", ".NET", "Velopack", "Rust", "WebView2", "vbAccelerator", "Reactive Extensions", "Windows SDK" })
        {
            Assert.Contains(name, components, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Groups_are_contiguous()
    {
        var groups = new List<string>();
        foreach (var file in ThirdPartyLicenses.Files)
        {
            if (groups.Count == 0 || groups[^1] != file.Group)
            {
                Assert.DoesNotContain(file.Group, groups);
                groups.Add(file.Group);
            }
        }

        Assert.Equal(4, groups.Count);
    }

    [Fact]
    public void Required_notices_are_the_wording_of_the_licenses()
    {
        Assert.Equal(new[] { ThirdPartyLicenses.FreeTypeNotice, ThirdPartyLicenses.IjgNotice, ThirdPartyLicenses.VbAcceleratorNotice, ThirdPartyLicenses.WindowsSdkNotice }, ThirdPartyLicenses.RequiredNotices);
        Assert.Equal("Portions of this software are copyright © 2026 The FreeType Project (www.freetype.org). All rights reserved.", ThirdPartyLicenses.FreeTypeNotice);
        Assert.Equal("This software is based in part on the work of the Independent JPEG Group.", ThirdPartyLicenses.IjgNotice);
        Assert.Equal("This product includes software developed by vbAccelerator (http://vbaccelerator.com/).", ThirdPartyLicenses.VbAcceleratorNotice);
    }

    [Fact]
    public void Only_the_windows_sdk_license_is_rich_text()
    {
        var rich = Assert.Single(ThirdPartyLicenses.Files, ThirdPartyLicenses.IsRichText);
        Assert.Equal("windows-sdk/sdk_license.rtf", rich.Path);
    }

    [Fact]
    public void Decode_reads_utf8_with_and_without_bom()
    {
        var text = "Copyright © 2016–2025 Unicode, Inc.\r\nzweite Zeile\n";
        Assert.Equal(text, ThirdPartyLicenses.Decode(Encoding.UTF8.GetBytes(text)));
        Assert.Equal(text, ThirdPartyLicenses.Decode([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text)]));
        Assert.Equal("plain ASCII", ThirdPartyLicenses.Decode("plain ASCII"u8));
        Assert.Equal(string.Empty, ThirdPartyLicenses.Decode([]));
    }

    [Fact]
    public void Decode_falls_back_to_latin1_for_invalid_utf8()
    {
        // The FreeType License: "copyright © <year>" with © as the single byte 0xA9.
        byte[] bytes = [.. "copyright "u8, 0xA9, .. " <year>"u8];
        Assert.Equal("copyright © <year>", ThirdPartyLicenses.Decode(bytes));
    }
}
