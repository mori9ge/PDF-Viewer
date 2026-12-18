using System.IO;
using System.Text;
using PdfViewer.App.Documents;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Encrypted samples for the check with an external tool (decision 132, <c>samples/Verify-Encryption.ps1</c>): written with
/// the app's own encryption (<see cref="DocumentSaver.Protect"/>), self-made pages with ASCII text only. Without the
/// environment variable <see cref="FolderVariable"/> the samples go to a temporary folder and are deleted again (an
/// ordinary test); with it they stay there, with <c>samples.txt</c> (file and test password per line) for the script.
/// </summary>
public class EncryptionSampleTests
{
    /// <summary>The folder the script passes; files from it are read and written only when it is set.</summary>
    internal const string FolderVariable = "PDFVIEWER_ENCRYPTION_SAMPLES";

    /// <summary>The first line of every sample page (ASCII).</summary>
    internal const string Marker = "PdfViewer encryption sample";

    /// <summary>File names and test passwords (made up for the test, not secret): ASCII, 20 characters, umlauts, 127 bytes.</summary>
    internal static readonly (string File, string Password)[] Samples =
    {
        ("ascii.pdf", "PdfViewer-Test-1"),
        ("zwanzig-zeichen.pdf", "Abcdefghij0123456789"),
        ("umlaute.pdf", "Pässwörter-ß"),
        ("lang-127-bytes.pdf", new string('x', 127)),
    };

    private static byte[] CreatePlainPdf(string name)
    {
        using var builder = new PdfiumPdfBuilder();
        for (var p = 0; p < 2; p++)
        {
            var page = builder.AddPage(595, 842);
            builder.AddText(page, Marker, 20, 50, 760);
            builder.AddText(page, $"File {name}, page {p + 1} of 2", 12, 50, 730);
            builder.AddText(page, "Plain ASCII text written by the test, encrypted with AES-256 (revision 6).", 12, 50, 710);
        }

        return builder.ToArray(); // written by PDFium, non-incremental: what DocumentSaver.Protect expects
    }

    [Fact]
    public void Samples_are_written_and_open_only_with_their_password()
    {
        var external = Environment.GetEnvironmentVariable(FolderVariable);
        var folder = external ?? Path.Combine(Path.GetTempPath(), "PdfViewerEncryptionSamples-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var manifest = new StringBuilder();
            foreach (var (file, password) in Samples)
            {
                var encrypted = DocumentSaver.Protect(CreatePlainPdf(file), password, 2, CancellationToken.None);
                var path = Path.Combine(folder, file);
                File.WriteAllBytes(path, encrypted);
                manifest.Append(file).Append('\t').Append(password).Append('\n');

                var without = PdfiumDocument.TryOpen(path);
                without.Document?.Dispose();
                Assert.Equal(PdfOpenError.PasswordRequired, without.Error?.Error);
                using var opened = PdfiumDocument.Open(path, password);
                Assert.Equal(6, opened.SecurityRevision);
                Assert.StartsWith(Marker, opened.GetPageText(0, CancellationToken.None).Text, StringComparison.Ordinal);
            }

            File.WriteAllText(Path.Combine(folder, "samples.txt"), manifest.ToString(), new UTF8Encoding(false));
        }
        finally
        {
            if (external is null)
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>Step 3 of the script: what qpdf decrypted opens without a password and has the text of the original.</summary>
    [OnRequestFact(FolderVariable, "Prüfung mit qpdf über samples/Verify-Encryption.ps1")]
    public void Files_decrypted_by_an_external_tool_keep_their_text()
    {
        var decrypted = Path.Combine(Environment.GetEnvironmentVariable(FolderVariable)!, "decrypted");

        var files = Directory.GetFiles(decrypted, "*.pdf");
        Assert.Equal(Samples.Length, files.Length);
        foreach (var path in files)
        {
            using var document = PdfiumDocument.Open(path);
            Assert.False(document.IsEncrypted);
            Assert.Equal(2, document.PageCount);
            for (var page = 0; page < 2; page++)
            {
                var text = document.GetPageText(page, CancellationToken.None).Text;
                Assert.StartsWith(Marker, text, StringComparison.Ordinal);
                Assert.Contains($"File {Path.GetFileName(path)}, page {page + 1} of 2", text, StringComparison.Ordinal);
            }
        }
    }
}
