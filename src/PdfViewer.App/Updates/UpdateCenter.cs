using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using PdfViewer.App.Settings;
using PdfViewer.App.Setup;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Updates;

namespace PdfViewer.App.Updates;

/// <summary>
/// Connects the <see cref="UpdateService"/> with the program (decision 151): starts it in the one instance that serves the
/// pipe, collects the work of all windows and tabs for <see cref="UpdatePolicy"/>, restarts on the user's click and installs
/// at the very end of the process. UI thread only.
/// </summary>
internal static partial class UpdateCenter
{
    /// <summary>How long the end of the program waits for a canceled download.</summary>
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(2);

    private static readonly List<MainWindow> Windows = new();
    /// <summary>Whether another process of the program runs; replaced by tests, whose host runs more than once.</summary>
    internal static Func<bool> OtherProcessRunning { get; set; } = AppInstallation.OtherProcessRunning;

    private static bool _restart;
    private static bool _sessionEnding;

    /// <summary>The update service; without an installation one that never does anything.</summary>
    public static UpdateService Service { get; private set; } = new(null, action => action());

    /// <summary>Windows show their update hint anew: the service or the work in some window changed.</summary>
    public static event EventHandler? Refresh;

    /// <summary>
    /// Starts looking for updates, for an installed program only. Called once by the instance that opens windows; a second
    /// start has handed its files over and ended before. With the single instance switched off nobody looks: several
    /// processes of one installation must not update it.
    /// </summary>
    public static void Start(Dispatcher dispatcher)
    {
        IUpdateClient? client = AppInstallation.Current.IsInstalled && !InstanceChannel.Disabled ? new VelopackUpdateClient() : null;
#if PDFVIEWER_DIAGNOSTICS
        client ??= Diagnostics.FakeUpdateClient.FromEnvironment();
#endif
        Use(new UpdateService(client, action => dispatcher.BeginInvoke(action)));
        Service.AutomaticCheck = SettingsService.Current.CheckForUpdates;
        SettingsService.Changed += (_, _) => Service.AutomaticCheck = SettingsService.Current.CheckForUpdates;
        Service.Start();
    }

    /// <summary>Replaces the service (start, tests).</summary>
    internal static void Use(UpdateService service)
    {
        Service.Changed -= OnServiceChanged;
        Service = service;
        Service.Changed += OnServiceChanged;
        NotifyWorkChanged();
    }

    public static void Register(MainWindow window) => Windows.Add(window);

    public static void Unregister(MainWindow window)
    {
        Windows.Remove(window);
        NotifyWorkChanged();
    }

    /// <summary>A tab was opened, closed, changed, saved …: the hint in every window may look different now.</summary>
    public static void NotifyWorkChanged() => Refresh?.Invoke(null, EventArgs.Empty);

    /// <summary>The work in all windows and tabs that an update must not touch.</summary>
    public static UpdateSituation CurrentWork()
    {
        var tabs = Windows.SelectMany(w => w.TabsManager.Tabs).ToList();
        return new UpdateSituation
        {
            // A document that was never saved (from images) counts even if nothing was changed since.
            UnsavedDocuments = tabs.Count(t => t.Session is { } s && (s.IsDirty || !s.HasFile)),
            RunningTasks = tabs.Count(t => t.IsBusy || t.IsLoading),
            DialogOpen = IsDialogOpen(),
            SessionEnding = _sessionEnding,
        };
    }

    /// <summary>
    /// "Jetzt neu starten": checked again at the moment of the click, after what is being typed was committed. Then every
    /// window closes on its usual way; the update is installed when the process ends. False if work speaks against it.
    /// </summary>
    public static bool TryRestart()
    {
        foreach (var window in Windows)
        {
            window.CommitPendingEditsBeforeRestart();
        }

        var decision = Service.Decide(CurrentWork() with { OtherInstance = OtherProcessRunning() });
        if (decision.Action != UpdateAction.ApplyNow)
        {
            AppLog.Info(LogCategory.General, $"update: restart refused: {decision.Action}");
            NotifyWorkChanged();
            return false;
        }

        _restart = true;
        var windows = Windows.ToList();
        var files = windows.SelectMany(w => w.FilesToRestore()).ToList();
        var active = windows.OrderByDescending(w => w.LastActivated).First().TabsManager.ActiveTab?.FilePath;
        foreach (var window in windows)
        {
            window.Close();
        }

        // The windows close together, so none of them was "the last one" that remembers its files (decision 121): the files
        // of all windows, with the same rules (only with the setting on, never protected files).
        SettingsService.Current.RememberOpenFiles(files, active, ProtectedDocuments.Shared.Contains);
        SettingsService.Save();

        return true;
    }

    /// <summary>A window stays open after all ("Abbrechen" in its question): no restart, the update waits for the end.</summary>
    public static void CancelRestart() => _restart = false;

    /// <summary>Windows signs the user out or shuts down: nothing is installed this time.</summary>
    public static void OnSessionEnding() => _sessionEnding = true;

    /// <summary>
    /// The last step of the process, after all windows have closed: installs a ready update if the policy allows it. A
    /// restart the user asked for happens even if the installer cannot be started.
    /// </summary>
    public static void Finish()
    {
        if (!Service.Installed)
        {
            return;
        }

        var ready = Service.Status.Phase == UpdatePhase.Ready;
        var work = CurrentWork() with { OtherInstance = ready && OtherProcessRunning() };
        if (!Service.Finish(work, _restart, StopTimeout) && _restart && Environment.ProcessPath is { } program)
        {
            System.Diagnostics.Process.Start(program)?.Dispose();
        }
    }

    /// <summary>State between tests.</summary>
    internal static bool RestartRequestedForTest => _restart;

    private static void OnServiceChanged(object? sender, EventArgs e) => NotifyWorkChanged();

    /// <summary>
    /// A modal dialog of WPF or of Windows is open: WPF counts its own and the file dialogs; a message box or a driver
    /// dialog disables the window it belongs to.
    /// </summary>
    private static bool IsDialogOpen() =>
        ComponentDispatcher.IsThreadModal
        || Windows.Any(w => new WindowInteropHelper(w).Handle is var handle and not 0 && !IsWindowEnabled(handle));

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowEnabled(nint window);
}
