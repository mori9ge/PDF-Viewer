using System.IO;
using System.Text;
using PdfViewer.App.Documents;
using PdfViewer.App.Settings;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Settings;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Phase R (decisions 120, 121): what the program keeps about opened files, in a real second window with a normal and a
/// password-protected tab. "Zuletzt geöffnete Dateien wieder öffnen" off: nothing is remembered and a settings file
/// written then holds no path (also none an earlier version left). On: a window that is not the last one changes
/// nothing; the last one remembers its files without the protected one. The log of this run never names the protected
/// file nor contains the password. Settings are changed in memory and written only to a file in the output folder.
/// </summary>
internal sealed partial class UiTest
{
    private async Task PrivacyScenarioAsync()
    {
        var settings = SettingsService.Current;
        var saved = (settings.RestoreOpenFiles, settings.LastOpenFiles, settings.LastActiveFile);
        var folder = Path.Combine(_outDir, "privacy");
        Directory.CreateDirectory(folder);
        var dir = Path.GetDirectoryName(_firstPdf!)!;
        var plainPath = Path.Combine(dir, "rotated.pdf");
        if (!File.Exists(plainPath))
        {
            plainPath = _firstPdf!;
        }

        var source = Path.Combine(dir, "links.pdf");
        var plain = PlainCopy(File.Exists(source) ? source : _firstPdf!, out var pageCount);
        var secret = Path.Combine(folder, "vertraulich-privacy.pdf");
        File.WriteAllBytes(secret, DocumentSaver.Protect(plain, TestPassword, pageCount, CancellationToken.None));
        var store = new SettingsStore(Path.Combine(folder, "settings.json"));

        var window = _window.OpenNewWindow();
        window.AskPassword = _ => TestPassword;
        try
        {
            await window.OpenFilesHereAsync(new[] { plainPath, secret });
            await WaitForTabsAsync(window, 2);
            await WaitIdleAsync();
            var tabs = window.TabsManager.Tabs.Select(t => t.DisplayName).ToList();

            // Option off: nothing remembered, and a list an earlier version wrote disappears with the next save.
            settings.RestoreOpenFiles = false;
            settings.LastOpenFiles = new List<string> { plainPath };
            settings.LastActiveFile = 0;
            window.RememberOpenFiles(isLastWindow: true);
            var rememberedOff = settings.LastOpenFiles.Count;
            settings.LastOpenFiles = new List<string> { plainPath, secret };
            store.Save(settings);
            var fileOff = File.ReadAllText(store.FilePath, Encoding.UTF8);
            Log($"privacy: option off: tabs {tabs.Count}, remembered {rememberedOff} file(s), settings file with paths {fileOff.Contains(".pdf", StringComparison.OrdinalIgnoreCase)} " +
                $"-> {(rememberedOff == 0 && !fileOff.Contains(".pdf", StringComparison.OrdinalIgnoreCase) ? "ok" : "FAILED")}");

            // Option on: a window that is not the last one leaves the list alone; the last one remembers without the protected file.
            settings.RestoreOpenFiles = true;
            settings.LastOpenFiles = new List<string> { _firstPdf! };
            settings.LastActiveFile = 0;
            window.RememberOpenFiles(isLastWindow: false);
            var unchanged = settings.LastOpenFiles.SequenceEqual(new[] { _firstPdf! });
            window.TabsManager.Activate(window.TabsManager.Find(secret)!);
            window.RememberOpenFiles(isLastWindow: true);
            var remembered = settings.LastOpenFiles.Select(Path.GetFileName).ToList();
            store.Save(settings);
            var fileOn = File.ReadAllText(store.FilePath, Encoding.UTF8);
            var ok = unchanged && remembered.SequenceEqual(new[] { Path.GetFileName(plainPath) }) && settings.LastActiveFile == -1
                && !fileOn.Contains("vertraulich", StringComparison.OrdinalIgnoreCase);
            Log($"privacy: option on: not last window unchanged {unchanged}, last window remembered [{string.Join(", ", remembered)}], active {settings.LastActiveFile} (protected tab was active), " +
                $"protected file in settings {fileOn.Contains("vertraulich", StringComparison.OrdinalIgnoreCase)} -> {(ok ? "ok" : "FAILED")}");

            // The log of this run: the protected file only by its label, never the password.
            AppLog.Flush(TimeSpan.FromSeconds(5));
            var log = ReadShared(AppLog.File?.Path);
            var named = log.Contains("vertraulich", StringComparison.OrdinalIgnoreCase);
            var password = log.Contains(TestPassword, StringComparison.Ordinal);
            var label = AppLog.Protected.LabelOf(secret);
            Log($"privacy: log {AppLog.File?.Policy} policy, protected file named {named}, password {password}, label \"{label}\" used {label is not null && log.Contains(label, StringComparison.Ordinal)} " +
                $"-> {(!named && !password && label is not null ? "ok" : "FAILED")}");

            // Decision 134: a failing background task and an unobserved one reach the log, the app goes on, the release form has
            // no directory. Only what this run appends counts (the debug log keeps the entries of earlier runs).
            var start = ReadShared(AppLog.File?.Path).Length;
            FaultInjection.Trigger();
            var faults = string.Empty;
            for (var i = 0; i < 50 && !(faults.Contains("unobserved task exception", StringComparison.Ordinal) && faults.Contains("background task failed (" + FaultInjection.Operation + ")", StringComparison.Ordinal)); i++)
            {
                await Task.Delay(100);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                AppLog.Flush(TimeSpan.FromSeconds(1));
                var all = ReadShared(AppLog.File?.Path);
                faults = all.Length >= start ? all[start..] : all; // rotated meanwhile: the new file is all new
            }

            var releaseForms = faults.Split('\n').Where(l => l.Contains("release log would write:", StringComparison.Ordinal)).ToList();
            var background = faults.Contains("background task failed (" + FaultInjection.Operation + ")", StringComparison.Ordinal);
            var unobserved = faults.Contains("unobserved task exception", StringComparison.Ordinal);
            var clean = releaseForms.Count == 2 && releaseForms.All(l => !l[(l.IndexOf("would write:", StringComparison.Ordinal))..].Contains(":\\", StringComparison.Ordinal));
            Log($"privacy: background failure logged {background}, unobserved logged {unobserved}, release form without directory {clean}, window open {window.IsLoaded} " +
                $"-> {(background && unobserved && clean && window.IsLoaded ? "ok" : "FAILED")}");
        }
        finally
        {
            window.DiscardAllTabsForTest();
            window.Close();
            (settings.RestoreOpenFiles, settings.LastOpenFiles, settings.LastActiveFile) = saved;
            await RenderFrameAsync();
        }
    }

    /// <summary>Reads the log while the writer may append (shared for writing, so the writer never fails meanwhile).</summary>
    private static string ReadShared(string? path)
    {
        if (path is null || !File.Exists(path))
        {
            return string.Empty;
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
