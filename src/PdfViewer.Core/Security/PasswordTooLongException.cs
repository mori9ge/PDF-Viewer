namespace PdfViewer.Core.Security;

/// <summary>
/// A password for encrypting is longer than <see cref="PasswordRules.MaxBytes"/> UTF-8 bytes (decision 131): it is refused
/// instead of being cut. The message is German and names the limit; it never contains the password.
/// </summary>
public sealed class PasswordTooLongException : ArgumentException
{
    public PasswordTooLongException()
        : this(PasswordRules.MaxBytes + 1)
    {
    }

    public PasswordTooLongException(int byteCount)
        : base(PasswordRules.TooLongMessage(byteCount))
    {
        ByteCount = byteCount;
    }

    public PasswordTooLongException(string message)
        : base(message)
    {
    }

    public PasswordTooLongException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>The UTF-8 bytes of the prepared password.</summary>
    public int ByteCount { get; }
}
