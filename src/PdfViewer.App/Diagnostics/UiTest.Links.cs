using System.IO;
using System.Windows;
using System.Windows.Input;
using PdfViewer.App.Links;
using PdfViewer.App.Settings;
using PdfViewer.Core.Links;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Links (phase J4) on <c>samples/links.pdf</c> (New-SamplePdfs.ps1): which links react (hand, tooltip), click versus
/// drag, the confirmation rules with a recorded answer (no modal dialog, no browser: launcher and dialog are replaced),
/// "Nicht mehr fragen" only after "Öffnen", refused links, the drawing modes, zoom, a rotated page with CropBox, a
/// rotation of the page, internal links with Alt+Left, and a tab switch. The settings are changed in memory only and
/// restored.
/// </summary>
internal sealed partial class UiTest
{
    private static readonly int[] LinkRotatedPage = { 2 };

    private static readonly Core.Annotations.ToolMode[] DrawingModes =
    {
        Core.Annotations.ToolMode.Highlighter, Core.Annotations.ToolMode.Pen, Core.Annotations.ToolMode.Eraser, Core.Annotations.ToolMode.TextBox,
    };

    /// <summary>Records what the window would have opened.</summary>
    private sealed class RecordingLauncher : ILinkLauncher
    {
        public List<string> Opened { get; } = new();

        public string? Open(LinkCheck check)
        {
            Opened.Add(check.Address!);
            return null;
        }
    }

    private async Task LinksScenarioAsync()
    {
        var path = Path.Combine(Path.GetDirectoryName(_firstPdf!)!, "links.pdf");
        if (!File.Exists(path))
        {
            Log("links: links.pdf missing (run samples/New-SamplePdfs.ps1), scenario skipped");
            return;
        }

        var settings = SettingsService.Current;
        var confirmBefore = settings.ConfirmBeforeOpeningLinks;
        var launcherBefore = _window.LinkLauncher;
        var launcher = new RecordingLauncher();
        var asked = new List<(string Address, bool OfferDontAsk)>();
        var answer = new LinkDialogAnswer(false, false);
        _window.LinkLauncher = launcher;
        _window.AskLink = (check, offer) =>
        {
            asked.Add((check.Address!, offer));
            return answer;
        };

        try
        {
            settings.ConfirmBeforeOpeningLinks = true;
            await _window.OpenFileForTestAsync(path);
            Canvas.SetZoom(1.0);
            Canvas.GoToPage(0);
            await WaitIdleAsync();
            var links = await Canvas.LinksOfPageForTestAsync(0);
            Log($"links: page 1 has {links.Count} links: {string.Join(", ", links.Items.Select(l => $"{l.Kind}/{l.Origin} '{l.Target}' open={l.CanOpen}"))}");

            // Hand and tooltip only where a click would do something.
            foreach (var link in links.Items)
            {
                var p = Canvas.LinkCenterForTest(0, link);
                var hand = Canvas.CursorAtForTest(p) == Cursors.Hand;
                Log($"links: '{link.Target ?? link.Destination?.ToString()}' hit {Canvas.LinkAtForTest(p) == link}, hand {hand} (expected {link.CanOpen})");
            }

            var http = links.Items.First(l => l.Target == "http://example.com/http-link");
            var httpPoint = Canvas.LinkCenterForTest(0, http);
            Canvas.CursorAtForTest(httpPoint);
            Canvas.OpenLinkTipForTest();
            Log($"links: tooltip \"{Canvas.LinkTipForTest}\"");
            CaptureWindow("90-link-tooltip");
            Canvas.HideLinkTipForTest();

            // Click with the question on: "Abbrechen" with the box checked changes nothing and opens nothing.
            answer = new LinkDialogAnswer(false, true);
            await ClickLinkAsync(httpPoint);
            Log($"links: cancel+box: asked {asked.Count} (offer box {asked.LastOrDefault().OfferDontAsk}), opened {launcher.Opened.Count}, setting {settings.ConfirmBeforeOpeningLinks}");

            // "Öffnen" without the box: opened, still asking.
            answer = new LinkDialogAnswer(true, false);
            await ClickLinkAsync(httpPoint);
            Log($"links: open: opened \"{launcher.Opened.LastOrDefault()}\", setting {settings.ConfirmBeforeOpeningLinks}");

            // "Öffnen" with "Nicht mehr fragen": the next link opens without the dialog.
            answer = new LinkDialogAnswer(true, true);
            await ClickLinkAsync(httpPoint);
            var askedBefore = asked.Count;
            var https = links.Items.First(l => l.Target == "HTTPS://Example.com/Secure?x=1&y=2");
            await ClickLinkAsync(Canvas.LinkCenterForTest(0, https));
            Log($"links: dont-ask: setting {settings.ConfirmBeforeOpeningLinks}, asked again {asked.Count - askedBefore}, opened \"{launcher.Opened.LastOrDefault()}\"");

            // A completed "www." address asks even now; switched on again, every link asks again.
            var www = links.Items.First(l => l.Origin == PageLinkOrigin.Text && l.Target!.StartsWith("www.", StringComparison.Ordinal));
            answer = new LinkDialogAnswer(false, false);
            askedBefore = asked.Count;
            await ClickLinkAsync(Canvas.LinkCenterForTest(0, www));
            Log($"links: www with question off: asked {asked.Count - askedBefore} \"{asked.LastOrDefault().Address}\" (offer box {asked.LastOrDefault().OfferDontAsk})");
            settings.ConfirmBeforeOpeningLinks = true;
            SettingsService.NotifyChanged();
            askedBefore = asked.Count;
            await ClickLinkAsync(httpPoint);
            Log($"links: switched on again: asked {asked.Count - askedBefore}");

            // Refused links: no dialog, nothing opened, the short status message.
            var opened = launcher.Opened.Count;
            askedBefore = asked.Count;
            foreach (var refused in links.Items.Where(l => !l.CanOpen))
            {
                await ClickLinkAsync(Canvas.LinkCenterForTest(0, refused));
            }

            Log($"links: refused clicks: asked {asked.Count - askedBefore}, opened {launcher.Opened.Count - opened}, status \"{_window.StatusForTest}\"");

            // Dragging from the link selects text and opens nothing.
            askedBefore = asked.Count;
            var start = Canvas.PageToViewPoint(0, new Core.PointD(http.Rects[0].Left + 4, http.Rects[0].Center.Y));
            Canvas.ToolPress(start, 1);
            Canvas.HandlePress(start, 1, shift: false);
            Canvas.HandleMove(new Point(start.X + 40, start.Y));
            Canvas.HandleMove(new Point(start.X + 60, start.Y + 1));
            Canvas.HandleRelease();
            Canvas.ToolRelease(new Point(start.X + 60, start.Y + 1));
            await Task.Delay(50);
            Log($"links: drag from a link: asked {asked.Count - askedBefore}, selection \"{Shorten(await SelectedTextAsync())}\"");
            Canvas.Selection.Clear();

            // Drawing modes: links are switched off.
            foreach (var mode in DrawingModes)
            {
                Canvas.Tools.Set(mode);
                Log($"links: mode {mode}: link hit {Canvas.LinkAtForTest(httpPoint) is not null}, hand {Canvas.CursorAtForTest(httpPoint) == Cursors.Hand}");
            }

            Canvas.Tools.Set(Core.Annotations.ToolMode.Select);

            // Zoom: the same link under the pointer at 250 %.
            Canvas.SetZoom(2.5);
            await WaitIdleAsync();
            Canvas.ScrollIntoViewForTest(0, http.Bounds);
            await RenderFrameAsync();
            Log($"links: 250 %: hit {Canvas.LinkAtForTest(Canvas.LinkCenterForTest(0, http)) == http}");
            Canvas.SetZoom(1.0);

            // Rotated page with CropBox (page 3), then rotated by the user.
            Canvas.GoToPage(2);
            await WaitIdleAsync();
            var rotated = (await Canvas.LinksOfPageForTestAsync(2)).Items.Single();
            Log($"links: rotated page: hit {Canvas.LinkAtForTest(Canvas.LinkCenterForTest(2, rotated)) == rotated}, hand {Canvas.CursorAtForTest(Canvas.LinkCenterForTest(2, rotated)) == Cursors.Hand}");
            Session.Model.Rotate(LinkRotatedPage, 90);
            await WaitIdleAsync();
            Canvas.GoToPage(2);
            await WaitIdleAsync();
            Log($"links: page rotated by the user: hit {Canvas.LinkAtForTest(Canvas.LinkCenterForTest(2, rotated)) == rotated}");
            CaptureWindow("91-link-rotated-page");
            Session.Model.Undo();
            await WaitIdleAsync();

            // Internal link: jump to page 2 without a question, Alt+Left returns.
            Canvas.GoToPage(0);
            await WaitIdleAsync();
            var internalLink = links.Items.First(l => l.Kind == PageLinkKind.Internal);
            askedBefore = asked.Count;
            var before = Canvas.CurrentPage;
            await Canvas.FollowInternalLinkAsync(0, internalLink);
            await RenderFrameAsync();
            var afterJump = Canvas.CurrentPage;
            var back = _window.HandleLinkNavigationKey(Key.Left);
            await RenderFrameAsync();
            Log($"links: internal: page {before + 1} -> {afterJump + 1}, asked {asked.Count - askedBefore}, Alt+Left {back} -> page {Canvas.CurrentPage + 1}, Alt+Right {_window.HandleLinkNavigationKey(Key.Right)} -> page {Canvas.CurrentPage + 1}");

            // Another tab and back: the links of this document still react.
            await _window.OpenFilesAsync(new[] { _firstPdf! }, forceTab: true);
            await WaitIdleAsync();
            _window.HandleTabShortcut(Key.Tab, ModifierKeys.Control);
            await WaitIdleAsync();
            Canvas.GoToPage(0);
            await WaitIdleAsync();
            await Canvas.LinksOfPageForTestAsync(0);
            Log($"links: after a tab switch: hit {Canvas.LinkAtForTest(Canvas.LinkCenterForTest(0, http))?.Target}");
        }
        finally
        {
            settings.ConfirmBeforeOpeningLinks = confirmBefore;
            _window.LinkLauncher = launcherBefore;
            _window.AskLink = null;
        }
    }

    /// <summary>A click on a link through the mouse path; the posted activation runs before this returns.</summary>
    private async Task ClickLinkAsync(Point p)
    {
        ClickForTest(p);
        await Task.Delay(30);
        await RenderFrameAsync();
    }
}
