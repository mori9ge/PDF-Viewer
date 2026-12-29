using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.App.Links;
using PdfViewer.Core.Links;
using PdfViewer.Core.Settings;
using PdfViewer.Core.Theming;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// M7: screenshots of every area around the document (main window with toolbar, sidebar and status bar, search popup,
/// menu, table of contents, dialogs, every settings category, print dialog) into <c>design/</c> of the output folder,
/// always with the same window size, page and zoom, so before/after pictures are comparable. The main window is also
/// rendered at 150 % and 200 % (vector content at that scale: sharpness check). Nothing is saved or printed.
/// </summary>
internal sealed partial class UiTest
{
    private static readonly string[] OneChangedFile = { "bericht.pdf" };
    private static readonly string[] ThreeChangedFiles = { "bericht.pdf", "rechnung.pdf", "vertrag.pdf" };

    private async Task DesignScenarioAsync(string folder = "design", AppearanceMode appearance = AppearanceMode.Light)
    {
        var dir = Path.Combine(_outDir, folder);
        SetAppearance(appearance);
        Directory.CreateDirectory(dir);
        var settings = Settings.SettingsService.Current;
        var sidebarBefore = settings.SidebarView;
        settings.SidebarView = SidebarView.Thumbnails;
        try
        {
            await _window.OpenFileForTestAsync(_firstPdf!);
            _window.ShowSidebar(true);
            Canvas.SetZoom(1.0);
            Canvas.GoToPage(2);
            await WaitIdleAsync();
            CaptureScaled(Root(_window), dir, "01-hauptfenster", 1.0, 1.5, 2.0);
            var problems = new List<string>();
            var toolbar = _window.ToolbarMetricsForTest;
            Log(Inv($"design: toolbar zoom field {toolbar.ZoomField:F1}, page field {toolbar.PageField:F1}, button {toolbar.Button:F1} DIP, page count \"{toolbar.PageCount}\", overflow {toolbar.Overflow}"));
            if (Math.Abs(toolbar.ZoomField - toolbar.Button) > 0.5 || Math.Abs(toolbar.PageField - toolbar.Button) > 0.5)
            {
                problems.Add("zoom/page field not as high as the buttons");
            }

            if (!toolbar.PageCount.StartsWith("von ", StringComparison.Ordinal))
            {
                problems.Add("page field without \"von N\"");
            }

            if (toolbar.Overflow)
            {
                problems.Add("toolbar entries overflow at 1000 DIP");
            }

            // Search popup with hits in the middle of a line (current hit orange, the others yellow).
            await _window.SearchForTestAsync("laboris");
            await SearchIdleAsync();
            Canvas.GoToPage(2);
            await WaitIdleAsync();
            var look = _window.SearchPopupLookForTest;
            Log(Inv($"design: search counter \"{_window.SearchCounterForTest}\", popup radius {look.Radius:F0}, shadow {look.Shadow}"));
            if (!System.Text.RegularExpressions.Regex.IsMatch(_window.SearchCounterForTest, @"^\d+ / [\d.]+\+?( …)?$") || look.Radius < 4 || !look.Shadow)
            {
                problems.Add("search popup: counter \"n / m\", rounded corners and shadow expected");
            }

            Log(problems.Count == 0 ? "design checks: ok" : "design checks: FAILED " + string.Join("; ", problems));
            CaptureScaled(Root(_window), dir, "02-suche", 1.0, 1.5);
            _window.CloseSearchForTest();
            await RenderFrameAsync();

            // The main menu (drop-down of "Menü").
            var menu = _window.OpenMainMenuForTest();
            await Task.Delay(150);
            await RenderFrameAsync();
            CaptureScaled(menu, dir, "03-menue", 1.0);
            menu.IsOpen = false;

            await CaptureSmallAreasAsync(dir);

            // Table of contents in the sidebar.
            var toc = Path.Combine(Path.GetDirectoryName(_firstPdf!)!, "toc.pdf");
            if (File.Exists(toc))
            {
                await _window.OpenFileForTestAsync(toc);
                await Session.GetOutlineAsync();
                await WaitIdleAsync();
                MainWindow.ShowOutlineCommand.Execute(null, _window);
                await RenderFrameAsync();
                _window.ExpandOutlineForTest();
                await WaitIdleAsync();
                CaptureScaled(Root(_window), dir, "04-inhaltsverzeichnis", 1.0, 1.5);
                settings.SidebarView = SidebarView.Thumbnails;
            }

            // Dialogs (off-screen, not modal).
            await CaptureDialogAsync(new PasswordDialog(new PasswordRequest("geschuetzt.pdf", PasswordPrompt.Open, Retry: true)), dir, "10-passwort");
            var newPassword = new NewPasswordDialog("bericht.pdf");
            await CaptureDialogAsync(newPassword, dir, "11-passwort-neu", d => ((NewPasswordDialog)d).TypeForTest("abc", "abd"));
            await CaptureDialogAsync(LinkOpenDialog.CreateForTest(LinkPolicy.Evaluate("https://www.example.org/handbuch/kapitel-3?seite=12"), offerDontAsk: true), dir, "12-link");
            await CaptureDialogAsync(UnsavedChangesDialog.CreateForTest(OneChangedFile), dir, "13-ungespeichert");
            await CaptureDialogAsync(UnsavedChangesDialog.CreateForTest(ThreeChangedFiles), dir, "14-ungespeichert-mehrere");
            await CaptureDialogAsync(ConfirmDialog.CreateForTest("Passwortschutz geht verloren", "„geschuetzt.pdf“ ist passwortgeschützt. Gespeichert wird ohne Passwortschutz." + "\n\nOhne Passwortschutz speichern?"), dir, "15-rueckfrage");
            await CaptureDialogAsync(MessageDialog.CreateForTest("Speichern fehlgeschlagen", "bericht.pdf\n\nDie Datei wird von einem anderen Programm verwendet.\n\nDie Datei wurde nicht verändert.", MessageKind.Error), dir, "15-meldung");
            await CaptureDialogAsync(Updates.UpdateDialog.CreateForTest("1.2.0", filesReturn: false), dir, "15b-update");
            await CaptureDialogAsync(AboutDialog.CreateForTest(), dir, "16-ueber", d =>
            {
                var about = (AboutDialog)d;
                Log($"design: about \"{about.Title}\", \"{about.VersionText.Text}\", \"{about.CopyrightText.Text}\", license links {(about.LicenseLink.IsEnabled && about.ThirdPartyLink.IsEnabled ? "enabled" : "DISABLED")}");
                Log($"design: about notices {about.NoticeTexts.Count(t => t.IsVisible && t.ActualHeight > 0)} of {about.NoticeTexts.Count} visible");
            });

            // Third-party licenses (decision 106): the texts next to the EXE, FreeType chosen.
            var licenses = LicensesWindow.CreateForTest(AppInfo.LicensesFolder);
            PlaceOffScreen(licenses);
            licenses.Show();
            await licenses.SelectForTestAsync("pdfium/freetype.txt");
            licenses.UpdateLayout();
            await RenderFrameAsync();
            CaptureScaled(Root(licenses), dir, "17-lizenzen", 1.0, 1.5);
            Log($"design: licenses {licenses.ComponentsForTest.Count} files, \"{licenses.Selected?.Component}\" shows {licenses.TextView.Text.Length} characters, folder {(licenses.FolderButton.IsEnabled ? "present" : "MISSING")}");
            licenses.Close();

            // License terms at the first start (decision 156): unticked, then ticked.
            await CaptureDialogAsync(LicenseAgreementDialog.CreateForTest(), dir, "18-lizenzbedingungen", d =>
                Log($"design: license terms \"{d.Title}\", accept {(((LicenseAgreementDialog)d).AcceptButton.IsEnabled ? "ENABLED without tick" : "disabled without tick")}"));
            await CaptureDialogAsync(LicenseAgreementDialog.CreateForTest(), dir, "19-lizenzbedingungen-zugestimmt", d =>
            {
                var agreement = (LicenseAgreementDialog)d;
                agreement.ConsentBox.IsChecked = true;
                Log($"design: license terms ticked, accept {(agreement.AcceptButton.IsEnabled ? "enabled" : "DISABLED")}");
            });

            // Settings: every category.
            var window = Settings.SettingsWindow.CreateForTest();
            PlaceOffScreen(window);
            window.Show();
            var index = 0;
            foreach (var page in Settings.SettingsWindow.PageKeysForTest)
            {
                window.SelectPageForTest(page);
                await RenderFrameAsync();
                CaptureScaled(Root(window), dir, string.Create(CultureInfo.InvariantCulture, $"2{index++}-einstellungen-{FileSafe(page)}"), 1.0);
            }

            Log($"design: settings categories {string.Join(", ", Settings.SettingsWindow.PageKeysForTest)}, size {window.ActualWidth:F0}x{window.ActualHeight:F0}");
            window.Close();

            // Print dialog with preview (same document, page and zoom as above).
            await _window.OpenFileForTestAsync(_firstPdf!);
            Canvas.SetZoom(1.0);
            Canvas.GoToPage(2);
            await WaitIdleAsync();
            var print = _window.OpenPrintDialogForTest();
            try
            {
                await print.WhenPrinterReadyAsync;
                await WaitForPreviewAsync(print);
                CaptureScaled(Root(print), dir, "30-drucken", 1.0, 1.5);
                print.SetRangeForTest("1-3, x");
                await RenderFrameAsync();
                CaptureScaled(Root(print), dir, "31-drucken-fehler", 1.0);
            }
            finally
            {
                print.Close();
            }
            ReportReadable(folder);
        }
        finally
        {
            settings.SidebarView = sidebarBefore;
            SetAppearance(AppearanceMode.Light);
        }
    }

    /// <summary>Popups, menus, tooltip, form banner, format bar, empty window (decision 162).</summary>
    private async Task CaptureSmallAreasAsync(string dir)
    {
        async Task CapturePopupAsync(FrameworkElement content, string name)
        {
            await Task.Delay(120); // fade-in
            await RenderFrameAsync();
            CaptureScaled(content, dir, name, 1.0);
        }

        await CapturePopupAsync(_window.OpenPenPopupForTest(), "40-stift");
        _window.ClosePenPopupForTest();
        foreach (var (open, name) in new (Func<ContextMenu>, string)[] { (_window.OpenHighlighterMenuForTest, "41-textmarker"), (_window.TabBarForTest.OpenAllTabsMenuForTest, "42-alle-tabs") })
        {
            var menu = open();
            await CapturePopupAsync(menu, name);
            menu.IsOpen = false;
        }

        var tip = new ToolTip { Content = "Öffnet eine Datei (Strg+O)", PlacementTarget = Canvas, IsOpen = true };
        await CapturePopupAsync(tip, "43-tooltip");
        tip.IsOpen = false;

        var progress = new Printing.PrintProgressWindow("bericht.pdf");
        await CaptureDialogAsync(progress, dir, "44-druckfortschritt");
        progress.Finish();
        await CaptureDialogAsync(new ProtectionDialog(new ProtectionPrompt("besitzer.pdf", Core.Security.ProtectionOperation.Save, new Core.Security.ProtectionState(true, false, true), OverwritesOriginal: true)), dir, "45-schutz");
        await CaptureDialogAsync(new ArchiveDialog(LossesForScreenshot), dir, "45a-pdfa-verluste");
        await CaptureDialogAsync(new ArchiveDialog(BlockedForScreenshot), dir, "45b-pdfa-bilder");

        var form = Path.Combine(Path.GetDirectoryName(_firstPdf!)!, "form.pdf");
        await _window.OpenFileForTestAsync(form);
        await WaitIdleAsync();
        Canvas.Tools.Set(Core.Annotations.ToolMode.TextBox);
        await WaitIdleAsync();
        CaptureScaled(Root(_window), dir, "46-formular", 1.0);
        Canvas.Tools.Escape();
        _window.DiscardAllTabsForTest();
        await RenderFrameAsync();
        CaptureScaled(Root(_window), dir, "47-leer", 1.0);
    }

    private async Task CaptureDialogAsync(Window dialog, string dir, string name, Action<Window>? prepare = null)
    {
        PlaceOffScreen(dialog);
        dialog.Show();
        prepare?.Invoke(dialog);
        dialog.UpdateLayout();
        await RenderFrameAsync();
        CaptureScaled(Root(dialog), dir, name, 1.0, 1.5);
        dialog.Close();
    }

    /// <summary>The root of a window's visual tree: the whole client area with its background.</summary>
    private static FrameworkElement? Root(Window window) =>
        VisualTreeHelper.GetChildrenCount(window) > 0 ? VisualTreeHelper.GetChild(window, 0) as FrameworkElement : null;

    private static void PlaceOffScreen(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -20000;
        window.Top = 0;
        window.ShowActivated = false;
    }

    private static string FileSafe(string text) =>
        new string(text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray())
            .Replace("ä", "ae", StringComparison.Ordinal).Replace("ö", "oe", StringComparison.Ordinal).Replace("ü", "ue", StringComparison.Ordinal);

    /// <summary>Renders <paramref name="element"/> at the given scales (1.0 = 100 %) and saves one PNG per scale.</summary>
    private void CaptureScaled(FrameworkElement? element, string dir, string name, params double[] scales)
    {
        if (element is null || element.ActualWidth <= 0)
        {
            Log($"design: {name} not visible");
            return;
        }

        CheckReadable(element, name);
        foreach (var scale in scales)
        {
            var w = (int)Math.Ceiling(element.ActualWidth * scale);
            var h = (int)Math.Ceiling(element.ActualHeight * scale);
            var bitmap = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                // Popups and dialog contents have no background of their own: paint the window background below.
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, element.ActualWidth, element.ActualHeight));
                var area = new Rect(0, 0, element.ActualWidth, element.ActualHeight);

                dc.DrawRectangle(new VisualBrush(element) { Viewbox = area, ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill }, null, area);
            }

            bitmap.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var file = scale == 1.0 ? name : string.Create(CultureInfo.InvariantCulture, $"{name}-{scale * 100:0}");
            using var stream = File.Create(Path.Combine(dir, file + ".png"));
            encoder.Save(stream);
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"captured design/{name} ({element.ActualWidth:F0}x{element.ActualHeight:F0} DIP, scales {string.Join("/", scales.Select(s => s.ToString("P0", CultureInfo.InvariantCulture)))})"));
    }
}
