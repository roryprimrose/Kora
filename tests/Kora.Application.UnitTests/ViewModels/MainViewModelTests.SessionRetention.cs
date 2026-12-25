using AwesomeAssertions;

using Kora.Core.Auditing;
using Kora.Core.Configuration;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Unconfirmed_startup_limits_are_not_presented_as_saved_or_unchecked()
    {
        var fixture = new Fixture(enableSessionRetention: true, enableDiagnosticRetention: true,
            prepareSessionRetention: (configuration, preferences) =>
            {
                preferences.Failure = new InvalidDataException("Private settings error");
                configuration.Invoking(value => value.Observe()).Should().Throw<InvalidDataException>();
            });
        await using var admission = fixture.DiagnosticAdmission;
        fixture.ViewModel.SessionRetentionStatus.Should().Contain("unavailable").And.Contain("defaults")
            .And.Contain("Refresh").And.NotContain("haven't been checked").And.NotContain("Private settings error");
        fixture.ViewModel.SavedSessionArchiveDays.Should().BeNull();
        fixture.ViewModel.SavedSessionDeleteDays.Should().BeNull();
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task Settings_use_confirmed_startup_limits_without_reloading_saving_or_previewing()
    {
        var fixture = new Fixture(enableSessionRetention: true, enableDiagnosticRetention: true,
            enableSessionRetentionPlanner: true, prepareSessionRetention: (configuration, preferences) =>
            {
                preferences.Value = new(7, 90);
                configuration.Observe();
                preferences.Failure = new IOException("Unexpected second read of startup limits.");
            });
        await using var admission = fixture.DiagnosticAdmission;
        var main = fixture.ViewModel;
        await main.InitializeAsync();
        main.BindDiagnosticRetentionNativeLifetime(static () => true);
        main.BindSessionRetentionNativeLifetime(static () => true);
        main.SelectedSessionArchiveDays.Should().Be(7);
        main.SelectedSessionDeleteDays.Should().Be(90);
        main.IsSessionRetentionDraftChanged.Should().BeFalse();
        main.SessionRetentionStatus.Should().Contain("Saved on this device").And.Contain("7").And.Contain("90");
        main.SessionRetentionPlanStatus.Should().BeEmpty();
        fixture.SessionRetentionPreferences.Value.Should().Be(new SessionRetentionSettings(7, 90));
        fixture.SessionPlanReader.Requests.Should().BeEmpty();
        await main.RefreshSessionRetentionCommand.ExecuteAsync();
        main.SavedSessionArchiveDays.Should().BeNull();
        main.SavedSessionDeleteDays.Should().BeNull();
        main.SessionRetentionStatus.Should().Contain("unavailable").And.Contain("Refresh").And.NotContain("Saved on this device");
        fixture.SessionRetentionPreferences.Failure = null;
        fixture.SessionRetentionPreferences.Value = new(5, 70);
        await main.RefreshSessionRetentionCommand.ExecuteAsync();
        main.SelectedSessionArchiveDays.Should().Be(5);
        main.SelectedSessionDeleteDays.Should().Be(70);
        main.SessionRetentionStatus.Should().Contain("Saved on this device");
        fixture.SessionPlanReader.Requests.Should().BeEmpty();
        main.Dispose();
    }

    [Fact]
    public async Task Native_session_preferences_save_refresh_reset_only_future_clock_settings()
    {
        var fixture = new Fixture(enableSessionRetention: true, enableDiagnosticRetention: true);
        await using var admission = fixture.DiagnosticAdmission;
        fixture.ViewModel.SessionRetentionChoices.Should().HaveCount(365);
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.SessionRetentionStatus.Should().Contain("default limits").And.Contain("Refresh");
        fixture.ViewModel.SavedSessionArchiveDays.Should().BeNull();
        fixture.ViewModel.SavedSessionDeleteDays.Should().BeNull();
        fixture.ViewModel.CanChangeSessionRetentionNative.Should().BeFalse();
        await fixture.ViewModel.SaveSessionRetentionCommand.ExecuteAsync();
        fixture.ViewModel.SessionRetentionStatus.Should().Contain("active, unlocked Kora window");
        fixture.ViewModel.BindSessionRetentionNativeLifetime(static () => true);
        fixture.ViewModel.CanChangeSessionRetentionNative.Should().BeFalse();
        fixture.ViewModel.BindDiagnosticRetentionNativeLifetime(static () => true);
        fixture.ViewModel.CanChangeSessionRetentionNative.Should().BeTrue();
        await fixture.ViewModel.RefreshSessionRetentionCommand.ExecuteAsync();
        fixture.ViewModel.SessionRetentionStatus.Should().Contain("Using the defaults").And.NotContain("Refresh");
        fixture.ViewModel.SelectedSessionArchiveDays.Should().Be(1);
        fixture.ViewModel.SelectedSessionDeleteDays.Should().Be(30);
        fixture.ViewModel.SavedSessionArchiveDays.Should().Be(1);
        fixture.ViewModel.SavedSessionDeleteDays.Should().Be(30);
        fixture.ViewModel.IsSessionRetentionDraftChanged.Should().BeFalse();
        fixture.ViewModel.SelectedSessionArchiveDays = 2;
        fixture.ViewModel.SelectedSessionDeleteDays = 60;
        fixture.ViewModel.IsSessionRetentionDraftChanged.Should().BeTrue();
        fixture.ViewModel.SavedSessionArchiveDays.Should().Be(1);
        fixture.ViewModel.SavedSessionDeleteDays.Should().Be(30);
        await fixture.ViewModel.SaveSessionRetentionCommand.ExecuteAsync();
        fixture.SessionRetentionPreferences.Value.Should().Be(new SessionRetentionSettings(2, 60));
        fixture.ViewModel.SavedSessionArchiveDays.Should().Be(2);
        fixture.ViewModel.SavedSessionDeleteDays.Should().Be(60);
        fixture.ViewModel.IsSessionRetentionDraftChanged.Should().BeFalse();
        fixture.ViewModel.SessionRetentionStatus.Should().Contain("Existing dates are not changed immediately");
        await fixture.ViewModel.ResetSessionRetentionCommand.ExecuteAsync();
        fixture.SessionRetentionPreferences.Value.Should().BeNull();
        fixture.ViewModel.SelectedSessionArchiveDays.Should().Be(1);
        fixture.ViewModel.SelectedSessionDeleteDays.Should().Be(30);
        fixture.ViewModel.SavedSessionArchiveDays.Should().Be(1);
        fixture.ViewModel.SavedSessionDeleteDays.Should().Be(30);
        fixture.ViewModel.IsSessionRetentionDraftChanged.Should().BeFalse();
        fixture.DiagnosticPreferences.Value.Should().BeNull();

        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("io")]
    [InlineData("access")]
    [InlineData("state")]
    [InlineData("range")]
    [InlineData("revoked")]
    public async Task Invalid_unconfirmed_or_revoked_native_changes_are_explicit_not_success(string failure)
    {
        var fixture = new Fixture(enableSessionRetention: true, enableDiagnosticRetention: true);
        await using var admission = fixture.DiagnosticAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.BindDiagnosticRetentionNativeLifetime(static () => true);
        fixture.ViewModel.BindSessionRetentionNativeLifetime(static () => true);
        fixture.SessionRetentionPreferences.Failure = failure switch
        {
            "invalid" => new InvalidDataException("invalid preference"),
            "io" => new IOException("write failed"),
            "access" => new UnauthorizedAccessException("access failed"),
            "state" => new InvalidOperationException("unconfirmed"),
            _ => null,
        };
        if (failure is "range") { fixture.ViewModel.SelectedSessionDeleteDays = 1; }
        if (failure is "revoked")
        {
            fixture.Audit.BeforeWrite = audit =>
            {
                if (string.Equals(audit.ActionId, "configuration.session-retention", StringComparison.Ordinal)
                    && audit.Outcome == SecurityAuditOutcome.Requested)
                {
                    fixture.ViewModel.BindSessionRetentionNativeLifetime(static () => false);
                }
            };
        }
        await fixture.ViewModel.SaveSessionRetentionCommand.ExecuteAsync();
        fixture.SessionRetentionPreferences.Value.Should().BeNull();
        fixture.ViewModel.SessionRetentionStatus.Should().Contain(failure is "revoked" ? "not allowed" : "unconfirmed")
            .And.Contain(failure is "range" ? "Deletion must be later" : "Refresh");
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task Typed_policy_read_failure_retires_saved_label_and_keeps_draft_until_refresh()
    {
        var f = await SavedRetentionHost();
        await using var admission = f.DiagnosticAdmission;
        var main = f.ViewModel;
        main.SessionRetentionStatus.Should().Contain("Saved on this device").And.Contain("7").And.Contain("90");
        main.SelectedSessionArchiveDays = 4;
        var planRequests = f.SessionPlanReader.Requests.Count;
        f.SessionRetentionPreferences.Failure = new IOException("Private settings error");

        await f.RunAsync("session retention policy review archive 2 delete 30");

        main.ResponseTitle.Should().NotBe("Session command review.").And.NotBe("Session command confirmed.");
        main.SessionRetentionStatus.Should().Contain("unavailable").And.Contain("Refresh")
            .And.NotContain("Saved on this device").And.NotContain("Private settings error");
        main.SavedSessionArchiveDays.Should().BeNull();
        main.SavedSessionDeleteDays.Should().BeNull();
        main.IsSessionRetentionDraftChanged.Should().BeFalse();
        main.SelectedSessionArchiveDays.Should().Be(4);
        main.SelectedSessionDeleteDays.Should().Be(90);
        f.SessionRetentionPreferences.Value.Should().Be(new SessionRetentionSettings(7, 90));
        f.SessionPlanReader.Requests.Should().HaveCount(planRequests);
        f.Audit.Events.Should().NotContain(item =>
            string.Equals(item.ActionId, "configuration.session-retention", StringComparison.Ordinal));

        f.SessionRetentionPreferences.Failure = null;
        await main.RefreshSessionRetentionCommand.ExecuteAsync();
        main.SessionRetentionStatus.Should().Contain("Saved on this device").And.Contain("7").And.Contain("90");
        main.SelectedSessionArchiveDays.Should().Be(7);
        main.SavedSessionArchiveDays.Should().Be(7);
        await main.DisposeAsync();
    }

    [Fact]
    public async Task Typed_policy_save_failure_retires_confirmed_policy_label_after_dispatch()
    {
        var f = await SavedRetentionHost();
        await using var admission = f.DiagnosticAdmission;
        var main = f.ViewModel;
        await f.RunAsync("session retention policy review archive 2 delete 30");
        await f.RunAsync("session retention policy confirm");
        main.SessionRetentionStatus.Should().StartWith("Policy saved");
        await f.RunAsync("session retention policy review archive 3 delete 40");
        main.ResponseTitle.Should().Be("Session command review.");
        main.SessionRetentionStatus.Should().StartWith("Policy saved", "a successful reread keeps the confirmed outcome");
        f.Dispatcher.DeferPosts = true;
        f.Audit.BeforeWrite = item =>
        {
            if (string.Equals(item.ActionId, "configuration.session-retention", StringComparison.Ordinal)
                && item.Outcome == SecurityAuditOutcome.Requested)
            { f.SessionRetentionPreferences.Failure = new IOException("Private write error"); }
        };

        await f.RunAsync("session retention policy confirm");
        f.Dispatcher.FlushPosts();

        main.ResponseTitle.Should().Be("Session command not confirmed.");
        main.SessionRetentionStatus.Should().Contain("unavailable").And.Contain("Refresh")
            .And.NotContain("Policy saved").And.NotContain("Saved on this device").And.NotContain("Private write error");
        main.SavedSessionArchiveDays.Should().BeNull();
        main.SelectedSessionArchiveDays.Should().Be(2);
        main.SelectedSessionDeleteDays.Should().Be(30);
        f.SessionRetentionPreferences.Value.Should().Be(new SessionRetentionSettings(2, 30));

        f.Audit.BeforeWrite = null;
        f.SessionRetentionPreferences.Failure = null;
        await main.RefreshSessionRetentionCommand.ExecuteAsync();
        main.SessionRetentionStatus.Should().Contain("Saved on this device").And.Contain("2").And.Contain("30");
        await main.DisposeAsync();
    }

    [Fact]
    public async Task Late_availability_notice_keeps_native_failure_and_ignores_disposed_host()
    {
        var f = await SavedRetentionHost();
        await using var admission = f.DiagnosticAdmission;
        var main = f.ViewModel;
        f.Dispatcher.DeferPosts = true;
        f.SessionRetentionPreferences.Failure = new IOException("write failed");

        await main.SaveSessionRetentionCommand.ExecuteAsync();
        f.Dispatcher.FlushPosts();

        main.SessionRetentionStatus.Should().StartWith("Session retention change unconfirmed.").And.Contain("Refresh");
        f.SessionRetentionPreferences.Value.Should().Be(new SessionRetentionSettings(7, 90));
        f.Dispatcher.DeferPosts = true;
        f.SessionRetentionPreferences.Failure = null;
        f.SessionRetentionConfiguration!.Observe();
        main.Dispose();
        var notified = new List<string?>();
        main.PropertyChanged += (_, args) => notified.Add(args.PropertyName);
        f.Dispatcher.FlushPosts();
        notified.Should().NotContain([nameof(main.SessionRetentionStatus),
            nameof(main.SavedSessionArchiveDays), nameof(main.IsSessionRetentionDraftChanged)]);
        main.SessionRetentionStatus.Should().StartWith("Session retention change unconfirmed.");
    }

    [Theory]
    [InlineData("read")]
    [InlineData("save")]
    public async Task Spoken_policy_failure_retires_saved_label_and_keeps_refresh_recovery(string failure)
    {
        var f = await SavedRetentionHost(spoken: true);
        await using var admission = f.DiagnosticAdmission;
        var main = f.ViewModel;
        main.SessionRetentionStatus.Should().Contain("Saved on this device").And.Contain("7").And.Contain("90");
        var planRequests = f.SessionPlanReader.Requests.Count;
        f.Dispatcher.DeferPosts = true;
        if (failure is "read") { f.SessionRetentionPreferences.Failure = new IOException("Private settings error"); }
        else
        {
            f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = "session retention policy confirm";
            f.Audit.BeforeWrite = item =>
            {
                if (string.Equals(item.ActionId, "configuration.session-retention", StringComparison.Ordinal)
                    && item.Outcome == SecurityAuditOutcome.Requested)
                { f.SessionRetentionPreferences.Failure = new IOException("Private write error"); }
            };
        }

        await f.RaiseActivatedTranscriptAsync("Kora, session retention policy review archive 2 delete 30", 1);
        f.Dispatcher.FlushPosts();

        main.ResponseTitle.Should().NotBe("Session command confirmed.");
        main.SessionRetentionStatus.Should().Contain("unavailable").And.Contain("Refresh")
            .And.NotContain("Saved on this device").And.NotContain("Policy saved").And.NotContain("Private");
        main.SavedSessionArchiveDays.Should().BeNull();
        main.SavedSessionDeleteDays.Should().BeNull();
        f.SessionRetentionPreferences.Value.Should().Be(new SessionRetentionSettings(7, 90));
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        if (failure is "read")
        {
            main.SelectedSessionArchiveDays.Should().Be(7);
            main.SelectedSessionDeleteDays.Should().Be(90);
            f.SessionPlanReader.Requests.Should().HaveCount(planRequests);
            f.Audit.Events.Should().NotContain(item =>
                string.Equals(item.ActionId, "configuration.session-retention", StringComparison.Ordinal));
        }
        else
        {
            f.Audit.Events.Should().Contain(item =>
                string.Equals(item.ActionId, "configuration.session-retention", StringComparison.Ordinal)
                && item.Outcome == SecurityAuditOutcome.Requested, "the spoken confirm reached the save");
            f.Audit.Events.Should().NotContain(item =>
                string.Equals(item.ActionId, "configuration.session-retention", StringComparison.Ordinal)
                && item.Outcome == SecurityAuditOutcome.Succeeded);
        }

        f.Audit.BeforeWrite = null;
        f.SessionRetentionPreferences.Failure = null;
        f.Dispatcher.DeferPosts = false;
        await main.RefreshSessionRetentionCommand.ExecuteAsync();
        main.SessionRetentionStatus.Should().Contain("Saved on this device").And.Contain("7").And.Contain("90");
        main.SavedSessionArchiveDays.Should().Be(7);
        await main.DisposeAsync();
    }

    private static async Task<Fixture> SavedRetentionHost(bool spoken = false)
    {
        var fixture = new Fixture(enableSessionRetention: true, enableDiagnosticRetention: true,
            enableSessionRetentionPlanner: true, enableQuestionReplies: spoken, enableConversationalReplies: spoken,
            prepareSessionRetention: (configuration, preferences) =>
            {
                preferences.Value = new(7, 90);
                configuration.Observe();
            });
        if (spoken)
        {
            fixture.ConversationalPreferences.Value = true;
            fixture.ConversationalConfiguration!.Observe();
            fixture.ViewModel.BindSessionRoutingCaptureRelease(
                Kora.Application.Voice.HandsFreeVoiceContinuation.CaptureRelease.Preserved);
        }
        fixture.VoiceConsent.Consent = true;
        fixture.Voice.Microphones = [new("mic", "Synthetic headset")];
        fixture.Voice.DefaultMicrophoneId = "mic";
        fixture.ViewModel.BindVoiceOwnershipGate(static () => true);
        await fixture.ViewModel.InitializeAsync();
        BindSessions(fixture);
        fixture.ViewModel.BindDiagnosticRetentionNativeLifetime(static () => true);
        fixture.ViewModel.BindSessionRetentionNativeLifetime(static () => true);
        return fixture;
    }

    private sealed class FakeSessionRetentionPreferences : ISessionRetentionPreferences
    {
        internal SessionRetentionSettings? Value { get; set; }
        internal Exception? Failure { get; set; }
        public SessionRetentionSettings? Load() => Failure is { } failure ? throw failure : Value;
        public SessionRetentionSettings? ReadBack() => Load();
        public void BeginWrite() { }
        public void ConfirmWrite() { }
        public void Save(SessionRetentionSettings settings) => Value = settings;
        public void Reset() => Value = null;
    }
}
