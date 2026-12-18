using System.Diagnostics;
using System.IO;
using System.Windows;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Data of a page drag from the sidebar. A custom <see cref="IDataObject"/> (WPF's DataObject is sealed); WPF wraps it
/// for OLE and forwards every request to it, so data is produced only when a drop target actually asks for it.
/// <list type="bullet">
/// <item><see cref="Format"/>: internal format (session token and page indices) for reordering within the sidebar.</item>
/// <item><see cref="DataFormats.FileDrop"/>: a PDF with only the dragged pages, for Explorer and the desktop. It is
/// created <b>lazily</b> on the first <c>GetData(FileDrop)</c>; purely internal drags never create a file.</item>
/// <item>"Preferred DropEffect" = Copy, so Explorer copies (the pages stay in the document).</item>
/// </list>
/// Data that drop targets set (Explorer stores e.g. "Performed DropEffect") is accepted and kept.
/// </summary>
internal sealed class PageDragData : IDataObject
{
    /// <summary>Internal clipboard format of page drags.</summary>
    public const string Format = "PdfViewer.Pages.v1";

    private const string PreferredDropEffect = "Preferred DropEffect";

    private readonly Func<string?>? _createFile;
    private readonly Dictionary<string, object> _extra = new(StringComparer.Ordinal);
    private string[]? _files;
    private bool _fileFailed;

    /// <param name="sessionToken">Identifies the document the pages belong to (drops into another document insert a file).</param>
    /// <param name="indices">Dragged page indices (ascending).</param>
    /// <param name="createFile">Creates the export file and returns its path (null on failure); null disables FileDrop.</param>
    public PageDragData(string sessionToken, IReadOnlyList<int> indices, Func<string?>? createFile)
    {
        SessionToken = sessionToken;
        Indices = indices;
        _createFile = createFile;
    }

    public string SessionToken { get; }

    public IReadOnlyList<int> Indices { get; }

    /// <summary>How often the file was requested (diagnostics, tests).</summary>
    public int FileRequests { get; private set; }

    /// <summary>The export file once a target asked for it (null before, or if it could not be made).</summary>
    public string? ExportedFile => _files?[0];

    /// <summary>True once the export file exists.</summary>
    public bool FileCreated => _files is not null;

    /// <summary>Payload of the internal format: "token|i,j,k".</summary>
    public string Payload => SessionToken + "|" + string.Join(",", Indices);

    /// <summary>Parses the internal payload of a (possibly foreign-process) drag.</summary>
    public static bool TryParse(object? payload, out string token, out int[] indices)
    {
        token = string.Empty;
        indices = Array.Empty<int>();
        if (payload is not string s)
        {
            return false;
        }

        var bar = s.IndexOf('|', StringComparison.Ordinal);
        if (bar < 0)
        {
            return false;
        }

        token = s[..bar];
        var list = new List<int>();
        foreach (var part in s[(bar + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var i))
            {
                return false;
            }

            list.Add(i);
        }

        indices = list.ToArray();
        return true;
    }

    public object? GetData(string format) => GetData(format, autoConvert: true);

    public object? GetData(Type format) => GetData(format.FullName ?? format.Name, autoConvert: true);

    public object? GetData(string format, bool autoConvert)
    {
        if (format == Format)
        {
            return Payload;
        }

        if (format == DataFormats.FileDrop && _createFile is not null)
        {
            FileRequests++;
            if (_files is null && !_fileFailed)
            {
                var path = _createFile();
                if (path is null)
                {
                    _fileFailed = true;
                }
                else
                {
                    _files = new[] { path };
                    AppLog.Info(LogCategory.Document, $"drag export: created {path}");
                }
            }

            return _files;
        }

        if (format == PreferredDropEffect)
        {
            return new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy));
        }

        return _extra.TryGetValue(format, out var value) ? value : null;
    }

    public bool GetDataPresent(string format) => GetDataPresent(format, autoConvert: true);

    public bool GetDataPresent(Type format) => GetDataPresent(format.FullName ?? format.Name);

    public bool GetDataPresent(string format, bool autoConvert) =>
        format == Format || format == PreferredDropEffect || (format == DataFormats.FileDrop && _createFile is not null && !_fileFailed) || _extra.ContainsKey(format);

    public string[] GetFormats() => GetFormats(autoConvert: true);

    public string[] GetFormats(bool autoConvert)
    {
        var formats = new List<string> { Format, PreferredDropEffect };
        if (_createFile is not null && !_fileFailed)
        {
            formats.Insert(1, DataFormats.FileDrop);
        }

        formats.AddRange(_extra.Keys);
        return formats.ToArray();
    }

    public void SetData(object data) => SetData(data.GetType().FullName ?? "object", data);

    public void SetData(string format, object data) => _extra[format] = data;

    public void SetData(Type format, object data) => SetData(format.FullName ?? format.Name, data);

    public void SetData(string format, object data, bool autoConvert) => SetData(format, data);
}
