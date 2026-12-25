using System.Runtime.InteropServices;
using System.Security.Cryptography;
using PdfViewer.Core.Security;
using PDFiumCore;

namespace PdfViewer.Pdfium;

/// <summary>
/// Opens a PDFium document from memory with a password (decision 131). PDFium takes the password as bytes and neither
/// prepares (SASLprep) nor cuts a revision-6 password (measured, decision 129); the byte strings the specification and
/// other programs use come from <see cref="PasswordRules.OpenEncodings"/> and are tried in order until one opens the
/// document. Each is copied into native memory with a terminating zero, and every copy, managed and native, is overwritten
/// right after the call (<see cref="CryptographicOperations.ZeroMemory"/>, <see cref="NativeMemory.Clear"/>).
/// </summary>
internal static class PdfiumPasswords
{
    /// <summary>FPDF_ERR_PASSWORD: the document needs a (different) password.</summary>
    private const ulong ErrorPassword = 4;

    private static int _loadCount;

    /// <summary>
    /// How often this process has handed the bytes of a document to PDFium, whatever for (every way leads through here, except the
    /// print file). Tests: files of the user never do (decision 171).
    /// </summary>
    internal static int LoadCount => Volatile.Read(ref _loadCount);

    /// <summary>
    /// The opened document, or null (then <c>FPDF_GetLastError</c> tells why, as after a single attempt). Without a password
    /// (null or empty) PDFium is called once without one. Caller holds <see cref="PdfiumLibrary.Sync"/>.
    /// </summary>
    internal static FpdfDocumentT? LoadMemDocument(IntPtr buffer, long length, string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            Interlocked.Increment(ref _loadCount);
            return Wrap(NativeMethods.FPDFLoadMemDocument64(buffer, (nuint)length, IntPtr.Zero));
        }

        var forms = PasswordRules.OpenEncodings(password);
        try
        {
            return LoadMemDocument(buffer, length, forms);
        }
        finally
        {
            Clear(forms);
        }
    }

    /// <summary>
    /// Like <see cref="LoadMemDocument(IntPtr, long, string?)"/> with the byte forms of the password
    /// (<see cref="PasswordRules.OpenEncodings"/>); none: without a password. The PDF worker gets them over the pipe and never
    /// has the password as a string (decision 166). The caller overwrites them (<see cref="Clear"/>).
    /// </summary>
    internal static FpdfDocumentT? LoadMemDocument(IntPtr buffer, long length, IReadOnlyList<byte[]> passwordForms)
    {
        if (passwordForms.Count == 0)
        {
            return LoadMemDocument(buffer, length, (string?)null);
        }

        foreach (var bytes in passwordForms)
        {
            var document = Load(buffer, length, bytes);
            if (document != IntPtr.Zero)
            {
                return Wrap(document);
            }

            if (fpdfview.FPDF_GetLastError() != ErrorPassword)
            {
                return null; // damaged or unsupported: another spelling of the password does not help
            }
        }

        return null;
    }

    /// <summary>Overwrites the byte forms of a password.</summary>
    internal static void Clear(IReadOnlyList<byte[]> passwordForms)
    {
        foreach (var bytes in passwordForms)
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static unsafe IntPtr Load(IntPtr buffer, long length, byte[] password)
    {
        Interlocked.Increment(ref _loadCount);
        var size = (nuint)password.Length + 1;
        var native = (byte*)NativeMemory.Alloc(size);
        try
        {
            password.CopyTo(new Span<byte>(native, password.Length));
            native[password.Length] = 0;
            return NativeMethods.FPDFLoadMemDocument64(buffer, (nuint)length, (IntPtr)native);
        }
        finally
        {
            NativeMemory.Clear(native, size);
            NativeMemory.Free(native);
        }
    }

    private static FpdfDocumentT? Wrap(IntPtr document) => document == IntPtr.Zero ? null : CreateWrapper(null, document, skipVTables: false);

    /// <summary>
    /// PDFiumCore's own factory for the wrapper of a native document (internal there; the same one its
    /// <c>FPDF_LoadMemDocument64</c> uses). Bound by name when first called; the tests that open protected files use it.
    /// </summary>
    [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.StaticMethod, Name = "__CreateInstance")]
    private static extern FpdfDocumentT CreateWrapper(FpdfDocumentT? type, IntPtr native, bool skipVTables);
}
