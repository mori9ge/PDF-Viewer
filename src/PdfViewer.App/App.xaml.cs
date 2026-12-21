using System.IO;
using System.Windows;
using System.Windows.Threading;
using PdfViewer.Core.About;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Sessions;

namespace PdfViewer.App;

public partial class App : Application
{
    private readonly List<IReadOnlyList<string>> _waitingFromOtherInstances = new();
    private bool _windowsShown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        StartLog();
        Setup.AppInstallation.LogState(); // Velopack already ran in Program.Main (decision 144)
        Theme.ThemeService.Start(Dispatcher); // light, dark or like Windows (decision 161)
        Theme.ThemeResources.EnsureInstalled(); // design tokens and control styles before the first window (M7)

        // Leftovers of the previous run (drag exports, pasted images); files in use are skipped.
        BackgroundTasks.Run(() => PdfViewer.Core.IO.AppTempFolder.Default.CleanUp(), "temp folder cleanup");
        DispatcherUnhandledException += OnDispatcherUnhandledException;

#if PDFVIEWER_DIAGNOSTICS
        // --uitest, --selftest, --searchbench, --loadprobe: debug build only (decision 122).
        if (Diagnostics.DiagnosticModes.TryStart(this, e.Args))
        {
            return;
        }
#endif

        // Files from the command line ("Öffnen mit", double click). A running instance takes them over (decision 64). A
        // command line that starts with an option is no file list (decision 122): the release build starts normally.
        var files = StartArguments.Files(e.Args);
        if (StartArguments.HasOptions(e.Args))
        {
            AppLog.Warning(LogCategory.General, "start: options on the command line ignored");
        }

        if (InstanceChannel.TrySend(files))
        {
            Shutdown(0);
            return;
        }

        InstanceChannel.StartServer(received => Dispatcher.BeginInvoke(() => ReceiveFromOtherInstance(received)));

        // The PDF worker of the first document starts now, while the window is built (decision 168). Only here: a second start that
        // hands its files over needs none.
        PdfViewer.Pdfium.Sandbox.WorkerPool.Prepare();

        // The license terms before the first window (decision 156): asked once per user and again with new terms. The
        // dialog is the only window then, so closing it must not end the process by the shutdown mode.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if (!EnsureLicenseAccepted())
        {
            Shutdown(1);
            return;
        }

        // The process ends with its last window (several windows share caches and settings).
        ShutdownMode = ShutdownMode.OnLastWindowClose;
        var window = new MainWindow();
        window.ApplySavedPlacement();
        window.Show();
        if (files.Count > 0)
        {
            window.OpenFilesHereAsync(files).Forget("open files from the command line");
        }
        else if (Settings.SettingsService.Current.RestoreOpenFiles)
        {
            window.RestoreLastFiles();
        }

        _windowsShown = true;
        foreach (var waiting in _waitingFromOtherInstances)
        {
            OpenFromOtherInstance(waiting);
        }

        _waitingFromOtherInstances.Clear();
        Updates.UpdateCenter.Start(Dispatcher); // only here: the instance with the windows and the pipe (decision 151)
    }

    /// <summary>
    /// Whether the user agreed to the current license terms (decision 156): from the settings, or now in
    /// <see cref="LicenseAgreementDialog"/>; the consent is written at once. Declining keeps nothing.
    /// </summary>
    private static bool EnsureLicenseAccepted()
    {
        var settings = Settings.SettingsService.Current;
        if (LicenseAgreement.IsAccepted(settings.AcceptedLicenseTerms))
        {
            return true;
        }

        if (!LicenseAgreementDialog.Ask())
        {
            AppLog.Info(LogCategory.General, "start: license terms declined, the program ends");
            return false;
        }

        settings.AcceptedLicenseTerms = LicenseAgreement.CurrentVersion;
        Settings.SettingsService.Save();
        AppLog.Info(LogCategory.General, $"start: license terms version {LicenseAgreement.CurrentVersion} accepted");
        return true;
    }

    /// <summary>
    /// Files of a second start. While the license question is still open they wait for the answer (and are dropped if
    /// the user declines); a second start without files then needs no window of its own, the first one is coming.
    /// </summary>
    private void ReceiveFromOtherInstance(IReadOnlyList<string> files)
    {
        if (_windowsShown)
        {
            OpenFromOtherInstance(files);
        }
        else if (files.Count > 0)
        {
            _waitingFromOtherInstances.Add(files);
        }
    }

    /// <summary>
    /// Files of a second start: opened in the window used last, by the open setting (tab or new window; an empty window
    /// takes them as tabs). Without files a new window opens, as a new start would show one.
    /// </summary>
    private void OpenFromOtherInstance(IReadOnlyList<string> files)
    {
        var target = Windows.OfType<MainWindow>().FirstOrDefault(w => w.IsActive)
            ?? Windows.OfType<MainWindow>().OrderByDescending(w => w.LastActivated).FirstOrDefault();
        if (target is null)
        {
            target = new MainWindow();
            target.ApplySavedPlacement();
            target.Show();
        }
        else if (files.Count == 0)
        {
            target = target.OpenNewWindow();
        }

        if (target.WindowState == WindowState.Minimized)
        {
            target.WindowState = WindowState.Normal;
        }

        target.Activate();
        if (files.Count > 0)
        {
            target.OpenFilesAsync(files).Forget("open files from another start");
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        Updates.UpdateCenter.OnSessionEnding(); // replacing the program while Windows shuts down could leave it broken
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        InstanceChannel.StopServer();
        PdfViewer.Pdfium.Sandbox.WorkerPool.Stop();
        Theme.ThemeService.Stop();
        PdfViewer.Core.IO.AppTempFolder.Default.CleanUp();
        Updates.UpdateCenter.Finish(); // after every window has closed and asked; the installer waits for our end
        AppLog.Stop(TimeSpan.FromSeconds(1));
        base.OnExit(e);
    }

    /// <summary>
    /// The log (decisions 119, 120, 124): <c>%TEMP%\PdfViewer.log</c> (release) or <c>%TEMP%\PdfViewer.debug.log</c>
    /// (debug), rotated at 1 MiB with two archives, written in the background. The release build writes only warnings and
    /// errors, without search terms, page text, directories or names of protected documents; the debug build writes
    /// everything (never passwords). Logs of earlier versions and release logs with lines a debug build appended, which
    /// could contain all of that, are deleted at the start.
    /// </summary>
    private static void StartLog()
    {
        AppLog.Start(ProcessLog.Create(new LogFileOptions { RemoveLegacyFiles = true }));
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                AppLog.Unhandled("unhandled exception (process ends)", ex);
                AppLog.Flush(TimeSpan.FromSeconds(1));
            }
        };

        // Decision 134: a failed task nobody awaited is logged when it is finalized (cancellations are not); the app goes on.
        TaskScheduler.UnobservedTaskException += BackgroundTasks.OnUnobservedTaskException;
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLog.Unhandled("unhandled exception", e.Exception);
        MessageBox.Show(e.Exception.Message, "Unerwarteter Fehler", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
