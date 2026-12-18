using System.Text.RegularExpressions;

namespace PdfViewer.Core.Setup;

/// <summary>What is wrong with the input of a <see cref="FileAssociationPlan"/>.</summary>
public enum FileAssociationProblem
{
    /// <summary>Nothing, the plan can be carried out.</summary>
    None,

    /// <summary>The ProgID does not have the form Name.Component[.Version] (letters, digits, periods, at most 39 characters).</summary>
    ProgId,

    /// <summary>The name of the app's own key is empty or has characters other than letters, digits, space, period, "_" and "-".</summary>
    ApplicationKey,

    /// <summary>The extension is not a period with lower-case letters and digits.</summary>
    Extension,

    /// <summary>A display text is empty, has control characters or starts with "@" (Windows would load it as a resource).</summary>
    DisplayText,

    /// <summary>The program is not an absolute, normalized path of an EXE that can stand in a command line.</summary>
    ExecutablePath,

    /// <summary>The icon file is not an absolute, normalized path.</summary>
    IconPath,
}

/// <summary>
/// The app as a program for one file type (decision 148): the names of its registry entries and what they point to.
/// <see cref="ForPdf"/> has the values of PDF-Viewer; tests use names of their own.
/// </summary>
public sealed record FileAssociation
{
    /// <summary>
    /// The ProgID of PDF-Viewer. Windows stores the user's default app for .pdf as this name, so it never changes: with
    /// another one the choice would be lost after an update.
    /// </summary>
    public const string PdfProgId = "PdfViewer.Document.1";

    /// <summary>ProgID, the key below <c>Software\Classes</c> that belongs to the app alone.</summary>
    public required string ProgId { get; init; }

    /// <summary>Name of the app's own key below <c>Software</c> and of its value in <c>RegisteredApplications</c>.</summary>
    public required string ApplicationKey { get; init; }

    /// <summary>File extension with the period, lower case.</summary>
    public required string Extension { get; init; }

    /// <summary>Name of the app in the Windows settings.</summary>
    public required string ApplicationName { get; init; }

    /// <summary>One sentence about the app (part of the registered capabilities).</summary>
    public required string ApplicationDescription { get; init; }

    /// <summary>Name of the file type (column "Typ" in the Explorer).</summary>
    public required string FileTypeName { get; init; }

    /// <summary>The program, at a path that stays the same over updates (<see cref="InstallLayout.IsStableProgramPath"/>).</summary>
    public required string ExecutablePath { get; init; }

    /// <summary>File with the icon; the EXE carries the program icon itself.</summary>
    public required string IconPath { get; init; }

    /// <summary>Index of the icon in <see cref="IconPath"/> (negative: resource id).</summary>
    public int IconIndex { get; init; }

    /// <summary>PDF-Viewer for .pdf, with the icon embedded in the EXE (index 0).</summary>
    public static FileAssociation ForPdf(string executablePath) => new()
    {
        ProgId = PdfProgId,
        ApplicationKey = InstallLayout.PackageId,
        Extension = ".pdf",
        ApplicationName = "PDF-Viewer",
        ApplicationDescription = "PDF-Dateien lesen, durchsuchen, bearbeiten, ausfüllen und drucken",
        FileTypeName = "PDF-Dokument",
        ExecutablePath = executablePath,
        IconPath = executablePath,
        IconIndex = 0,
    };
}

/// <summary>
/// The registry entries that make the app selectable for a file type in the Windows settings ("Standard-Apps") and in
/// "Öffnen mit" (decision 148), as data: <see cref="Register"/> and its mirror image <see cref="Unregister"/>. Pure and
/// deterministic, the app's <c>RegistryPlanRunner</c> carries the steps out. Never part of a plan: the user's default app
/// (<c>UserChoice</c>, protected by Windows), the default value of the extension and entries of other programs.
/// </summary>
public sealed partial class FileAssociationPlan
{
    private const string Classes = @"Software\Classes";
    private const string RegisteredApplications = @"Software\RegisteredApplications";
    private const int MaxProgIdLength = 39; // documented limit

    private FileAssociationPlan(FileAssociationProblem problem, IReadOnlyList<RegistryOperation> operations)
    {
        Problem = problem;
        Operations = operations;
    }

    /// <summary>Why there is no plan; <see cref="FileAssociationProblem.None"/> if there is one.</summary>
    public FileAssociationProblem Problem { get; }

    /// <summary>The steps in order; empty if the input is refused.</summary>
    public IReadOnlyList<RegistryOperation> Operations { get; }

    /// <summary>
    /// Everything the app enters, always the same steps for the same input: carried out again they change nothing, after a
    /// damaged or outdated entry they repair it. Entries that others list (extension, registered apps) come last, so they
    /// never point to something missing.
    /// </summary>
    public static FileAssociationPlan Register(FileAssociation app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var problem = CheckNames(app);
        if (problem == FileAssociationProblem.None)
        {
            problem = CheckContent(app);
        }

        if (problem != FileAssociationProblem.None)
        {
            return new FileAssociationPlan(problem, Array.Empty<RegistryOperation>());
        }

        var keys = new Keys(app);
        var icon = $"\"{app.IconPath}\",{app.IconIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        return new FileAssociationPlan(FileAssociationProblem.None, new RegistryOperation[]
        {
            new SetRegistryValue(keys.ProgId, string.Empty, app.FileTypeName),
            new SetRegistryValue(keys.ProgId + @"\DefaultIcon", string.Empty, icon),
            new SetRegistryValue(keys.ProgId + @"\shell\open\command", string.Empty, OpenCommand(app.ExecutablePath)),
            new SetRegistryValue(keys.Capabilities, "ApplicationName", app.ApplicationName),
            new SetRegistryValue(keys.Capabilities, "ApplicationDescription", app.ApplicationDescription),
            new SetRegistryValue(keys.Capabilities, "ApplicationIcon", icon),
            new SetRegistryValue(keys.Capabilities + @"\FileAssociations", app.Extension, app.ProgId),
            new SetRegistryValue(keys.OpenWith, app.ProgId, string.Empty),
            new SetRegistryValue(RegisteredApplications, app.ApplicationKey, keys.Capabilities),
        });
    }

    /// <summary>
    /// Removes exactly what <see cref="Register"/> enters, in reverse order. Only the names count, so a path that could
    /// not be registered never prevents the removal. Keys shared with other programs lose only the app's own value and go
    /// only if nothing at all is left in them.
    /// </summary>
    public static FileAssociationPlan Unregister(FileAssociation app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var problem = CheckNames(app);
        if (problem != FileAssociationProblem.None)
        {
            return new FileAssociationPlan(problem, Array.Empty<RegistryOperation>());
        }

        var keys = new Keys(app);
        return new FileAssociationPlan(FileAssociationProblem.None, new RegistryOperation[]
        {
            new DeleteRegistryValue(RegisteredApplications, app.ApplicationKey),
            new DeleteEmptyRegistryKey(RegisteredApplications),
            new DeleteRegistryValue(keys.OpenWith, app.ProgId),
            new DeleteEmptyRegistryKey(keys.OpenWith),
            new DeleteEmptyRegistryKey(keys.Extension),
            new DeleteRegistryTree(keys.Capabilities),
            new DeleteEmptyRegistryKey(keys.Application),
            new DeleteRegistryTree(keys.ProgId),
        });
    }

    /// <summary>
    /// The command Windows starts for a file: one argument in quotation marks, so spaces stay inside it. That is the
    /// command line <see cref="Sessions.StartArguments"/> reads and the single-instance pipe passes on.
    /// </summary>
    public static string OpenCommand(string executablePath) => $"\"{executablePath}\" \"%1\"";

    private static FileAssociationProblem CheckNames(FileAssociation app)
    {
        // These become parts of keys that are deleted with everything below: nothing empty and no backslash gets through.
        if (app.ProgId is null || app.ProgId.Length > MaxProgIdLength || !ProgIdFormat().IsMatch(app.ProgId))
        {
            return FileAssociationProblem.ProgId;
        }

        if (app.ApplicationKey is null || !ApplicationKeyFormat().IsMatch(app.ApplicationKey))
        {
            return FileAssociationProblem.ApplicationKey;
        }

        return app.Extension is null || !ExtensionFormat().IsMatch(app.Extension)
            ? FileAssociationProblem.Extension
            : FileAssociationProblem.None;
    }

    private static FileAssociationProblem CheckContent(FileAssociation app)
    {
        if (!IsDisplayText(app.ApplicationName) || !IsDisplayText(app.ApplicationDescription) || !IsDisplayText(app.FileTypeName))
        {
            return FileAssociationProblem.DisplayText;
        }

        if (!IsUsablePath(app.ExecutablePath) || !app.ExecutablePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return FileAssociationProblem.ExecutablePath;
        }

        return IsUsablePath(app.IconPath) ? FileAssociationProblem.None : FileAssociationProblem.IconPath;
    }

    private static bool IsDisplayText(string? text) =>
        !string.IsNullOrWhiteSpace(text) && text[0] != '@' && !text.Any(char.IsControl);

    /// <summary>
    /// Absolute and normalized, without characters Windows forbids in paths. "%" is allowed in a folder name but would be
    /// read as a placeholder in the command, so such a path is refused too.
    /// </summary>
    private static bool IsUsablePath(string? path) =>
        !string.IsNullOrWhiteSpace(path)
        && path.IndexOfAny(UnusablePathCharacters) < 0
        && !path.Any(char.IsControl)
        && Path.IsPathFullyQualified(path)
        && Path.GetFullPath(path) == path;

    private static readonly char[] UnusablePathCharacters = { '"', '<', '>', '|', '?', '*', '%' };

    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9]*(\.[A-Za-z0-9]+)+\z")]
    private static partial Regex ProgIdFormat();

    [GeneratedRegex(@"\A[A-Za-z0-9]([A-Za-z0-9 ._-]*[A-Za-z0-9])?\z")]
    private static partial Regex ApplicationKeyFormat();

    [GeneratedRegex(@"\A\.[a-z0-9]+\z")]
    private static partial Regex ExtensionFormat();

    private sealed class Keys(FileAssociation app)
    {
        public string ProgId { get; } = $@"{Classes}\{app.ProgId}";

        public string Extension { get; } = $@"{Classes}\{app.Extension}";

        public string OpenWith { get; } = $@"{Classes}\{app.Extension}\OpenWithProgids";

        public string Application { get; } = $@"Software\{app.ApplicationKey}";

        public string Capabilities { get; } = $@"Software\{app.ApplicationKey}\Capabilities";
    }
}
