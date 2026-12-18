using System.IO;
using System.Windows;
using PdfViewer.App.Settings;
using PdfViewer.Core.Settings;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Opening behavior (phase I5): "Neuem Tab" / "Neuem Fenster" with one and several files, empty window, drop onto the tab
/// bar, the same file in two windows (independent sessions), new window offset, and restoring the files of the last
/// window. Settings are changed in memory only (the UI test never writes them).
/// </summary>
internal sealed partial class UiTest
{
    private async Task WindowsScenarioAsync()
    {
        var settings = SettingsService.Current;
        var saved = (settings.OpenNewDocumentsIn, settings.LastOpenFiles, settings.LastActiveFile);
        var dir = Path.GetDirectoryName(_firstPdf!)!;
        var rotated = Path.Combine(dir, "rotated.pdf");
        var form = Path.Combine(dir, "form.pdf");
        try
        {
            // Empty window and "Neuem Fenster": the files open here anyway.
            settings.OpenNewDocumentsIn = OpenTarget.NewWindow;
            _window.DiscardAllTabsForTest();
            await _window.OpenFilesAsync(new[] { _firstPdf! });
            await WaitIdleAsync();
            Log($"windows: empty window + new-window setting: {WindowCount()} window(s), tabs here {_window.TabsManager.Count}");

            // A document is open: several files go into ONE new window, as tabs; the new window is offset.
            await _window.OpenFilesAsync(new[] { rotated, form });
            await RenderFrameAsync();
            var second = Application.Current.Windows.OfType<MainWindow>().First(w => w != _window);
            await WaitForTabsAsync(second, 2);
            Log($"windows: 2 files with new-window setting: {WindowCount()} windows, new window tabs {string.Join(",", second.TabsManager.Tabs.Select(t => t.DisplayName))}, " +
                $"active \"{second.TabsManager.ActiveTab?.DisplayName}\", offset {second.Left - _window.Left:F0}/{second.Top - _window.Top:F0}, tabs here {_window.TabsManager.Count}");

            // A file dropped onto the tab bar always becomes a tab of that window.
            await _window.OpenFilesAsync(new[] { form }, insertIndex: 0, forceTab: true);
            Log($"windows: drop onto the tab bar: tabs here {string.Join(",", _window.TabsManager.Tabs.Select(t => t.DisplayName))}, windows {WindowCount()}");

            // The same file in two windows: two independent sessions.
            var formHere = _window.TabsManager.Find(form)!.Session!;
            var formThere = second.TabsManager.Find(form)!.Session!;
            formThere.Model.Rotate(FirstPage, 90);
            Log($"windows: same file in two windows: same session {ReferenceEquals(formHere, formThere)}, shared source ids {formHere.SourceIds.Intersect(formThere.SourceIds).Count()}, " +
                $"rotated there dirty {formThere.IsDirty} / here dirty {formHere.IsDirty}, rotation here {formHere.Model[0].Rotation}");
            second.DiscardAllTabsForTest();
            second.Close();
            await RenderFrameAsync();
            Log($"windows: second window closed: {WindowCount()} window(s), its sessions disposed {formThere.IsDisposed}");

            // "Neuem Tab": several files as tabs here, the last one active; a duplicate activates the open tab.
            settings.OpenNewDocumentsIn = OpenTarget.NewTab;
            await _window.OpenFilesAsync(new[] { rotated, _firstPdf! });
            Log($"windows: new-tab setting: tabs {string.Join(",", _window.TabsManager.Tabs.Select(t => t.DisplayName))}, active \"{_window.TabsManager.ActiveTab?.DisplayName}\", windows {WindowCount()}");

            // Restoring the files of the last window: order and active tab; a missing file is skipped.
            settings.LastOpenFiles = new List<string> { form, Path.Combine(dir, "gibt-es-nicht.pdf"), rotated };
            settings.LastActiveFile = 2;
            var restored = _window.OpenNewWindow();
            restored.RestoreLastFiles();
            await WaitForTabsAsync(restored, 2);
            Log($"windows: restore last files: tabs {string.Join(",", restored.TabsManager.Tabs.Select(t => t.DisplayName))}, active \"{restored.TabsManager.ActiveTab?.DisplayName}\"");
            restored.DiscardAllTabsForTest();
            restored.Close();
            await RenderFrameAsync();
        }
        finally
        {
            (settings.OpenNewDocumentsIn, settings.LastOpenFiles, settings.LastActiveFile) = saved;
        }
    }

    private static int WindowCount() => Application.Current.Windows.OfType<MainWindow>().Count();

    private static async Task WaitForTabsAsync(MainWindow window, int count)
    {
        for (var i = 0; i < 100 && window.TabsManager.Sessions.Count() < count; i++)
        {
            await Task.Delay(30);
        }
    }
}
