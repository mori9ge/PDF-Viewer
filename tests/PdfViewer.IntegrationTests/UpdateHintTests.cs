using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using PdfViewer.App;
using PdfViewer.App.Settings;
using PdfViewer.App.Updates;
using PdfViewer.Core.Sessions;
using PdfViewer.Core.Settings;
using PdfViewer.Core.Updates;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decision 151 with real windows (off-screen) and a fake update: the hint in the status bar, "Jetzt neu starten" only while
/// no document of any window is in danger, and the restart on the usual way of closing.
/// </summary>
public sealed class UpdateHintTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("PdfViewerTests-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void Restart_is_offered_only_without_work_in_any_window()
    {
        var client = new UpdateServiceTests.FakeClient { Next = () => "1.1.1" };
        Run(client, async (service, first) =>
        {
            Assert.Equal((string.Empty, false), first.UpdateHintForTest);
            var download = new TaskCompletionSource();
            client.Download = _ => download.Task;
            var check = service.CheckNowAsync();
            await Until(() => first.UpdateHintForTest == ("Update wird heruntergeladen", false));

            var focus = Keyboard.FocusedElement;
            download.SetResult();
            await check;
            await Until(() => first.UpdateHintForTest == ("Update bereit, wird beim Beenden installiert", true));
            Assert.Same(focus, Keyboard.FocusedElement);
            Assert.True(first.UpdateRestartButton is { IsTabStop: true, Focusable: true });

            // A change in another window: the button disappears everywhere, and a click at that moment does nothing.
            var second = await OpenAsync("zwei.pdf");
            var session = second.Canvas.Session!;
            session.Model.Rotate(new[] { 0 }, 90);
            Expect(restart: false, first, second);
            Assert.False(UpdateCenter.TryRestart());
            Assert.False(second.TabsManager.IsClosed);
            session.Model.Undo();
            Expect(restart: true, first, second);

            // Work that runs: saving, exporting, printing.
            using (session.Tasks.Begin(SessionTaskKind.Print))
            {
                Expect(restart: false, first, second);
                Assert.False(UpdateCenter.TryRestart());
            }

            Expect(restart: true, first, second);

            // A document that was never saved.
            session.HasFile = false;
            Expect(restart: false, first, second);
            session.HasFile = true;

            // An open dialog.
            var whileOpen = (Dialog: false, Restarted: true);
            var dialog = new Window { Owner = first, Left = -20000, Width = 100, Height = 100, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false };
            dialog.Loaded += (_, _) =>
            {
                whileOpen = (UpdateCenter.CurrentWork().DialogOpen, UpdateCenter.TryRestart());
                dialog.Close();
            };
            dialog.ShowDialog();
            Assert.Equal((true, false), whileOpen);
            Assert.False(UpdateCenter.CurrentWork().DialogOpen);

            // Another process of the installation.
            UpdateCenter.OtherProcessRunning = () => true;
            Assert.False(UpdateCenter.TryRestart());
            UpdateCenter.OtherProcessRunning = () => false;
            Assert.False(UpdateCenter.RestartRequestedForTest);
            Assert.Equal(0, client.Installations);

            second.DiscardAllTabsForTest();
            second.Close();
            await Until(() => second.TabsManager.IsClosed);
        });
    }

    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void Restart_closes_every_window_and_remembers_all_files_only_with_the_setting()
    {
        var client = new UpdateServiceTests.FakeClient { Next = () => "1.1.1" };
        Run(client, async (service, first) =>
        {
            SettingsService.Current.RestoreOpenFiles = true;
            await service.CheckNowAsync();
            var second = await OpenAsync("zwei.pdf");
            var closed = 0;
            first.Closed += (_, _) => closed++;
            second.Closed += (_, _) => closed++;

            Assert.True(UpdateCenter.TryRestart());
            await Until(() => closed == 2);

            Assert.True(UpdateCenter.RestartRequestedForTest);
            Assert.Equal(new[] { "eins.pdf", "zwei.pdf" }, SettingsService.Current.LastOpenFiles.Select(Path.GetFileName));
            Assert.Equal(0, client.Installations); // only the end of the process installs

            UpdateCenter.Finish();
            Assert.Equal(1, client.Installations);
            Assert.True(client.Restart);
        });
    }

    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void Settings_window_searches_with_the_automatic_check_off_and_names_the_result()
    {
        var client = new UpdateServiceTests.FakeClient();
        Run(client, async (service, _) =>
        {
            Assert.False(service.AutomaticCheck);
            var settings = SettingsWindow.CreateForTest();
            settings.Left = -20000;
            settings.WindowStartupLocation = WindowStartupLocation.Manual;
            settings.ShowActivated = false;
            settings.Show();
            settings.SelectPageForTest(SettingsPages.General);
            Assert.Equal((true, string.Empty), settings.UpdateRowForTest);

            await service.CheckNowAsync();
            await Until(() => settings.UpdateRowForTest == (true, "PDF-Viewer ist aktuell."));

            client.Next = () => throw new IOException();
            await service.CheckNowAsync();
            await Until(() => settings.UpdateRowForTest.Text.Contains("fehlgeschlagen", StringComparison.Ordinal));

            client.Next = () => "1.1.1";
            await service.CheckNowAsync();
            await Until(() => settings.UpdateRowForTest == (false, "Version 1.1.1 ist bereit und wird beim Beenden installiert."));

            UpdateCenter.Use(new UpdateService(null, a => a())); // debug build, ZIP
            Assert.False(settings.UpdateRowForTest.Enabled);
            Assert.Contains("Setup", settings.UpdateRowForTest.Text, StringComparison.Ordinal);
            settings.Close();
        });
    }

    /// <summary>Runs <paramref name="body"/> with one window ("eins.pdf") and a service on <paramref name="client"/>; restores the shared state.</summary>
    private void Run(IUpdateClient client, Func<UpdateService, MainWindow, Task> body) => WpfHost.Run(async () =>
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        using var service = new UpdateService(client, action => dispatcher.BeginInvoke(action));
        var settings = SettingsService.Current;
        var (restore, files, activeFile, page) = (settings.RestoreOpenFiles, settings.LastOpenFiles, settings.LastActiveFile, settings.SettingsPage);
        var window = await OpenAsync("eins.pdf");
        UpdateCenter.Use(service);
        UpdateCenter.OtherProcessRunning = () => false;
        try
        {
            await body(service, window);
        }
        finally
        {
            UpdateCenter.Use(new UpdateService(null, action => action()));
            UpdateCenter.OtherProcessRunning = App.Setup.AppInstallation.OtherProcessRunning;
            UpdateCenter.CancelRestart();
            if (!window.TabsManager.IsClosed)
            {
                window.DiscardAllTabsForTest();
                window.Close();
            }

            (settings.RestoreOpenFiles, settings.LastOpenFiles, settings.LastActiveFile, settings.SettingsPage) = (restore, files, activeFile, page);
        }

        return true;
    });

    private async Task<MainWindow> OpenAsync(string name)
    {
        var pdf = Path.Combine(_dir, name);
        File.WriteAllBytes(pdf, TestPdfWriter.SimpleDocument("BT /F1 12 Tf 72 720 Td (Eins) Tj ET"));
        var window = new MainWindow
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = 0,
            Width = 1000,
            Height = 800,
            ShowActivated = false,
            PersistSettings = false,
        };
        window.Show();
        await window.OpenFileForTestAsync(pdf);
        await WpfHost.RenderAsync();
        return window;
    }

    private static void Expect(bool restart, params MainWindow[] windows) =>
        Assert.All(windows, w => Assert.Equal(("Update bereit, wird beim Beenden installiert", restart), w.UpdateHintForTest));

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "not reached in time");
            await Task.Delay(10);
        }
    }
}
