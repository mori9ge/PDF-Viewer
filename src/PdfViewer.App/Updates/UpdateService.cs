using System.Net.Http;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Updates;

namespace PdfViewer.App.Updates;

/// <summary>
/// Looks for updates and downloads them in the background (decision 151). It decides nothing itself: whether to look and
/// whether to install says <see cref="UpdatePolicy"/>, when <see cref="UpdateSchedule"/>. Errors are silent: a line in the log
/// without content, a longer wait, and a text only for the user who looks at the settings window. One instance per process;
/// the state may be read from any thread, <see cref="Changed"/> arrives through the <c>post</c> of the constructor (UI thread).
/// </summary>
internal sealed class UpdateService : IDisposable
{
    private readonly object _gate = new();
    private readonly IUpdateClient? _client;
    private readonly Action<Action> _post;
    private readonly TimeProvider _time;
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationToken _stopping;
    private TaskCompletionSource _wake = NewSignal();
    private Task _loop = Task.CompletedTask;
    private Task _check = Task.CompletedTask;
    private DateTimeOffset? _lastCheck;
    private int _failures;
    private bool _automaticCheck;
    private volatile UpdateStatus _status = UpdateStatus.Initial;

    /// <param name="client">Null: not installed, nothing is ever looked for (debug build, ZIP, tests).</param>
    /// <param name="post">Runs an action on the UI thread without waiting for it.</param>
    public UpdateService(IUpdateClient? client, Action<Action> post, TimeProvider? time = null)
    {
        _client = client;
        _post = post;
        _time = time ?? TimeProvider.System;
        _stopping = _stop.Token;
    }

    /// <summary>The status changed (raised through <c>post</c>).</summary>
    public event EventHandler? Changed;

    public bool Installed => _client is not null;

    public UpdateStatus Status => _status;

    /// <summary>Setting "Automatisch nach Updates suchen"; switched on again, an overdue check starts at once.</summary>
    public bool AutomaticCheck
    {
        get
        {
            lock (_gate)
            {
                return _automaticCheck;
            }
        }

        set
        {
            lock (_gate)
            {
                if (_automaticCheck == value)
                {
                    return;
                }

                _automaticCheck = value;
                _wake.TrySetResult();
            }
        }
    }

    /// <summary>Starts the automatic checks on a worker; returns at once. Without an installation nothing starts.</summary>
    public void Start()
    {
        if (_client is null)
        {
            return;
        }

        var started = _time.GetUtcNow();
        _loop = Task.Run(() => RunAsync(_client, started));
        _loop.Forget("update checks");
    }

    /// <summary>
    /// "Jetzt nach Updates suchen": looks at once, also with the setting off, and downloads what it finds. Ends with the
    /// result in <see cref="Status"/>, never with an exception; a check that is already running is joined.
    /// </summary>
    public Task CheckNowAsync() => CheckAsync(requested: true);

    /// <summary>What the policy says to <paramref name="work"/>, completed by what the service knows.</summary>
    public UpdateDecision Decide(UpdateSituation work) => UpdatePolicy.Decide(work with
    {
        Installed = Installed,
        AutomaticCheck = AutomaticCheck,
        UpdateReady = _status.Phase == UpdatePhase.Ready,
        Answer = _status.Answer,
    });

    /// <summary>
    /// The user answered the question about the ready update (decision 157). Nothing else changes the status anymore once an
    /// update is ready, so the answer lasts until the program ends.
    /// </summary>
    public void SetAnswer(UpdateAnswer answer)
    {
        if (_status is { Phase: UpdatePhase.Ready } status && status.Answer != answer)
        {
            SetStatus(status with { Answer = answer });
        }
    }

    /// <summary>
    /// The process is ending: ends the background work (waiting at most <paramref name="timeout"/>) and hands a ready update
    /// to the installer if the policy allows it. True if the installer was started.
    /// </summary>
    public bool Finish(UpdateSituation work, bool restart, TimeSpan timeout)
    {
        _stop.Cancel();
        Task running;
        lock (_gate)
        {
            running = Task.WhenAll(_loop, _check);
        }

        // Neither task needs the UI thread. A canceled download ends quickly; whatever still runs ends with the process.
        Task.WaitAny(new[] { running }, timeout);
        if (_client is null || Decide(work with { Exiting = true }).Action != UpdateAction.ApplyOnExit)
        {
            return false;
        }

        try
        {
            _client.InstallAfterExit(restart);
            return true;
        }
#pragma warning disable CA1031 // the program ends normally, the update stays for the next time
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Report("install", ex);
            return false;
        }
    }

    /// <summary>Ends the background work without installing anything (tests; the program uses <see cref="Finish"/>).</summary>
    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }

    private async Task RunAsync(IUpdateClient client, DateTimeOffset started)
    {
        try
        {
            if (client.FindReady() is { } version)
            {
                SetStatus(new UpdateStatus(UpdatePhase.Ready, Version: version)); // downloaded earlier, not installed yet
            }
        }
#pragma warning disable CA1031 // a package that cannot be read is simply downloaded again
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Report("pending package", ex);
        }

        while (!_stopping.IsCancellationRequested && _status.Phase != UpdatePhase.Ready)
        {
            Task wake;
            TimeSpan wait;
            lock (_gate)
            {
                if (_wake.Task.IsCompleted)
                {
                    _wake = NewSignal();
                }

                wake = _wake.Task;
                wait = _automaticCheck ? UpdateSchedule.Wait(_time.GetUtcNow(), started, _lastCheck, _failures) : Timeout.InfiniteTimeSpan;
            }

            if (wait == TimeSpan.Zero)
            {
                await CheckAsync(requested: false).ConfigureAwait(false);
                continue;
            }

            using var delay = CancellationTokenSource.CreateLinkedTokenSource(_stopping);
            await Task.WhenAny(wake, Task.Delay(wait, _time, delay.Token)).ConfigureAwait(false);
            await delay.CancelAsync().ConfigureAwait(false); // the timer of a wait that ended early
        }
    }

    private Task CheckAsync(bool requested)
    {
        lock (_gate)
        {
            if (!_check.IsCompleted)
            {
                return _check;
            }

            if (_client is not { } client || _stopping.IsCancellationRequested || !Decide(new UpdateSituation { CheckRequested = requested }).MayCheck)
            {
                return Task.CompletedTask;
            }

            return _check = Task.Run(() => CheckAndDownloadAsync(client));
        }
    }

    private async Task CheckAndDownloadAsync(IUpdateClient client)
    {
        var before = _status;
        AvailableUpdate? update = null;
        try
        {
            SetStatus(new UpdateStatus(UpdatePhase.Checking));
            update = await client.CheckAsync(_stopping).ConfigureAwait(false);
            if (update is null)
            {
                Finished(new UpdateStatus(UpdatePhase.Idle, UpdateOutcome.UpToDate), failed: false);
                return;
            }

            SetStatus(new UpdateStatus(UpdatePhase.Downloading, Version: update.Version));
            await client.DownloadAsync(update, _stopping).ConfigureAwait(false);
            Finished(new UpdateStatus(UpdatePhase.Ready, Version: update.Version), failed: false);
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
            SetStatus(before with { Phase = UpdatePhase.Idle }); // the program ends; nothing is ready
        }
#pragma warning disable CA1031 // offline, rate limit, damaged package, full disk …: silent, the next check comes later
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Report(update is null ? "check" : "download", ex);
            Finished(new UpdateStatus(UpdatePhase.Idle, update is null ? UpdateOutcome.CheckFailed : UpdateOutcome.DownloadFailed, update?.Version), failed: true);
        }
    }

    private void Finished(UpdateStatus status, bool failed)
    {
        lock (_gate)
        {
            _lastCheck = _time.GetUtcNow();
            _failures = failed ? _failures + 1 : 0;
            _wake.TrySetResult(); // the waiting loop plans anew (a check by hand counts too)
        }

        SetStatus(status);
    }

    private void SetStatus(UpdateStatus status)
    {
        _status = status;
        AppLog.Info(LogCategory.General, $"update: {status.Phase}, {status.Outcome}, {status.Version}, answer {status.Answer}");
        _post(() => Changed?.Invoke(this, EventArgs.Empty));
    }

    /// <summary>Only the kind of the error: addresses, paths and messages stay out of the log.</summary>
    private static void Report(string step, Exception exception)
    {
        var status = exception is HttpRequestException { StatusCode: { } code } ? $" (HTTP {(int)code})" : string.Empty;
        AppLog.Warning(LogCategory.General, $"update: {step} failed: {exception.GetType().Name}{status}");
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
