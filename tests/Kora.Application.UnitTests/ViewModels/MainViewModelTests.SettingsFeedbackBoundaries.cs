using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Application.UnitTests.Configuration;
using Kora.Application.ViewModels;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("status")]
    [InlineData("owner")]
    public async Task PowerShell_setup_feedback_retires_when_its_original_status_or_owner_changes(string loss)
    {
        var f = new Fixture();
        await using var main = f.ViewModel;
        var owner = 1L;
        main.BindCallOwnershipGate(static () => true, () => owner);
        f.Probe.Status = new(f.PowerShell.TaskId, f.PowerShell.TaskName,
            DependencyReadiness.Missing, "PowerShell is not installed.");
        await main.InitializeAsync();
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);
        var action = main.PowerShellSetupAction!;
        action.Should().NotBeNull();

        if (loss is "status")
        {
            f.Probe.Status = f.Probe.Status with { Readiness = DependencyReadiness.Ready, Detail = "PowerShell is ready." };
            await main.DetectMicrophonesAsync();
        }
        else { owner++; }

        main.PowerShellSetupAction.Should().BeNull();
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => main.ExecutePowerShellSetupActionAsync(action));

        presenter.Filters.Should().BeEmpty();
        main.Transcript.Should().StartWith("Settings were not opened because the message or app access changed.");
        main.IsPowerShellSetupActive.Should().BeFalse();
        f.PowerShell.InstallCalls.Should().Be(0);
        f.Voice.StartCalls.Should().Be(0);
        f.Audit.Events.Should().NotContain(entry => entry.ActionId == "powershell.install");
    }

    [Theory]
    [InlineData(ResponseActionKind.OpenVoiceSettings)]
    [InlineData(ResponseActionKind.OpenDiagnostics)]
    [InlineData((ResponseActionKind)int.MaxValue)]
    public async Task Non_navigation_response_publication_is_atomic_and_cannot_replace_or_execute_current_recovery(
        ResponseActionKind kind)
    {
        var f = new Fixture();
        await using var main = f.ViewModel;
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);
        var currentAction = new ResponseAction(ResponseActionKind.OpenSettings, "Review microphone",
            "settings.speech-audio.input.device");
        main.ReportHostInteractionFailure("Microphone needs review.", "Review the selected microphone.", [currentAction]);
        var actions = main.ResponseActions;
        var feedback = main.ResponseFeedback!;
        var title = main.ResponseTitle;
        var body = main.ResponseBody;
        var action = new ResponseAction(kind, "Review voice");

        FluentActions.Invoking(() => main.ReportHostInteractionFailure("Voice setup needs review.", [action]))
            .Should().Throw<ArgumentException>();
        main.ResponseActions.Should().BeSameAs(actions);
        main.ResponseActions.Should().ContainSingle().Which.Should().BeSameAs(currentAction);
        main.ResponseFeedback.Should().BeSameAs(feedback);
        feedback.IsCurrent.Should().BeTrue();
        main.ResponseTitle.Should().Be(title);
        main.ResponseBody.Should().Be(body);

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => main.ExecuteResponseActionAsync(action));

        presenter.Filters.Should().BeEmpty();
        main.ResponseFeedback.Should().BeSameAs(feedback);
        feedback.IsCurrent.Should().BeTrue();
        main.ResponseTitle.Should().Be(title);
        main.ResponseBody.Should().Be(body);

        main.HasVoiceConsent.Should().BeFalse();
        main.IsVoiceEnabled.Should().BeFalse();
        f.VoiceConsent.Consent.Should().BeTrue();
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
        f.Preferences.SavedProviderId.Should().BeNull();
        f.Preferences.SavedVoiceId.Should().BeNull();
        f.AudioPreferences.MicrophoneId.Should().BeNull();
        f.Audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task Complete_device_lists_with_a_missing_saved_voice_link_to_the_actual_speech_voice_setting()
    {
        var f = new Fixture();
        await using var main = f.ViewModel;
        f.Voice.Microphones = [new MicrophoneDevice("mic", "Headset")];
        f.Voice.DefaultMicrophoneId = "mic";
        f.Preferences.VoiceId = "removed-voice";
        await main.InitializeAsync();
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);

        main.Microphones.Should().NotBeEmpty();
        main.Voices.Should().NotBeEmpty();
        main.OutputDevices.Should().NotBeEmpty();
        main.SelectedVoice.Should().BeNull();
        main.ResponseTitle.Should().Be("Speech output is unavailable.");
        main.ResponseBody.Should().Contain("The selected speech provider or voice is unavailable.");
        var action = main.ResponseActions.Should().ContainSingle().Which;
        action.SettingsPath.Should().Be("settings.speech-audio.output.voice");

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => main.ExecuteResponseActionAsync(action));

        presenter.Filters.Should().Equal("settings.speech-audio.output.voice");
        f.Preferences.VoiceId.Should().Be("removed-voice");
        f.Preferences.SavedVoiceId.Should().BeNull();
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(SetupTaskState.Queued, "is queued.")]
    [InlineData(SetupTaskState.Failed, "did not finish.")]
    public async Task Pending_setup_progress_reports_the_observed_state_and_only_links_to_readiness(
        SetupTaskState state, string description)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        const string id = "pending.setup";
        const string detail = "Review the prepared setup step before continuing.";
        f.Bootstrapper.Tasks.Reconcile(new(id, "Speech components", DependencyReadiness.Missing, detail));
        f.Bootstrapper.Tasks.Update(id, state, detail);
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);

        var reply = await main.RunChatCommandAsync("Kora, show task progress");

        reply.Title.Should().Be("No setup task is running.");
        reply.Body.Should().Contain("Speech components " + description + " " + detail)
            .And.Contain("Open Readiness to review the setup step.");
        var action = reply.Actions.Should().ContainSingle().Which;
        action.SettingsPath.Should().Be("settings.readiness");
        main.ResponseActions.Should().ContainSingle().Which.Should().BeSameAs(action);
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => main.ExecuteResponseActionAsync(action));

        presenter.Filters.Should().Equal("settings.readiness");
        f.Bootstrapper.Tasks.ActiveTask.Should().BeNull();
        f.Bootstrapper.Tasks.Tasks.Single(task => string.Equals(task.Id, id, StringComparison.Ordinal)).State.Should().Be(state);
        f.PowerShell.InstallCalls.Should().Be(0);
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("provider")]
    [InlineData("audit")]
    [InlineData("diagnostic")]
    [InlineData("session")]
    public async Task Whole_settings_feedback_cannot_navigate_while_an_exact_configuration_proposal_is_pending(
        string proposal)
    {
        var f = new Fixture(enableProviderProfiles: true, enableAuditRetention: true, enableAuditImpact: true,
            enableDiagnosticRetention: true, enableDiagnosticImpact: true,
            enableSessionRetention: true, enableSessionRetentionPlanner: true);
        await using var output = f.OutputAdmission;
        await using var audit = f.AuditAdmission;
        await using var diagnostics = f.DiagnosticAdmission;
        await using var main = f.ViewModel;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfileCatalogue.FieldCatalogue = true;
        f.ProfilePreferences.Value = new(ProviderService.Local, [ProviderProfileFieldConfigurationTests.BaseTuple()]);
        await main.InitializeAsync();
        main.BindAuditRetentionNativeLifetime(static () => true);
        main.BindDiagnosticRetentionNativeLifetime(static () => true);
        main.BindSessionRetentionNativeLifetime(static () => true);
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);
        var action = new ResponseAction(ResponseActionKind.OpenSettings, "Open Settings", "settings");
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => main.ExecuteSettingsFeedbackActionAsync(action, static () => true));
        presenter.Filters.Should().Equal("settings");
        presenter.Filters.Clear();

        switch (proposal)
        {
            case "provider":
                await f.RunAsync("set settings.providers.context to exact-window for account at 1");
                main.ProviderFieldConfirmationId.Should().NotBeNull();
                main.CanConfirmProviderField.Should().BeTrue();
                break;
            case "audit":
                main.ProposedAuditImpactDays = 30;
                await main.PreviewAuditImpactCommand.ExecuteAsync();
                main.AuditImpactPreviewStatus.Should().Contain("Proposed storage period: 30 days.");
                f.ImpactReader.Requests.Should().NotBeEmpty();
                break;
            case "diagnostic":
                main.ProposedDiagnosticImpactDays = 1;
                await main.PreviewDiagnosticImpactCommand.ExecuteAsync();
                main.DiagnosticImpactPreviewStatus.Should().Contain("Proposed storage period: 1 days.");
                f.DiagnosticImpactReader.Requests.Should().NotBeEmpty();
                break;
            case "session":
                await main.RefreshSessionRetentionCommand.ExecuteAsync();
                main.ProposedSessionArchiveDays = 2;
                main.ProposedSessionDeleteDays = 30;
                main.CanPreviewSessionRetention.Should().BeTrue();
                await main.PreviewSessionRetentionCommand.ExecuteAsync();
                main.SessionRetentionPlanStatus.Should().Contain("Proposed limits: archive after 2 inactive days; delete after 30.");
                f.SessionPlanReader.Requests.Should().NotBeEmpty();
                break;
        }
        var profileWrites = f.ProfilePreferences.Writes;
        var auditEvents = f.Audit.Events.Count;
        var title = main.ResponseTitle;
        var body = main.ResponseBody;

        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => main.ExecuteSettingsFeedbackActionAsync(action, static () => true));

        presenter.Filters.Should().BeEmpty();
        main.Transcript.Should().StartWith("Settings were not opened because the message or app access changed.");
        main.ResponseTitle.Should().Be(title);
        main.ResponseBody.Should().Be(body);
        f.ProfilePreferences.Writes.Should().Be(profileWrites).And.Be(0);
        f.AuditPreferences.Value.Should().BeNull();
        f.DiagnosticPreferences.Value.Should().BeNull();
        f.SessionRetentionPreferences.Value.Should().BeNull();
        f.Audit.Events.Should().HaveCount(auditEvents);
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
    }
}
