using PdfViewer.Core.Settings;
using PdfViewer.Core.Updates;

namespace PdfViewer.Tests;

/// <summary>Decision 150: when updates are looked for and installed, the rhythm of the checks, and the texts.</summary>
public sealed class UpdatePolicyTests
{
    private static readonly bool[] Both = { false, true };

    private static readonly UpdateSituation Ready = new() { Installed = true, AutomaticCheck = true, UpdateReady = true };

    /// <summary>Every combination of the inputs (counts: none, one, several).</summary>
    private static IEnumerable<UpdateSituation> All() =>
        from installed in Both
        from automatic in Both
        from requested in Both
        from unsaved in new[] { 0, 1, 3 }
        from tasks in new[] { 0, 1, 2 }
        from dialog in Both
        from ready in Both
        from exiting in Both
        from other in Both
        from ending in Both
        from answer in Enum.GetValues<UpdateAnswer>()
        select new UpdateSituation
        {
            Installed = installed,
            AutomaticCheck = automatic,
            CheckRequested = requested,
            UnsavedDocuments = unsaved,
            RunningTasks = tasks,
            DialogOpen = dialog,
            UpdateReady = ready,
            Exiting = exiting,
            OtherInstance = other,
            SessionEnding = ending,
            Answer = answer,
        };

    [Fact]
    public void Without_an_installation_nothing_ever_happens() =>
        Assert.All(All().Where(s => !s.Installed), s => Assert.Equal(new UpdateDecision(false, UpdateAction.None), UpdatePolicy.Decide(s)));

    [Fact]
    public void Nothing_is_installed_before_an_update_is_ready() =>
        Assert.All(All().Where(s => !s.UpdateReady), s => Assert.Equal(UpdateAction.None, UpdatePolicy.Decide(s).Action));

    [Fact]
    public void Unsaved_documents_running_work_and_dialogs_never_allow_installing_now()
    {
        var endangered = All().Where(s => s.UnsavedDocuments > 0 || s.RunningTasks > 0 || s.DialogOpen).ToList();
        Assert.Equal(2 * 2 * 2 * 2 * 2 * 2 * 2 * 17 * 3, endangered.Count); // all but (0, 0, no dialog) of 3 x 3 x 2
        Assert.All(endangered, s => Assert.NotEqual(UpdateAction.ApplyNow, UpdatePolicy.Decide(s).Action));

        // While the program runs the update waits for its end (or, after "Später erinnern", for the next time); at the end it
        // waits for the next time.
        Assert.All(endangered.Where(s => s is { Installed: true, UpdateReady: true, Exiting: false }), s => Assert.Equal(WaitsFor(s), UpdatePolicy.Decide(s).Action));
        Assert.All(endangered.Where(s => s is { Installed: true, UpdateReady: true, Exiting: true }), s => Assert.Equal(UpdateAction.Postpone, UpdatePolicy.Decide(s).Action));
    }

    private static UpdateAction WaitsFor(UpdateSituation situation) =>
        situation.Answer == UpdateAnswer.Later ? UpdateAction.Postpone : UpdateAction.ApplyOnExit;

    [Fact]
    public void Another_process_and_the_end_of_the_windows_session_never_allow_installing_either() =>
        Assert.All(All().Where(s => s is { Installed: true, UpdateReady: true } && (s.OtherInstance || s.SessionEnding)),
            s => Assert.Equal(s.Exiting ? UpdateAction.Postpone : WaitsFor(s), UpdatePolicy.Decide(s).Action));

    [Fact]
    public void Without_work_in_danger_the_update_may_be_installed()
    {
        Assert.Equal(UpdateAction.ApplyNow, UpdatePolicy.Decide(Ready).Action);
        Assert.Equal(UpdateAction.ApplyOnExit, UpdatePolicy.Decide(Ready with { Exiting = true }).Action);

        // Exactly one way leads there for each: everything harmless.
        Assert.All(All().Where(s => UpdatePolicy.Decide(s).Action == UpdateAction.ApplyNow), s =>
            Assert.True(s is { Installed: true, UpdateReady: true, Exiting: false, UnsavedDocuments: 0, RunningTasks: 0, DialogOpen: false, OtherInstance: false, SessionEnding: false }));
    }

    [Fact]
    public void Remind_me_later_never_installs_at_the_end_but_still_on_a_click()
    {
        var later = Ready with { Answer = UpdateAnswer.Later };
        Assert.Equal(UpdateAction.ApplyNow, UpdatePolicy.Decide(later).Action);
        Assert.All(All().Where(s => s is { Installed: true, UpdateReady: true, Exiting: true, Answer: UpdateAnswer.Later }), s =>
            Assert.Equal(UpdateAction.Postpone, UpdatePolicy.Decide(s).Action));

        // Not asked, or asked and agreed: as before.
        Assert.Equal(UpdateAction.ApplyOnExit, UpdatePolicy.Decide(Ready with { Exiting = true, Answer = UpdateAnswer.Now }).Action);
    }

    [Fact]
    public void The_question_appears_only_unanswered_and_without_work_in_danger()
    {
        Assert.True(UpdatePolicy.Decide(Ready).Offer);
        Assert.All(All(), s => Assert.Equal(
            UpdatePolicy.Decide(s).Action == UpdateAction.ApplyNow && s.Answer == UpdateAnswer.None,
            UpdatePolicy.Decide(s).Offer));
    }

    [Fact]
    public void Checks_follow_the_setting_or_the_button()
    {
        Assert.All(All().Where(s => s.Installed), s =>
            Assert.Equal((s.AutomaticCheck || s.CheckRequested) && !s.UpdateReady && !s.Exiting, UpdatePolicy.Decide(s).MayCheck));

        var installed = new UpdateSituation { Installed = true };
        Assert.False(UpdatePolicy.Decide(installed).MayCheck); // setting off
        Assert.True(UpdatePolicy.Decide(installed with { CheckRequested = true }).MayCheck); // the button works all the same
        Assert.True(UpdatePolicy.Decide(installed with { AutomaticCheck = true, UnsavedDocuments = 2, RunningTasks = 1, DialogOpen = true }).MayCheck); // looking disturbs nobody
    }

    [Fact]
    public void Switching_the_setting_off_keeps_a_ready_update() =>
        Assert.All(All(), s => Assert.Equal(UpdatePolicy.Decide(s).Action, UpdatePolicy.Decide(s with { AutomaticCheck = !s.AutomaticCheck, CheckRequested = !s.CheckRequested }).Action));

    [Fact]
    public void Negative_counts_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => UpdatePolicy.Decide(Ready with { UnsavedDocuments = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => UpdatePolicy.Decide(Ready with { RunningTasks = -1 }));
    }

    // ---------------------------------------------------------------- rhythm

    private static readonly DateTimeOffset Start = new(2026, 12, 18, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void First_check_shortly_after_the_start_then_every_six_hours()
    {
        Assert.Equal(Start.AddSeconds(30), UpdateSchedule.NextCheck(Start, null, 0));
        Assert.Equal(Start.AddHours(7), UpdateSchedule.NextCheck(Start, Start.AddHours(1), 0));
    }

    [Theory]
    [InlineData(0, 6)]
    [InlineData(1, 12)]
    [InlineData(2, 24)]
    [InlineData(3, 24)]
    [InlineData(int.MaxValue, 24)]
    public void Failures_lengthen_the_distance_up_to_a_day(int failures, int hours)
    {
        Assert.Equal(TimeSpan.FromHours(hours), UpdateSchedule.IntervalAfter(failures));
        Assert.Equal(Start.AddHours(hours), UpdateSchedule.NextCheck(Start, Start, failures));
    }

    [Fact]
    public void Waiting_survives_sleep_and_clock_changes()
    {
        Assert.Equal(TimeSpan.FromSeconds(20), UpdateSchedule.Wait(Start.AddSeconds(10), Start, null, 0));
        Assert.Equal(TimeSpan.FromHours(2), UpdateSchedule.Wait(Start.AddHours(4), Start, Start, 0));
        Assert.Equal(TimeSpan.Zero, UpdateSchedule.Wait(Start.AddDays(3), Start, Start, 0)); // the computer slept
        Assert.Equal(TimeSpan.FromHours(6), UpdateSchedule.Wait(Start.AddDays(-400), Start, Start, 0)); // clock set back
        Assert.Equal(TimeSpan.FromSeconds(30), UpdateSchedule.Wait(Start.AddDays(-1), Start, null, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => UpdateSchedule.IntervalAfter(-1));
    }

    // ---------------------------------------------------------------- texts

    [Fact]
    public void Status_bar_speaks_only_of_a_download_and_a_ready_update()
    {
        var texts = from phase in Enum.GetValues<UpdatePhase>()
                    from outcome in Enum.GetValues<UpdateOutcome>()
                    let text = new UpdateStatus(phase, outcome, "1.1.1").StatusBarText
                    where text.Length > 0
                    select (phase, text);

        Assert.Equal(
            new[] { (UpdatePhase.Downloading, "Update wird heruntergeladen"), (UpdatePhase.Ready, "Update bereit, wird beim Beenden installiert") },
            texts.Distinct());
    }

    [Fact]
    public void After_remind_me_later_no_text_promises_the_installation_at_the_end()
    {
        var later = new UpdateStatus(UpdatePhase.Ready, Version: "1.1.1", Answer: UpdateAnswer.Later);
        Assert.Equal("Update bereit", later.StatusBarText);
        Assert.Contains("1.1.1", later.SettingsText(true), StringComparison.Ordinal);
        Assert.DoesNotContain("beim Beenden", later.SettingsText(true), StringComparison.Ordinal);
        Assert.Equal("Update bereit, wird beim Beenden installiert", (later with { Answer = UpdateAnswer.Now }).StatusBarText);
    }

    [Fact]
    public void Settings_window_names_every_result()
    {
        Assert.Empty(UpdateStatus.Initial.SettingsText(installed: true));
        Assert.Contains("Setup", new UpdateStatus(UpdatePhase.Ready, Version: "1.1.1").SettingsText(installed: false), StringComparison.Ordinal);
        Assert.Equal("PDF-Viewer ist aktuell.", new UpdateStatus(UpdatePhase.Idle, UpdateOutcome.UpToDate).SettingsText(true));
        Assert.Contains("1.1.1", new UpdateStatus(UpdatePhase.Downloading, Version: "1.1.1").SettingsText(true), StringComparison.Ordinal);
        Assert.Contains("1.1.1", new UpdateStatus(UpdatePhase.Ready, Version: "1.1.1").SettingsText(true), StringComparison.Ordinal);
        Assert.Contains("fehlgeschlagen", new UpdateStatus(UpdatePhase.Idle, UpdateOutcome.CheckFailed).SettingsText(true), StringComparison.Ordinal);
        Assert.Contains("nicht heruntergeladen", new UpdateStatus(UpdatePhase.Idle, UpdateOutcome.DownloadFailed, "1.1.1").SettingsText(true), StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- setting

    [Theory]
    [InlineData("""{ "SettingsVersion": 3, "RestoreOpenFiles": true }""")]
    [InlineData("""{ "SettingsVersion": 2 }""")]
    [InlineData("{}")]
    [InlineData("damaged")]
    public void Settings_of_older_versions_look_for_updates(string json)
    {
        var settings = SettingsStore.Deserialize(json);
        Assert.True(settings.CheckForUpdates);
        Assert.Empty(settings.Normalize());
    }

    [Fact]
    public void Switched_off_stays_off()
    {
        var settings = SettingsStore.Deserialize("""{ "SettingsVersion": 3, "CheckForUpdates": false }""");
        Assert.False(settings.CheckForUpdates);
        Assert.Contains("\"CheckForUpdates\": false", SettingsStore.Serialize(settings), StringComparison.Ordinal);

        settings.ResetPage(SettingsPages.Display);
        Assert.False(settings.CheckForUpdates);
        settings.ResetPage(SettingsPages.General);
        Assert.True(settings.CheckForUpdates);
    }
}
