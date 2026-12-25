namespace PdfViewer.Core.Sandbox;

/// <summary>
/// A message between the app and its PDF worker breaks the protocol (decision 165): too short, too long, a count or index
/// out of range, a value that is not a number. The message names only the field, never content.
/// </summary>
public sealed class WireFormatException : Exception
{
    public WireFormatException()
    {
    }

    public WireFormatException(string message)
        : base(message)
    {
    }

    public WireFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
