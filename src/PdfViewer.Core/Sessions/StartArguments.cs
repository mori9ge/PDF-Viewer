namespace PdfViewer.Core.Sessions;

/// <summary>
/// The command line of a normal start (decision 122): the files to open ("Öffnen mit", double click, a drop on the
/// program icon). An argument that starts with <c>-</c> is an option, never a file. When the FIRST argument is an option,
/// the whole command line belongs to it and nothing is opened: the diagnostic modes of the debug build
/// (<c>--uitest datei.pdf ausgabe</c>) take paths as parameters, and the release build, which does not know them, must
/// neither run them nor open their output folder as a document. It starts normally instead.
/// </summary>
public static class StartArguments
{
    /// <summary>The files to open; empty when the command line starts with an option.</summary>
    public static IReadOnlyList<string> Files(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Count > 0 && IsOption(args[0]))
        {
            return Array.Empty<string>();
        }

        return args.Where(a => !string.IsNullOrWhiteSpace(a) && !IsOption(a)).ToList();
    }

    /// <summary>Whether the command line holds an option (ignored by a normal start; logged without its value).</summary>
    public static bool HasOptions(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Any(IsOption);
    }

    private static bool IsOption(string? argument) => argument is { Length: > 0 } && argument[0] == '-';
}
