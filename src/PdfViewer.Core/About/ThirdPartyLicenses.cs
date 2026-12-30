using System.Text;
using System.Text.Unicode;

namespace PdfViewer.Core.About;

/// <summary>One license text in the licenses folder next to the EXE (decision 106).</summary>
/// <param name="Component">What the text covers, e.g. "FreeType".</param>
/// <param name="Version">Version or revision of that component as shipped.</param>
/// <param name="License">Short name of the license, e.g. "FreeType License (FTL)".</param>
/// <param name="Path">Path below the licenses folder with "/" as separator, e.g. "pdfium/freetype.txt".</param>
/// <param name="Group">Heading the license viewer lists it under.</param>
public sealed record LicenseFile(string Component, string Version, string License, string Path, string Group);

/// <summary>
/// The third-party license texts the program ships (decision 106): the folder <see cref="FolderName"/> of the repository
/// is copied next to the EXE on build and publish, "Über PDF-Viewer" shows the <see cref="RequiredNotices"/> and opens
/// a viewer for every file listed here. The texts are unmodified originals; their sources, versions and checksums are in
/// licenses/README.md (<see cref="IndexFile"/>), which <c>LicenseFileTests</c> compares with this list and the files.
/// </summary>
public static class ThirdPartyLicenses
{
    /// <summary>Folder of the license texts, in the repository and next to the EXE.</summary>
    public const string FolderName = "licenses";

    /// <summary>Index of the folder (sources, versions, SHA-256), not a license text itself.</summary>
    public const string IndexFile = "README.md";

    /// <summary>
    /// The credit the FreeType License asks for in the documentation, with the year of the FreeType version in
    /// pdfium.dll (2.15.0, 2026), wording of the license's "Introduction".
    /// </summary>
    public const string FreeTypeNotice = "Portions of this software are copyright © 2026 The FreeType Project (www.freetype.org). All rights reserved.";

    /// <summary>The statement the IJG License (libjpeg-turbo, condition 3) requires in the documentation.</summary>
    public const string IjgNotice = "This software is based in part on the work of the Independent JPEG Group.";

    /// <summary>
    /// The acknowledgment the vbAccelerator Software License (condition 3) requires: Velopack.dll contains its ShellLink
    /// class (decision 154).
    /// </summary>
    public const string VbAcceleratorNotice = "This product includes software developed by vbAccelerator (http://vbaccelerator.com/).";

    /// <summary>
    /// The terms for the file of the Windows SDK (license section 2.a(ii): users and distributors agree to terms that
    /// protect it as much as Microsoft's); the MIT license of the program does not cover it (decision 154).
    /// </summary>
    public const string WindowsSdkNotice = "Für die enthaltene Datei Microsoft.Windows.SDK.NET.dll gelten die Microsoft-Lizenzbedingungen des Windows SDK (Ordner licenses/windows-sdk), nicht die MIT-Lizenz. Wer PDF-Viewer benutzt oder weitergibt, stimmt ihnen zu.";

    private const string PdfiumGroup = "PDFium und enthaltene Bibliotheken";
    private const string LibrariesGroup = "Weitere Komponenten";
    private const string VelopackGroup = "Installer und Updates (Velopack)";
    private const string WindowsGroup = "Windows-SDK-Projektion (Texterkennung)";

    /// <summary>Notices that must be visible in the program (the about dialog shows them without opening a file).</summary>
    public static IReadOnlyList<string> RequiredNotices { get; } = new[] { FreeTypeNotice, IjgNotice, VbAcceleratorNotice, WindowsSdkNotice };

    /// <summary>Every license file in display order; the viewer lists them, tests check that exactly these exist.</summary>
    public static IReadOnlyList<LicenseFile> Files { get; } = new LicenseFile[]
    {
        new("PDFium", "162.0.8244.0 (chromium/8244)", "BSD-3-Clause, dazu Apache-2.0", "pdfium/pdfium.txt", PdfiumGroup),
        new("FreeType", "2.15.0", "FreeType License (FTL)", "pdfium/freetype.txt", PdfiumGroup),
        new("libjpeg-turbo (Lizenzen)", "Revision 640f254ad0fa", "IJG, BSD-3-Clause, zlib", "pdfium/libjpeg_turbo.md", PdfiumGroup),
        new("libjpeg-turbo (IJG README)", "Revision 640f254ad0fa", "IJG License", "pdfium/libjpeg_turbo.ijg", PdfiumGroup),
        new("zlib", "Revision 02826dbec8ef", "zlib License", "pdfium/zlib.txt", PdfiumGroup),
        new("Little-CMS", "2.19.1", "MIT", "pdfium/lcms.txt", PdfiumGroup),
        new("OpenJPEG", "2.5.4", "BSD-2-Clause", "pdfium/libopenjpeg.txt", PdfiumGroup),
        new("Abseil", "Revision 2ff965e713ee", "Apache-2.0", "pdfium/abseil.txt", PdfiumGroup),
        new("Anti-Grain Geometry", "2.3", "AGG-Lizenz", "pdfium/agg23.txt", PdfiumGroup),
        new("Brotli", "Revision c4af64aa2d6d", "MIT", "pdfium/brotli.txt", PdfiumGroup),
        new("Dragonbox (Apache-2.0)", "Revision beeeef91cf6f", "Apache-2.0 mit LLVM-Ausnahme", "pdfium/dragonbox-Apache2-LLVM.txt", PdfiumGroup),
        new("Dragonbox (Boost)", "Revision beeeef91cf6f", "Boost Software License 1.0", "pdfium/dragonbox-Boost.txt", PdfiumGroup),
        new("fast_float", "Revision dd25733fc731", "MIT", "pdfium/fast_float.txt", PdfiumGroup),
        new("HarfBuzz", "Revision c8f3caa93552", "Old MIT", "pdfium/harfbuzz.txt", PdfiumGroup),
        new("Highway", "Revision 2607d3b5b011", "Apache-2.0", "pdfium/highway.txt", PdfiumGroup),
        new("ICU", "Revision d3c612f44146", "Unicode License v3", "pdfium/icu.txt", PdfiumGroup),
        new("libyuv", "Version 1993", "BSD-3-Clause", "pdfium/libyuv.txt", PdfiumGroup),
        new("LLVM libc", "Revision a2c6266803b7", "Apache-2.0 mit LLVM-Ausnahme", "pdfium/llvm-libc.txt", PdfiumGroup),
        new("simdutf", "Revision f7356eed293f", "MIT", "pdfium/simdutf.txt", PdfiumGroup),
        new("pdfium-binaries (Build der pdfium.dll)", "162.0.8244", "MIT", "pdfium-binaries/LICENSE.txt", LibrariesGroup),
        new("PDFiumCore", "157.0.8100", "Apache-2.0", "pdfiumcore/LICENSE.txt", LibrariesGroup),
        new("CppSharp (Teile in PDFiumCore.dll)", "Revision 87dd4352d11c", "MIT", "cppsharp/LICENSE.txt", LibrariesGroup),
        new("C#/WinRT (WinRT.Runtime.dll)", "2.2.0", "MIT", "cswinrt/LICENSE.txt", LibrariesGroup),
        new(".NET (Startprogramm in PdfViewer.exe und PdfViewer.Worker.exe)", "10.0", "MIT", "dotnet/LICENSE.txt", LibrariesGroup),
        new(".NET: Hinweise zu Drittanbietern", "10.0", "verschiedene, siehe Text", "dotnet/THIRD-PARTY-NOTICES.txt", LibrariesGroup),
        new("Velopack", "1.2.161", "MIT", "velopack/LICENSE.txt", VelopackGroup),
        new("Rust-Bibliotheken in Velopack", "Velopack 1.2.161", "MIT, Apache-2.0, BSD, ISC und weitere", "velopack/rust-libraries.txt", VelopackGroup),
        new("WebView2 Loader", "1.0.3800.47", "BSD-3-Clause", "velopack/webview2-loader.txt", VelopackGroup),
        new("WebView2 Loader: Hinweise zu Drittanbietern", "1.0.3800.47", "BSD-3-Clause, MIT", "velopack/webview2-loader-notice.txt", VelopackGroup),
        new("vbAccelerator ShellLink", "Lizenz 1.0", "vbAccelerator Software License", "velopack/vbaccelerator.txt", VelopackGroup),
        new("Reactive Extensions (Ix)", "Lizenz aus 3.2.0", "Apache-2.0", "velopack/reactive-extensions.txt", VelopackGroup),
        new("Windows SDK (Microsoft.Windows.SDK.NET.dll)", "10.0.19041.57", "Microsoft Software License Terms", "windows-sdk/sdk_license.rtf", WindowsGroup),
        new("Windows SDK: REDIST.TXT (Weitergabe)", "Stand 21.10.2024", "Teil der Lizenzbedingungen", "windows-sdk/redist.txt", WindowsGroup),
    };

    /// <summary>Whether the file is rich text (the Windows SDK license is published as RTF and shipped unchanged).</summary>
    public static bool IsRichText(LicenseFile file) =>
        (file ?? throw new ArgumentNullException(nameof(file))).Path.EndsWith(".rtf", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Text of a plain license file: UTF-8 (a byte order mark is dropped) when the bytes are valid UTF-8, otherwise
    /// Latin-1, the encoding of the FreeType License ("©" as 0xA9). Line ends are left as they are.
    /// </summary>
    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            bytes = bytes[3..];
        }

        return Utf8.IsValid(bytes) ? Encoding.UTF8.GetString(bytes) : Encoding.Latin1.GetString(bytes);
    }
}
