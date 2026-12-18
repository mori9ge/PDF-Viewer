using PdfViewer.Core.Search;

namespace PdfViewer.Tests;

/// <summary>The search index on disk (phase J3.5, decision 72).</summary>
public sealed class SearchIndexStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "PdfViewerIndex-" + Guid.NewGuid().ToString("N"));
    private readonly string _pdf;
    private readonly DateTime _time = new(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc);

    public SearchIndexStoreTests()
    {
        Directory.CreateDirectory(_dir);
        _pdf = Path.Combine(_dir, "Buch.pdf");
        File.WriteAllText(_pdf, "x");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Stored_pages_come_back_with_text_and_positions()
    {
        var store = new SearchIndexStore(Path.Combine(_dir, "index"));
        var pages = new Dictionary<int, SearchablePageText>
        {
            [0] = SearchIndexTests.Text("Größe und Maßstab der Prüfung", 0),
            [2] = SearchIndexTests.Text("ﬁnden  am Ende", 2),
            [5] = SearchablePageText.Empty(5),
        };

        Assert.True(store.Save(_pdf, 1234, _time, pages));
        var back = store.TryLoad(_pdf, 1234, _time);

        Assert.NotNull(back);
        Assert.Equal(new[] { 0, 2, 5 }, back!.Keys.Order());
        foreach (var (page, text) in pages)
        {
            Assert.Equal(text.Text, back[page].Text);
            Assert.Equal(Enumerable.Range(0, text.Text.Length).Select(text.PositionAt), Enumerable.Range(0, text.Text.Length).Select(back[page].PositionAt));
            Assert.Equal(text.Find("ma", false), back[page].Find("ma", false));
        }
    }

    [Fact]
    public void A_changed_file_does_not_find_the_old_index()
    {
        var store = new SearchIndexStore(Path.Combine(_dir, "index"));
        store.Save(_pdf, 1234, _time, new Dictionary<int, SearchablePageText> { [0] = SearchIndexTests.Text("a", 0) });

        Assert.Null(store.TryLoad(_pdf, 1235, _time)); // other size
        Assert.Null(store.TryLoad(_pdf, 1234, _time.AddSeconds(1))); // saved again
        Assert.Null(store.TryLoad(Path.Combine(_dir, "Kopie.pdf"), 1234, _time)); // other file
        Assert.NotNull(store.TryLoad(_pdf, 1234, _time));
    }

    [Fact]
    public void Key_depends_on_path_size_and_time_and_ignores_case_of_the_path()
    {
        var key = SearchIndexStore.KeyOf(_pdf, 10, _time);
        Assert.Equal(64, key.Length);
        Assert.Equal(key, SearchIndexStore.KeyOf(_pdf.ToUpperInvariant(), 10, _time));
        Assert.NotEqual(key, SearchIndexStore.KeyOf(_pdf, 11, _time));
        Assert.NotEqual(key, SearchIndexStore.KeyOf(_pdf, 10, _time.AddTicks(1)));
        Assert.Equal((1L, File.GetLastWriteTimeUtc(_pdf)), SearchIndexStore.Identify(_pdf));
        Assert.Null(SearchIndexStore.Identify(Path.Combine(_dir, "fehlt.pdf")));
    }

    [Fact]
    public void Damaged_file_is_ignored_and_deleted()
    {
        var folder = Path.Combine(_dir, "index");
        var store = new SearchIndexStore(folder);
        store.Save(_pdf, 1, _time, new Dictionary<int, SearchablePageText> { [0] = SearchIndexTests.Text("abc", 0) });
        var file = Directory.GetFiles(folder).Single();
        var bytes = File.ReadAllBytes(file);
        File.WriteAllBytes(file, bytes[..(bytes.Length / 2)]);

        Assert.Null(store.TryLoad(_pdf, 1, _time));
        Assert.Equal(0, store.FileCount);
    }

    [Theory]
    [InlineData(int.MaxValue, 3)] // page count far beyond the limits
    [InlineData(-1, 3)]
    [InlineData(1, int.MaxValue)] // one page with a text of 2^31 characters
    [InlineData(1, -5)]
    public void Made_up_counts_are_rejected_before_they_allocate(int pageCount, int textLength)
    {
        // Decision 110: a stored entry whose counts were changed is invalid, not an allocation of gigabytes.
        var folder = Path.Combine(_dir, "index");
        var store = new SearchIndexStore(folder);
        store.Save(_pdf, 1, _time, new Dictionary<int, SearchablePageText> { [0] = SearchIndexTests.Text("abc", 0) });
        var file = Directory.GetFiles(folder).Single();
        var bytes = File.ReadAllBytes(file);
        var header = bytes.Length - GzipLength(bytes);
        using (var body = new MemoryStream())
        {
            using (var zip = new System.IO.Compression.GZipStream(body, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            using (var writer = new BinaryWriter(zip))
            {
                writer.Write(pageCount);
                writer.Write(0);
                writer.Write(textLength);
                writer.Write(new byte[64]);
            }

            File.WriteAllBytes(file, bytes[..header].Concat(body.ToArray()).ToArray());
        }

        Assert.Null(store.TryLoad(_pdf, 1, _time));
        Assert.Equal(0, store.FileCount);
    }

    /// <summary>Length of the gzip body at the end of a stored index (it starts with the gzip magic 1F 8B 08).</summary>
    private static int GzipLength(byte[] bytes)
    {
        for (var i = 0; i < bytes.Length - 2; i++)
        {
            if (bytes[i] == 0x1F && bytes[i + 1] == 0x8B && bytes[i + 2] == 0x08)
            {
                return bytes.Length - i;
            }
        }

        throw new InvalidDataException("no gzip body");
    }

    [Fact]
    public void Clear_deletes_every_stored_index_and_old_entries_age_out()
    {
        var store = new SearchIndexStore(Path.Combine(_dir, "index"));
        for (var i = 0; i < SearchIndexStore.MaxFiles + 3; i++)
        {
            store.Save(_pdf, i, _time, new Dictionary<int, SearchablePageText> { [0] = SearchIndexTests.Text("a", 0) });
        }

        Assert.Equal(SearchIndexStore.MaxFiles, store.FileCount);
        Assert.Equal(SearchIndexStore.MaxFiles, store.Clear());
        Assert.Equal(0, store.FileCount);
        Assert.Equal(0, new SearchIndexStore(Path.Combine(_dir, "nie")).Clear());
    }
}
