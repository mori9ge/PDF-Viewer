using System.Text.Json;
using PdfViewer.Core.Printing;
using PdfViewer.Core.Settings;

namespace PdfViewer.Tests;

/// <summary>Phase I4: settings model, file format, migration, corrections, and the categories of the settings window.</summary>
public sealed class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "PdfViewerSettings-" + Guid.NewGuid().ToString("N"));

    public SettingsTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Defaults()
    {
        var s = new AppSettings();

        Assert.Equal(OpenTarget.NewTab, s.OpenNewDocumentsIn);
        Assert.False(s.RestoreOpenFiles);
        Assert.True(s.CheckForUpdates);
        Assert.Empty(s.LastOpenFiles);
        Assert.Equal(-1, s.LastActiveFile);
        Assert.True(s.HighlightFormFields);
        Assert.False(s.FlattenFormsOnSave);
        Assert.True(s.ConfirmBeforeOpeningLinks);
        Assert.False(s.CacheSearchIndex); // the files would contain the documents' text (decision 72)
        Assert.True(s.SmoothScrolling);
        Assert.Equal(100, s.MainScrollSpeedPercent);
        Assert.Equal(100, s.SidebarScrollSpeedPercent);
        Assert.Equal(1, s.ThumbnailSize);
        Assert.Equal(SettingsPages.General, s.SettingsPage);
        Assert.Equal(AppSettings.CurrentVersion, s.SettingsVersion);
        Assert.Equal(0, s.AcceptedLicenseTerms); // never agreed: the first start asks (decision 156)
        Assert.Empty(s.Normalize()); // the defaults are valid
    }

    [Fact]
    public void Accepted_license_terms_survive_the_file_and_a_reset()
    {
        // Decision 156: the consent is kept per user, a file without the key (older versions) means "never agreed", a
        // negative value is corrected, a higher one (a newer build) stays, and no settings page resets it.
        var s = new AppSettings { AcceptedLicenseTerms = 3 };
        Assert.Equal(3, SettingsStore.Deserialize(SettingsStore.Serialize(s)).AcceptedLicenseTerms);
        Assert.Equal(0, SettingsStore.Deserialize("""{ "SettingsVersion": 3, "RestoreOpenFiles": true }""").AcceptedLicenseTerms);

        var negative = SettingsStore.Deserialize("""{ "SettingsVersion": 3, "AcceptedLicenseTerms": -4 }""");
        Assert.Equal(0, negative.AcceptedLicenseTerms);
        var bad = new AppSettings { AcceptedLicenseTerms = -1 };
        Assert.Equal(new[] { nameof(AppSettings.AcceptedLicenseTerms) }, bad.Normalize());
        Assert.Equal(0, bad.AcceptedLicenseTerms);

        foreach (var page in SettingsPages.All)
        {
            s.ResetPage(page);
        }

        Assert.Equal(3, s.AcceptedLicenseTerms);
        s.PrepareForSave(_ => false);
        Assert.Equal(3, s.AcceptedLicenseTerms);
    }

    [Fact]
    public void Roundtrip_keeps_every_value()
    {
        var s = new AppSettings
        {
            OpenNewDocumentsIn = OpenTarget.NewWindow,
            RestoreOpenFiles = true,
            LastOpenFiles = new List<string> { @"C:\a.pdf", @"D:\b c\ü.pdf" },
            LastActiveFile = 1,
            MainScrollSpeedPercent = 75,
            SidebarScrollSpeedPercent = 250,
            SmoothScrolling = false,
            HighlightFormFields = false,
            FlattenFormsOnSave = true,
            ConfirmBeforeOpeningLinks = false,
            CheckForUpdates = false,
            CacheSearchIndex = true,
            ThumbnailSize = 2,
            SettingsPage = SettingsPages.Display,
            WindowLeft = 120,
            WindowTop = -30,
            WindowWidth = 900,
            WindowHeight = 700,
            WindowMaximized = true,
            PrintScale = PrintScaleMode.Custom,
            PrintCustomScalePercent = 85,
            PrintQualityDpi = 600,
            PrintPagesPerSheet = 4,
        };
        s.PrinterPreferences["Drucker A"] = new PrinterPreferences { Paper = "A4", Duplex = PrintDuplex.ShortEdge, Color = false };

        var json = SettingsStore.Serialize(s);
        var back = SettingsStore.Deserialize(json);

        Assert.Equal(json, SettingsStore.Serialize(back));
        Assert.Equal(OpenTarget.NewWindow, back.OpenNewDocumentsIn);
        Assert.Equal(new[] { @"C:\a.pdf", @"D:\b c\ü.pdf" }, back.LastOpenFiles);
        Assert.False(back.ConfirmBeforeOpeningLinks);
        Assert.True(back.CacheSearchIndex);
        Assert.False(back.CheckForUpdates);
        Assert.Equal(PrintDuplex.ShortEdge, back.PrinterPreferences["drucker a"].Duplex); // printer names ignore case
    }

    [Fact]
    public void File_written_before_the_redesign_keeps_every_value()
    {
        // M7 changed the settings window (categories, switches), not the file: a file of the version before keeps every
        // value, the last chosen category included, and is written back with the same keys.
        const string before = """
            {
              "SettingsVersion": 3,
              "OpenNewDocumentsIn": 1,
              "MainScrollSpeedPercent": 75,
              "SidebarScrollSpeedPercent": 250,
              "SmoothScrolling": false,
              "HighlightFormFields": false,
              "ThumbnailSize": 2,
              "FlattenFormsOnSave": true,
              "ConfirmBeforeOpeningLinks": false,
              "RestoreOpenFiles": true,
              "CacheSearchIndex": true,
              "LastOpenFiles": [ "C:\\a.pdf" ],
              "LastActiveFile": 0,
              "SidebarVisible": false,
              "SidebarWidth": 260,
              "SidebarView": 1,
              "SettingsPage": "Allgemein"
            }
            """;
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, before);

        var s = new SettingsStore(path).Load();

        Assert.Empty(s.Normalize());
        Assert.Equal(OpenTarget.NewWindow, s.OpenNewDocumentsIn);
        Assert.Equal(75, s.MainScrollSpeedPercent);
        Assert.Equal(250, s.SidebarScrollSpeedPercent);
        Assert.False(s.SmoothScrolling);
        Assert.False(s.HighlightFormFields);
        Assert.Equal(2, s.ThumbnailSize);
        Assert.True(s.FlattenFormsOnSave);
        Assert.False(s.ConfirmBeforeOpeningLinks);
        Assert.True(s.RestoreOpenFiles);
        Assert.True(s.CacheSearchIndex);
        Assert.Equal(new[] { @"C:\a.pdf" }, s.LastOpenFiles);
        Assert.False(s.SidebarVisible);
        Assert.Equal(260, s.SidebarWidth);
        Assert.Equal(SidebarView.Outline, s.SidebarView);
        Assert.Equal(SettingsPages.General, s.SettingsPage);

        Assert.True(new SettingsStore(path).Save(s));
        var written = JsonElement.Parse(File.ReadAllText(path));
        foreach (var key in JsonElement.Parse(before).EnumerateObject())
        {
            Assert.True(written.TryGetProperty(key.Name, out var value), key.Name);
            Assert.Equal(JsonSerializer.Serialize(key.Value), JsonSerializer.Serialize(value)); // compact: same value, any layout
        }
    }

    [Fact]
    public void Window_position_not_known_yet_survives_the_file()
    {
        var back = SettingsStore.Deserialize(SettingsStore.Serialize(new AppSettings()));
        Assert.True(double.IsNaN(back.WindowLeft));
        Assert.True(double.IsNaN(back.WindowTop));
    }

    [Fact]
    public void Old_file_without_the_new_keys_is_migrated()
    {
        // As written by the version before tabs (no SettingsVersion, no tab or window keys).
        const string old = """
            {
              "SidebarVisible": false,
              "SidebarWidth": 240,
              "ThumbnailSize": 0,
              "MainScrollSpeedPercent": 60,
              "SidebarScrollSpeedPercent": 140,
              "SmoothScrolling": false,
              "HighlightColor": "#7FE07F",
              "HighlightFormFields": false,
              "FlattenFormsOnSave": true,
              "PrintPrinter": "Microsoft Print to PDF",
              "PrintScale": 1,
              "PrinterPreferences": { "Microsoft Print to PDF": { "Paper": "A4", "Duplex": 0, "Color": true } }
            }
            """;

        var s = SettingsStore.Deserialize(old);

        Assert.Equal(AppSettings.CurrentVersion, s.SettingsVersion);
        Assert.False(s.SidebarVisible);
        Assert.Equal(240, s.SidebarWidth);
        Assert.Equal(0, s.ThumbnailSize);
        Assert.Equal(60, s.MainScrollSpeedPercent);
        Assert.False(s.SmoothScrolling);
        Assert.Equal("#7FE07F", s.HighlightColor);
        Assert.False(s.HighlightFormFields);
        Assert.True(s.FlattenFormsOnSave);
        Assert.Equal("Microsoft Print to PDF", s.PrintPrinter);
        Assert.Equal("A4", s.PrinterPreferences["microsoft print to pdf"].Paper);

        // New keys: defaults.
        Assert.Equal(OpenTarget.NewTab, s.OpenNewDocumentsIn);
        Assert.False(s.RestoreOpenFiles);
        Assert.Empty(s.LastOpenFiles);
        Assert.Equal(SettingsPages.General, s.SettingsPage);
        Assert.True(double.IsNaN(s.WindowLeft));
        Assert.True(s.ConfirmBeforeOpeningLinks);
    }

    [Fact]
    public void Version_2_file_gets_the_link_confirmation_switched_on()
    {
        // As written before links existed (J4.5): no key, or a stray hand-edited one.
        var withoutKey = SettingsStore.Deserialize("""{ "SettingsVersion": 2, "FlattenFormsOnSave": true }""");
        Assert.True(withoutKey.ConfirmBeforeOpeningLinks);
        Assert.True(withoutKey.FlattenFormsOnSave);
        Assert.Equal(3, withoutKey.SettingsVersion);

        var stray = SettingsStore.Deserialize("""{ "SettingsVersion": 2, "ConfirmBeforeOpeningLinks": false }""");
        Assert.True(stray.ConfirmBeforeOpeningLinks);
    }

    [Fact]
    public void Version_3_file_keeps_dont_ask_again_and_switching_on_again_is_stored()
    {
        var s = SettingsStore.Deserialize("""{ "SettingsVersion": 3, "ConfirmBeforeOpeningLinks": false }""");
        Assert.False(s.ConfirmBeforeOpeningLinks);
        Assert.Contains("\"ConfirmBeforeOpeningLinks\": false", SettingsStore.Serialize(s), StringComparison.Ordinal);

        // Switched on again (settings window): stored and read back as on, so the dialog appears again.
        s.ConfirmBeforeOpeningLinks = true;
        var store = new SettingsStore(Path.Combine(_dir, "links.json"));
        Assert.True(store.Save(s));
        Assert.True(store.Load().ConfirmBeforeOpeningLinks);
        Assert.Empty(s.Normalize());
    }

    [Fact]
    public void Invalid_values_are_corrected()
    {
        const string bad = """
            {
              "SettingsVersion": 2,
              "OpenNewDocumentsIn": 7,
              "MainScrollSpeedPercent": 1000,
              "SidebarScrollSpeedPercent": -5,
              "ThumbnailSize": 9,
              "SidebarView": 5,
              "SidebarWidth": 5,
              "HighlightColor": "red",
              "CommentAuthor": "  Max\n Beispiel ",
              "PenColor": "#12345",
              "PenWidth": 0,
              "PenOpacity": 3,
              "TextBoxFontSize": 500,
              "TextBoxAlignment": 4,
              "LastOpenFiles": [ "C:\\a.pdf", "", "  " ],
              "LastActiveFile": 5,
              "SettingsPage": "Unbekannt",
              "WindowWidth": 10,
              "WindowHeight": "NaN",
              "PrintScale": 42,
              "PrintOrientation": -1,
              "PrintCustomScalePercent": 9999,
              "PrintQualityDpi": 450,
              "PrintPagesPerSheet": 3,
              "PrinterPreferences": { "X": { "Duplex": 9 } }
            }
            """;

        var s = SettingsStore.Deserialize(bad);

        Assert.Equal(OpenTarget.NewTab, s.OpenNewDocumentsIn);
        Assert.Equal(300, s.MainScrollSpeedPercent);
        Assert.Equal(25, s.SidebarScrollSpeedPercent);
        Assert.Equal(2, s.ThumbnailSize);
        Assert.Equal(SidebarView.Thumbnails, s.SidebarView);
        Assert.Equal(AppSettings.MinSidebarWidth, s.SidebarWidth);
        Assert.Equal(new AppSettings().HighlightColor, s.HighlightColor);
        Assert.Equal("Max Beispiel", s.CommentAuthor);
        Assert.Equal(new AppSettings().PenColor, s.PenColor);
        Assert.Equal(0.5, s.PenWidth);
        Assert.Equal(1, s.PenOpacity);
        Assert.Equal(96, s.TextBoxFontSize);
        Assert.Equal(0, s.TextBoxAlignment);
        Assert.Equal(new[] { @"C:\a.pdf" }, s.LastOpenFiles);
        Assert.Equal(0, s.LastActiveFile);
        Assert.Equal(SettingsPages.General, s.SettingsPage);
        Assert.Equal(new AppSettings().WindowWidth, s.WindowWidth);
        Assert.Equal(new AppSettings().WindowHeight, s.WindowHeight);
        Assert.Equal(PrintScaleMode.Fit, s.PrintScale);
        Assert.Equal(PrintOrientation.Auto, s.PrintOrientation);
        Assert.Equal(400, s.PrintCustomScalePercent);
        Assert.Equal(300, s.PrintQualityDpi);
        Assert.Equal(1, s.PrintPagesPerSheet);
        Assert.Equal(PrintDuplex.None, s.PrinterPreferences["x"].Duplex);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ nicht json")]
    [InlineData("[1, 2, 3]")]
    [InlineData("null")]
    [InlineData("{ \"SmoothScrolling\": \"ja\" }")]
    public void Damaged_file_gives_the_defaults(string json)
    {
        var s = SettingsStore.Deserialize(json);
        Assert.Equal(SettingsStore.Serialize(new AppSettings()), SettingsStore.Serialize(s));
    }

    [Fact]
    public void The_sidebar_view_defaults_to_thumbnails_and_round_trips()
    {
        Assert.Equal(SidebarView.Thumbnails, new AppSettings().SidebarView);
        var back = SettingsStore.Deserialize(SettingsStore.Serialize(new AppSettings { SidebarView = SidebarView.Outline }));
        Assert.Equal(SidebarView.Outline, back.SidebarView);
        Assert.Empty(back.Normalize());
    }

    [Fact]
    public void Store_writes_and_reads_back_and_missing_file_gives_defaults()
    {
        var store = new SettingsStore(Path.Combine(_dir, "sub", "settings.json"));
        Assert.Equal(OpenTarget.NewTab, store.Load().OpenNewDocumentsIn);

        Assert.True(store.Save(new AppSettings { OpenNewDocumentsIn = OpenTarget.NewWindow, RestoreOpenFiles = true }));
        var loaded = store.Load();

        Assert.Equal(OpenTarget.NewWindow, loaded.OpenNewDocumentsIn);
        Assert.True(loaded.RestoreOpenFiles);
        Assert.Single(Directory.GetFiles(Path.Combine(_dir, "sub"))); // no temporary file left
    }

    [Fact]
    public void Store_ignores_a_settings_file_over_one_megabyte()
    {
        // Decision 110: a damaged or made-up file of any size is never read at the start.
        var path = Path.Combine(_dir, "settings.json");
        var store = new SettingsStore(path);
        Assert.True(store.Save(new AppSettings { MainScrollSpeedPercent = 175 }));
        Assert.Equal(175, store.Load().MainScrollSpeedPercent);

        using (var file = new FileStream(path, FileMode.Append))
        {
            file.SetLength(SettingsStore.MaxFileBytes + 1); // trailing zeros: never parsed
        }

        Assert.Equal(new AppSettings().MainScrollSpeedPercent, store.Load().MainScrollSpeedPercent);
        Assert.True(store.Save(new AppSettings { MainScrollSpeedPercent = 150 })); // the next save replaces it
        Assert.Equal(150, store.Load().MainScrollSpeedPercent);
        Assert.True(new FileInfo(path).Length < 10_000);
    }

    [Fact]
    public void LastOpenFiles_are_limited_to_one_hundred()
    {
        var s = new AppSettings
        {
            LastOpenFiles = Enumerable.Range(0, 5000).Select(i => $@"C:\d\{i}.pdf").ToList(),
            LastActiveFile = 150,
        };

        var fixes = s.Normalize();

        Assert.Equal(AppSettings.MaxLastOpenFiles, s.LastOpenFiles.Count);
        Assert.Equal(@"C:\d\0.pdf", s.LastOpenFiles[0]);
        Assert.Equal(@"C:\d\99.pdf", s.LastOpenFiles[^1]);
        Assert.Contains(nameof(AppSettings.LastOpenFiles), fixes);
        Assert.Equal(0, s.LastActiveFile);

        var exactly = new AppSettings { LastOpenFiles = Enumerable.Range(0, 100).Select(i => $@"C:\{i}.pdf").ToList(), LastActiveFile = 99 };
        Assert.Empty(exactly.Normalize());
        Assert.Equal(100, exactly.LastOpenFiles.Count);
    }

    [Fact]
    public void Several_writers_at_once_leave_a_valid_file_from_one_of_them()
    {
        var path = Path.Combine(_dir, "settings.json");
        var writers = Enumerable.Range(0, 6).Select(i => (Store: new SettingsStore(path), Settings: new AppSettings { MainScrollSpeedPercent = 50 + (i * 25) })).ToList();

        Parallel.ForEach(writers, w =>
        {
            for (var round = 0; round < 5; round++)
            {
                w.Store.Save(w.Settings);
            }
        });

        using var parsed = JsonDocument.Parse(File.ReadAllText(path)); // never damaged
        var speed = new SettingsStore(path).Load().MainScrollSpeedPercent;
        Assert.Contains(speed, writers.Select(w => w.Settings.MainScrollSpeedPercent));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public void Reset_of_a_category_resets_only_its_settings()
    {
        var s = new AppSettings
        {
            OpenNewDocumentsIn = OpenTarget.NewWindow,
            MainScrollSpeedPercent = 40,
            SidebarScrollSpeedPercent = 40,
            SmoothScrolling = false,
            HighlightFormFields = false,
            ThumbnailSize = 0,
            FlattenFormsOnSave = true,
            RestoreOpenFiles = true,
            ConfirmBeforeOpeningLinks = false,
            CacheSearchIndex = true,
            HighlightColor = "#112233",
        };

        s.ResetPage(SettingsPages.Display);
        Assert.Equal(OpenTarget.NewTab, s.OpenNewDocumentsIn);
        Assert.Equal(100, s.MainScrollSpeedPercent);
        Assert.Equal(100, s.SidebarScrollSpeedPercent);
        Assert.True(s.SmoothScrolling);
        Assert.True(s.HighlightFormFields);
        Assert.Equal(1, s.ThumbnailSize);
        Assert.True(s.FlattenFormsOnSave); // general stays
        Assert.True(s.RestoreOpenFiles);
        Assert.False(s.ConfirmBeforeOpeningLinks);
        Assert.True(s.CacheSearchIndex);

        // M7: "Suche" and "Links" are categories of their own.
        s.ResetPage(SettingsPages.General);
        Assert.False(s.FlattenFormsOnSave);
        Assert.False(s.RestoreOpenFiles);
        Assert.False(s.ConfirmBeforeOpeningLinks); // links stay
        Assert.True(s.CacheSearchIndex); // search stays

        s.ResetPage(SettingsPages.Search);
        Assert.False(s.CacheSearchIndex);
        Assert.False(s.ConfirmBeforeOpeningLinks);

        s.ResetPage(SettingsPages.Links);
        Assert.True(s.ConfirmBeforeOpeningLinks);
        Assert.Equal("#112233", s.HighlightColor); // not part of the settings window
    }

    // ---------------------------------------------------------------- categories of the settings window

    [Fact]
    public void Page_selection_starts_with_the_remembered_page()
    {
        Assert.Equal(SettingsPages.Display, new SettingsPageSelection(SettingsPages.All, SettingsPages.Display).Current);
        Assert.Equal(SettingsPages.General, new SettingsPageSelection(SettingsPages.All, "Entfernt").Current);
        Assert.Equal(SettingsPages.General, new SettingsPageSelection(SettingsPages.All, null).Current);
        Assert.Throws<ArgumentException>(() => new SettingsPageSelection(Array.Empty<string>(), null));
    }

    [Fact]
    public void Page_selection_by_key_and_arrows_without_wrapping()
    {
        var pages = new[] { "A", "B", "C" };
        var selection = new SettingsPageSelection(pages, "B");
        var changes = 0;
        selection.Changed += (_, _) => changes++;

        selection.Next();
        Assert.Equal("C", selection.Current);
        selection.Next(); // last stays
        Assert.Equal("C", selection.Current);
        selection.First();
        Assert.Equal("A", selection.Current);
        selection.Previous(); // first stays
        Assert.Equal("A", selection.Current);
        Assert.False(selection.Select("X"));
        Assert.True(selection.Select("C"));
        selection.Last();
        Assert.Equal(3, changes); // C, A, C
        Assert.Equal(2, selection.Index);
    }

    [Fact]
    public void All_categories_are_known_to_the_settings()
    {
        Assert.Equal(new[] { "Allgemein", "Anzeige", "Suche", "Links" }, SettingsPages.All);
        foreach (var page in SettingsPages.All)
        {
            var s = new AppSettings { SettingsPage = page };
            Assert.Empty(s.Normalize());
        }
    }

    /// <summary>The name goes into files that are passed on: only what the user has entered, never a name of the computer (decision 185).</summary>
    [Fact]
    public void Comments_have_no_name_until_the_user_enters_one()
    {
        Assert.Equal(string.Empty, new AppSettings().CommentAuthor);
        Assert.Equal(string.Empty, SettingsStore.Deserialize("""{ "SettingsVersion": 3, "CommentAuthor": null }""").CommentAuthor);
        var s = SettingsStore.Deserialize("""{ "SettingsVersion": 3, "CommentAuthor": "Max Beispiel" }""");
        Assert.Equal("Max Beispiel", s.CommentAuthor);
        s.ResetPage(SettingsPages.General);
        Assert.Equal(string.Empty, s.CommentAuthor);
    }
}
