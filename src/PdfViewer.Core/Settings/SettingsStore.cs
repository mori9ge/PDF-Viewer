using System.Diagnostics;
using System.Text;
using System.Text.Json;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.IO;

namespace PdfViewer.Core.Settings;

/// <summary>
/// Reads and writes <see cref="AppSettings"/> as JSON (System.Text.Json, part of .NET). Missing or damaged files give
/// the defaults; older files are migrated (missing keys get their defaults, invalid values are corrected); writing is
/// atomic (<see cref="AtomicFileWriter"/>: temporary file + replace, retried while another process holds the file), so
/// several windows or instances never damage the file: the last writer wins. Errors are logged, never thrown.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public SettingsStore(string filePath) => FilePath = filePath;

    /// <summary><c>%APPDATA%\PdfViewer\settings.json</c>.</summary>
    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PdfViewer", "settings.json");

    public string FilePath { get; }

    /// <summary>
    /// Largest settings file that is read (1 MB; a real one has a few KB). A larger file is damaged or made up: it is not
    /// read at the start, the defaults apply and the next save replaces it (decision 110).
    /// </summary>
    public const long MaxFileBytes = 1024 * 1024;

    /// <summary>
    /// Files whose paths are never written (<see cref="AppSettings.PrepareForSave"/>): the password-protected files of the
    /// process (decision 121). Tests pass their own.
    /// </summary>
    public Func<string, bool> IsProtected { get; init; } = ProtectedDocuments.Shared.Contains;

    /// <summary>The settings in the file, or the defaults if it is missing, too large or cannot be read.</summary>
    public AppSettings Load()
    {
        try
        {
            var info = new FileInfo(FilePath);
            if (info.Exists && info.Length > MaxFileBytes)
            {
                AppLog.Warning(LogCategory.Document, $"settings: {FilePath} is {info.Length} bytes, more than {MaxFileBytes}; using the defaults");
            }
            else if (info.Exists)
            {
                return Deserialize(File.ReadAllText(FilePath, Encoding.UTF8));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warning(LogCategory.Exception, $"settings: cannot read {FilePath}: {ex.Message}");
        }

        return new AppSettings();
    }

    /// <summary>
    /// Writes the settings atomically, without remembered paths when "zuletzt geöffnete Dateien wieder öffnen" is off and
    /// never with protected files (<see cref="AppSettings.PrepareForSave"/>). Returns false (and logs) if that was not
    /// possible.
    /// </summary>
    public bool Save(AppSettings settings)
    {
        try
        {
            settings.PrepareForSave(IsProtected);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var bytes = Encoding.UTF8.GetBytes(Serialize(settings));
            AtomicFileWriter.Write(FilePath, (stream, _) => stream.Write(bytes));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warning(LogCategory.Exception, $"settings: cannot write {FilePath}: {ex.Message}");
            return false;
        }
    }

    public static string Serialize(AppSettings settings) => JsonSerializer.Serialize(settings, JsonOptions);

    /// <summary>
    /// Steps of older formats beyond "missing keys get their defaults": before version 3 there was no confirmation for
    /// links, so it starts switched on whatever a hand-edited file says (J4.5: no link opens without asking until the user
    /// chooses "Nicht mehr fragen").
    /// </summary>
    private static void Migrate(AppSettings settings, int version)
    {
        if (version < 3)
        {
            settings.ConfirmBeforeOpeningLinks = true;
        }
    }

    /// <summary>
    /// Parses a settings file of any version: missing keys keep their defaults, unknown keys are ignored, a file that is
    /// not valid JSON gives the defaults; then <see cref="AppSettings.Normalize"/> corrects invalid values and the
    /// version is set to the current one.
    /// </summary>
    public static AppSettings Deserialize(string json)
    {
        AppSettings settings;
        var version = 1; // files without the key were written before tabs existed
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                AppLog.Warning(LogCategory.General, "settings: file holds no settings object, defaults are used");
                return new AppSettings();
            }

            if (document.RootElement.TryGetProperty(nameof(AppSettings.SettingsVersion), out var v) && v.TryGetInt32(out var written))
            {
                version = written;
            }

            settings = document.RootElement.Deserialize<AppSettings>(JsonOptions) ?? new AppSettings();
        }
        catch (JsonException ex)
        {
            AppLog.Warning(LogCategory.Exception, $"settings: file is damaged, defaults are used: {ex.Message}");
            return new AppSettings();
        }

        var fixes = settings.Normalize();
        if (fixes.Count > 0)
        {
            AppLog.Warning(LogCategory.General, $"settings: corrected {string.Join(", ", fixes)}");
        }

        if (version < AppSettings.CurrentVersion)
        {
            Migrate(settings, version);
            AppLog.Info(LogCategory.General, $"settings: migrated from version {Math.Max(1, version)} to {AppSettings.CurrentVersion}");
        }

        settings.SettingsVersion = AppSettings.CurrentVersion;
        return settings;
    }
}
