using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PdfViewer.Core.IO;

namespace PdfViewer.Core.Search;

/// <summary>
/// The search index of a file on disk (phase J3.5, decision 72; optional, off by default: setting
/// "Suchindex auf der Festplatte zwischenspeichern"). Opening the same unchanged file again fills the index at once
/// instead of extracting (and for scans recognizing) every page again.
/// <list type="bullet">
/// <item><b>Where:</b> <c>%LOCALAPPDATA%\PdfViewer\SearchIndex</c>, one file per PDF, named by a SHA-256 of the full path,
/// the size and the last write time (<see cref="KeyOf"/>). A changed, moved or replaced file gets a new key; the old entry
/// ages out (at most <see cref="MaxFiles"/> files, the least recently used are deleted).</item>
/// <item><b>Content:</b> the normalized search text and the position map per page (the same as in memory), GZip-compressed,
/// with the path, size and time stored again and checked on loading, and <see cref="TextVersion"/>: a change of the
/// normalization or the layout makes old files invalid instead of giving different hits.</item>
/// <item><b>Confidentiality:</b> the files contain the text of the documents in readable form (compressed, not encrypted);
/// that is why the setting is off by default and switching it off deletes them (<see cref="Clear"/>).</item>
/// <item>Written atomically (<see cref="AtomicFileWriter"/>); a damaged or foreign file is ignored and deleted.</item>
/// </list>
/// </summary>
public sealed class SearchIndexStore
{
    /// <summary>Layout of the file.</summary>
    public const int FormatVersion = 1;

    /// <summary>Changes whenever the search text of a page could change (normalization, layout, a PDFium build that reads text differently); old files are ignored.</summary>
    public const int TextVersion = 4;

    public const int MaxFiles = 50;

    /// <summary>Longest page text read from a stored index (a dense page has a few thousand characters).</summary>
    public const int MaxPageChars = 1_000_000;

    private const string Extension = ".pvsi";
    private static readonly byte[] Magic = "PVSI"u8.ToArray();

    public SearchIndexStore(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        Folder = folder;
    }

    /// <summary><c>%LOCALAPPDATA%\PdfViewer\SearchIndex</c>.</summary>
    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PdfViewer", "SearchIndex");

    public string Folder { get; }

    /// <summary>File key: SHA-256 (hex) of the full path (case-insensitive), the size and the last write time (UTC ticks).</summary>
    public static string KeyOf(string path, long size, DateTime lastWriteUtc)
    {
        var full = Path.GetFullPath(path).ToUpperInvariant();
        var text = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{full}|{size}|{lastWriteUtc.ToUniversalTime().Ticks}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    /// <summary>The identity of a file as it is now (null if it does not exist).</summary>
    public static (long Size, DateTime LastWriteUtc)? Identify(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? (info.Length, info.LastWriteTimeUtc) : null;
    }

    /// <summary>The stored pages of a file (source page index → search text), or null if there is no valid entry.</summary>
    public IReadOnlyDictionary<int, SearchablePageText>? TryLoad(string path, long size, DateTime lastWriteUtc)
    {
        var file = FileOf(path, size, lastWriteUtc);
        if (!File.Exists(file))
        {
            return null;
        }

        try
        {
            Dictionary<int, SearchablePageText> pages;
            using (var stream = File.OpenRead(file))
            using (var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: false))
            {
                if (!reader.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic) || reader.ReadInt32() != FormatVersion || reader.ReadInt32() != TextVersion)
                {
                    throw new InvalidDataException("other format");
                }

                var storedPath = reader.ReadString();
                var storedSize = reader.ReadInt64();
                var storedTime = reader.ReadInt64();
                if (!string.Equals(Path.GetFullPath(storedPath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)
                    || storedSize != size || storedTime != lastWriteUtc.ToUniversalTime().Ticks)
                {
                    throw new InvalidDataException("other file");
                }

                using var zip = new GZipStream(stream, CompressionMode.Decompress);
                using var body = new BinaryReader(zip, Encoding.UTF8);
                // Counts from the file become array sizes: a damaged or made-up entry must not allocate gigabytes
                // (decision 110). Beyond the limits it is invalid like any other damage.
                var count = body.ReadInt32();
                if (count < 0 || count > Limits.ResourceLimits.MaxPageCount)
                {
                    throw new InvalidDataException("page count out of range");
                }

                pages = new Dictionary<int, SearchablePageText>(Math.Min(count, 4096));
                for (var i = 0; i < count; i++)
                {
                    var page = body.ReadInt32();
                    var length = body.ReadInt32();
                    if (length < 0 || length > MaxPageChars)
                    {
                        throw new InvalidDataException("text length out of range");
                    }

                    var chars = new char[length];
                    for (var k = 0; k < length; k++)
                    {
                        chars[k] = (char)body.ReadUInt16();
                    }

                    var positions = new int[length];
                    var previous = 0;
                    for (var k = 0; k < length; k++)
                    {
                        previous += body.Read7BitEncodedInt(); // positions never decrease: stored as differences
                        positions[k] = previous;
                    }

                    pages[page] = new SearchablePageText(page, new string(chars), positions);
                }
            }

            File.SetLastWriteTimeUtc(file, DateTime.UtcNow); // most recently used
            return pages;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or EndOfStreamException or UnauthorizedAccessException or ArgumentException or FormatException)
        {
            TryDelete(file);
            return null;
        }
    }

    /// <summary>Stores the pages of a file (source page index → search text), replacing an older entry. Returns false on failure.</summary>
    public bool Save(string path, long size, DateTime lastWriteUtc, IReadOnlyDictionary<int, SearchablePageText> pages, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pages);
        try
        {
            Directory.CreateDirectory(Folder);
            AtomicFileWriter.Write(FileOf(path, size, lastWriteUtc), (stream, ct) =>
            {
                using (var header = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
                {
                    header.Write(Magic);
                    header.Write(FormatVersion);
                    header.Write(TextVersion);
                    header.Write(Path.GetFullPath(path));
                    header.Write(size);
                    header.Write(lastWriteUtc.ToUniversalTime().Ticks);
                }

                using var zip = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true);
                using var body = new BinaryWriter(zip, Encoding.UTF8, leaveOpen: true);
                body.Write(pages.Count);
                foreach (var (page, text) in pages.OrderBy(p => p.Key))
                {
                    ct.ThrowIfCancellationRequested();
                    body.Write(page);
                    body.Write(text.Text.Length);
                    foreach (var c in text.Text)
                    {
                        body.Write((ushort)c);
                    }

                    var previous = 0;
                    for (var k = 0; k < text.Text.Length; k++)
                    {
                        var position = text.PositionAt(k);
                        body.Write7BitEncodedInt(position - previous);
                        previous = position;
                    }
                }
            }, cancellationToken);
            Prune();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Deletes every stored index (the setting was switched off). Returns the number of files deleted.</summary>
    public int Clear()
    {
        if (!Directory.Exists(Folder))
        {
            return 0;
        }

        var deleted = 0;
        foreach (var file in Directory.EnumerateFiles(Folder, "*" + Extension))
        {
            if (TryDelete(file))
            {
                deleted++;
            }
        }

        return deleted;
    }

    /// <summary>Stored files (diagnostics, tests).</summary>
    public int FileCount => Directory.Exists(Folder) ? Directory.EnumerateFiles(Folder, "*" + Extension).Count() : 0;

    private string FileOf(string path, long size, DateTime lastWriteUtc) => Path.Combine(Folder, KeyOf(path, size, lastWriteUtc) + Extension);

    /// <summary>Keeps the <see cref="MaxFiles"/> most recently used files.</summary>
    private void Prune()
    {
        var files = new DirectoryInfo(Folder).GetFiles("*" + Extension).OrderByDescending(f => f.LastWriteTimeUtc).Skip(MaxFiles);
        foreach (var file in files)
        {
            TryDelete(file.FullName);
        }
    }

    private static bool TryDelete(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
