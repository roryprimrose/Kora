using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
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
    [InlineData(false, "current")]
    [InlineData(false, "proposal")]
    [InlineData(false, "owner")]
    [InlineData(false, "native")]
    [InlineData(true, "current")]
    [InlineData(true, "proposal")]
    [InlineData(true, "owner")]
    [InlineData(true, "native")]
    public async Task Missing_record_preview_feedback_is_inert_and_requires_its_original_proposal_and_owner(
        bool diagnostic, string loss)
    {
        var f = new Fixture();
        await using var main = f.ViewModel;
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);
        var owner = 1L;
        main.BindCallOwnershipGate(static () => true, () => owner);
        var path = diagnostic ? "settings.logging.diagnostics.sqlite-diagnostic-retention-days"
            : "settings.logging.security-audit.audit-retention-days";
        var feedback = ReadInertStatusFeedback(f,
            () => diagnostic ? main.DiagnosticImpactPreviewStatusFeedback : main.AuditImpactPreviewStatusFeedback,
            diagnostic ? "Open diagnostic record storage" : "Open security record storage", path);
        f.ImpactReader.Requests.Should().BeEmpty();
        f.DiagnosticImpactReader.Requests.Should().BeEmpty();

        if (loss is "proposal")
        {
            if (diagnostic) { main.ProposedDiagnosticImpactDays = 1; }
            else { main.ProposedAuditImpactDays = 30; }
        }
        if (loss is "owner") { owner++; }
        feedback.IsCurrent.Should().Be(loss is not ("proposal" or "owner"));
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(main, feedback.Actions.Single(), () => loss is not "native"));

        presenter.Filters.Should().Equal(loss is "current" ? [path] : Array.Empty<string>());
        f.AuditPreferences.Value.Should().BeNull();
        f.DiagnosticPreferences.Value.Should().BeNull();
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Available_record_previews_do_not_offer_missing_service_recovery_before_any_scan()
    {
        var f = new Fixture(enableAuditRetention: true, enableAuditImpact: true,
            enableDiagnosticRetention: true, enableDiagnosticImpact: true);
        await using var audit = f.AuditAdmission;
        await using var diagnostics = f.DiagnosticAdmission;
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        main.BindAuditRetentionNativeLifetime(static () => true);
        main.BindDiagnosticRetentionNativeLifetime(static () => true);

        main.AuditImpactPreviewStatusFeedback.Should().BeNull();
        main.DiagnosticImpactPreviewStatusFeedback.Should().BeNull();
        f.ImpactReader.Requests.Should().BeEmpty();
        f.DiagnosticImpactReader.Requests.Should().BeEmpty();
        f.AuditPreferences.Value.Should().BeNull();
        f.DiagnosticPreferences.Value.Should().BeNull();
    }

    [Theory]
    [InlineData("current")]
    [InlineData("restored")]
    [InlineData("native")]
    public async Task Disconnected_microphone_feedback_never_selects_a_replacement_and_retires_when_devices_return(string loss)
    {
        var f = CreateVoicePrivacyFixture();
        await using var main = f.ViewModel;
        main.MicrophoneChoiceFeedback.Should().BeNull("no microphone choice has been observed yet");
        await main.InitializeAsync();
        main.MicrophoneChoiceFeedback.Should().BeNull();
        f.Voice.Microphones = [];
        f.Voice.DefaultMicrophoneId = null;
        await main.RefreshMicrophonesAsync();
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);
        var feedback = ReadInertStatusFeedback(f, () => main.MicrophoneChoiceFeedback,
            "Open microphone settings", "settings.speech-audio.input.device");

        if (loss is "restored")
        {
            f.Voice.Microphones = [new("mic", "Headset")];
            f.Voice.DefaultMicrophoneId = "mic";
            await main.RefreshMicrophonesAsync();
            main.MicrophoneChoiceFeedback.Should().BeNull();
        }
        feedback.IsCurrent.Should().Be(loss is not "restored");
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(main, feedback.Actions.Single(), () => loss is not "native"));

        presenter.Filters.Should().Equal(loss is "current" ? ["settings.speech-audio.input.device"] : Array.Empty<string>());
        f.AudioPreferences.MicrophoneId.Should().BeNull();
        main.SelectedMicrophone.Should().BeSameAs(SystemAudioDevices.Microphone);
        f.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("current")]
    [InlineData("recovered")]
    [InlineData("native")]
    [InlineData("rebind")]
    public async Task Automatic_startup_error_feedback_requires_the_original_error_and_visible_native_control(string loss)
    {
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        var f = new Fixture(logonStartupConfiguration: startup.Service);
        await using var main = f.ViewModel;
        var visible = true;
        main.BindLogonStartupNativeLifetime(() => visible);
        await main.LogonStartupUpdate;
        main.LogonStartupNoteFeedback.Should().BeNull();
        startup.Registration.BeforeWrite = () => throw new IOException("Synthetic startup registration failure");
        main.IsLogonStartupEnabled = true;
        await main.LogonStartupUpdate;
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);
        var feedback = ReadInertStatusFeedback(f, () => main.LogonStartupNoteFeedback,
            "Open automatic startup", "settings.appearance.startup.autostart");

        if (loss is "native") { visible = false; }
        if (loss is "rebind") { main.BindLogonStartupNativeLifetime(static () => false); }
        if (loss is "recovered")
        {
            startup.Registration.BeforeWrite = null;
            main.BindLogonStartupNativeLifetime(() => visible);
            await main.LogonStartupUpdate;
            main.LogonStartupNoteFeedback.Should().BeNull();
        }
        feedback.IsCurrent.Should().Be(loss is "current");
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(main, feedback.Actions.Single(), TestContext.Current.CancellationToken));

        presenter.Filters.Should().Equal(loss is "current" ? ["settings.appearance.startup.autostart"] : Array.Empty<string>());
        startup.Preferences.Writes.Should().Be(0);
        startup.Registration.Writes.Should().Be(0);
        f.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("current")]
    [InlineData("recovered")]
    [InlineData("native")]
    [InlineData("rebind")]
    public async Task Startup_display_error_feedback_cannot_outlive_a_recovered_or_rebound_setting(string loss)
    {
        await using var startup = new StartupPresentationConfigurationServiceTests.Fixture();
        var f = new Fixture(startupPresentationConfiguration: startup.Service);
        await using var main = f.ViewModel;
        var visible = true;
        main.BindStartupPresentationNativeLifetime(() => visible);
        await main.StartupPresentationUpdate;
        main.StartupPresentationNoteFeedback.Should().BeNull();
        startup.Preferences.LoadFailure = new IOException("Synthetic presentation read failure");
        main.BindStartupPresentationNativeLifetime(() => visible);
        await main.StartupPresentationUpdate;
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);
        var feedback = ReadInertStatusFeedback(f, () => main.StartupPresentationNoteFeedback,
            "Open startup display", "settings.appearance.startup.presentation");

        if (loss is "native") { visible = false; }
        if (loss is "rebind") { main.BindStartupPresentationNativeLifetime(static () => false); }
        if (loss is "recovered")
        {
            startup.Preferences.LoadFailure = null;
            main.BindStartupPresentationNativeLifetime(() => visible);
            await main.StartupPresentationUpdate;
            main.StartupPresentationNoteFeedback.Should().BeNull();
        }
        feedback.IsCurrent.Should().Be(loss is "current");
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(main, feedback.Actions.Single(), TestContext.Current.CancellationToken));

        presenter.Filters.Should().Equal(loss is "current" ? ["settings.appearance.startup.presentation"] : Array.Empty<string>());
        startup.Preferences.Writes.Should().Be(0);
        f.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("unconfigured", false)]
    [InlineData("unset", false)]
    [InlineData("unconfirmed", false)]
    [InlineData("stale-selection", false)]
    [InlineData("authentication", false)]
    [InlineData("models", false)]
    [InlineData("empty", true)]
    [InlineData("source", true)]
    [InlineData("catalogue", true)]
    [InlineData("native", true)]
    public async Task Provider_recovery_is_only_for_an_observed_empty_catalogue_and_keeps_saved_choices(
        string state, bool offersRecovery)
    {
        var f = new Fixture(enableProviderProfiles: state is not "unconfigured");
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        main.ProviderSelectedServiceStatusFeedback.Should().BeNull();
        f.ProfileCatalogue.Status = state is "authentication" ? ProviderCatalogueStatus.AuthenticationRequired
            : state is "models" ? ProviderCatalogueStatus.Current : ProviderCatalogueStatus.Unavailable;
        await main.InitializeAsync();
        if (state is "unconfigured")
        {
            main.ProviderSelectedServiceStatusFeedback.Should().BeNull();
            main.ProviderServiceChoices.Should().BeEmpty();
            f.ProfilePreferences.Writes.Should().Be(0);
            f.Voice.StartCalls.Should().Be(0);
            return;
        }
        await f.RunAsync("get settings.providers.profile");
        main.SelectedProviderServiceChoice = main.ProviderServiceChoices.Single(choice =>
            choice.Service == (state is "unset" ? ProviderService.Unset : ProviderService.Claude));
        if (state is "unconfirmed" or "stale-selection")
        {
            var observedChoice = main.SelectedProviderServiceChoice;
            f.AppProviderConfiguration!.HoldUnavailable();
            main.ProviderServiceChoices.Should().BeEmpty();
            if (state is "stale-selection") { main.SelectedProviderServiceChoice = observedChoice; }
        }
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);
        if (!offersRecovery)
        {
            main.ProviderSelectedServiceStatusFeedback.Should().BeNull();
            f.ProfilePreferences.Writes.Should().Be(0);
            f.Voice.StartCalls.Should().Be(0);
            return;
        }
        var feedback = ReadInertStatusFeedback(f, () => main.ProviderSelectedServiceStatusFeedback,
            "Open readiness settings", "settings.readiness");
        var observations = f.ProfileCatalogue.Calls;
        if (state is "source")
        {
            main.SelectedProviderServiceChoice = main.ProviderServiceChoices.Single(choice => choice.Service == ProviderService.Copilot);
        }
        if (state is "catalogue")
        {
            f.AppProviderConfiguration!.HoldUnavailable();
            main.ProviderSelectedServiceStatusFeedback.Should().BeNull();
        }
        feedback.IsCurrent.Should().Be(state is not ("source" or "catalogue"));
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(main, feedback.Actions.Single(), () => state is not "native"));

        presenter.Filters.Should().Equal(state is "empty" ? ["settings.readiness"] : Array.Empty<string>());
        f.ProfileCatalogue.Calls.Should().Be(observations);
        f.ProfilePreferences.Writes.Should().Be(0);
        f.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("current")]
    [InlineData("disposed")]
    [InlineData("native")]
    public async Task Missing_caption_service_feedback_does_not_enable_captions_or_survive_host_disposal(string loss)
    {
        var available = new Fixture(enableSpeechText: true);
        await using var admission = available.OutputAdmission;
        await using var availableMain = available.ViewModel;
        await availableMain.InitializeAsync();
        availableMain.SpeechTextConfigurationStatusFeedback.Should().BeNull();
        var f = new Fixture();
        await using var main = f.ViewModel;
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);
        var feedback = ReadInertStatusFeedback(f, () => main.SpeechTextConfigurationStatusFeedback,
            "Open caption settings", "settings.responses.presentation.speech-text");
        if (loss is "disposed") { await main.DisposeAsync(); }
        feedback.IsCurrent.Should().Be(loss is not "disposed");
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(main, feedback.Actions.Single(), () => loss is not "native"));

        presenter.Filters.Should().Equal(loss is "current" ? ["settings.responses.presentation.speech-text"] : Array.Empty<string>());
        f.CaptionPreferences.Mode.Should().BeNull();
        f.CaptionPreferences.Options.Should().BeNull();
        f.Voice.StartCalls.Should().Be(0);
        f.TextToSpeech.SpeakCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("current")]
    [InlineData("owner")]
    [InlineData("native")]
    public async Task Tray_consent_feedback_is_available_before_initialization_without_granting_listening_permission(string loss)
    {
        var f = CreateVoicePrivacyFixture(false);
        await using var main = f.ViewModel;
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);
        ReadInertStatusFeedback(f, () => main.TrayInputStatusFeedback,
            "Open listening permission", "settings.speech-audio.input.listening-permission");
        presenter.Filters.Should().BeEmpty();
        f.VoiceConsent.Consent.Should().BeFalse();
        f.Voice.StartCalls.Should().Be(0);
        await main.InitializeAsync();
        var feedback = ReadInertStatusFeedback(f, () => main.TrayInputStatusFeedback,
            "Open listening permission", "settings.speech-audio.input.listening-permission");
        if (loss is "owner") { main.BindCallOwnershipGate(static () => false); }
        feedback.IsCurrent.Should().Be(loss is not "owner");
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(main, feedback.Actions.Single(), () => loss is not "native"));

        presenter.Filters.Should().Equal(loss is "current" ? ["settings.speech-audio.input.listening-permission"] : Array.Empty<string>());
        f.VoiceConsent.Consent.Should().BeFalse();
        main.HasVoiceConsent.Should().BeFalse();
        f.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("consent")]
    [InlineData("catalogue")]
    [InlineData("exit")]
    public async Task Listening_permission_feedback_disappears_when_its_original_recovery_is_no_longer_current(string loss)
    {
        var f = CreateVoicePrivacyFixture(false);
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        await main.DependencyStartupCheck.WaitAsync(TestContext.Current.CancellationToken);
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);
        var feedback = main.TrayInputStatusFeedback!;
        feedback.Should().NotBeNull();
        if (loss is "owner") { main.BindCallOwnershipGate(static () => false); }
        if (loss is "consent") { await main.SetVoiceConsentAsync(true); }
        if (loss is "catalogue")
        {
            f.Voice.GetMicrophonesException = new IOException("private catalogue detail");
            await main.DetectMicrophonesAsync();
        }
        if (loss is "exit") { await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, main.ExitAsync); }

        main.TrayInputStatusFeedback.Should().BeNull();
        feedback.IsCurrent.Should().BeFalse();
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(main, feedback.Actions.Single()));
        presenter.Filters.Should().BeEmpty();
        main.HasVoiceConsent.Should().Be(loss is "consent");
        f.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("current")]
    [InlineData("recovered")]
    [InlineData("native")]
    public async Task Wake_word_startup_failure_feedback_is_inert_and_retires_after_an_explicit_setting_change(string loss)
    {
        var wake = CreateWakeWordFixture(Kora.Core.Voice.SpeechInputProfileCatalogue.NativeWakeSelection);
        var f = wake.Fixture;
        await using var configuration = f.InputConfiguration!;
        await using var voice = wake.Voice();
        await using var main = f.ViewModel;
        main.WakeWordStatusFeedback.Should().BeNull();
        wake.Data.Store.State = new(false, false, SpeechComponentOwnership.Missing, "missing");
        await main.InitializeAsync();
        await main.WakeWordStartupCheck;
        BindWakeWordSettings(main);
        main.IsWakeWordOn.Should().BeTrue("failed verification retains the saved choice, not capture authority");
        main.HasWakeWordFailure.Should().BeTrue();
        var presenter = new SettingsNavigationFake();
        main.BindSettingsSectionNavigation(presenter);
        var inspections = wake.Data.Store.Inspections;
        var prepares = wake.Data.Store.Prepares;
        var feedback = ReadInertStatusFeedback(f, () => main.WakeWordStatusFeedback,
            "Open automatic listening settings", "settings.speech-audio.input.automatic-listening");
        wake.Data.Store.Inspections.Should().Be(inspections);
        wake.Data.Store.Prepares.Should().Be(prepares);
        if (loss is "recovered")
        {
            await main.TurnWakeWordOffCommand.ExecuteAsync();
            main.WakeWordStatusFeedback.Should().BeNull();
        }
        feedback.IsCurrent.Should().Be(loss is not "recovered");
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => feedback.ExecuteAsync(main, feedback.Actions.Single(), () => loss is not "native"));

        presenter.Filters.Should().Equal(loss is "current" ? ["settings.speech-audio.input.automatic-listening"] : Array.Empty<string>());
        f.Voice.StartCalls.Should().Be(0);
    }

    private static SettingsFeedbackActions ReadInertStatusFeedback(Fixture f,
        Func<SettingsFeedbackActions?> read, string label, string path)
    {
        var title = f.ViewModel.ResponseTitle;
        var body = f.ViewModel.ResponseBody;
        var transcript = f.ViewModel.Transcript;
        var events = f.Events.ToArray();
        var windows = f.WindowActions.ToArray();
        var audit = f.Audit.Events.ToArray();
        var microphone = f.AudioPreferences.MicrophoneId;
        var consent = f.VoiceConsent.Consent;
        var starts = f.Voice.StartCalls;
        var speech = f.TextToSpeech.SpeakCalls;
        var profileWrites = f.ProfilePreferences.Writes;
        var observations = f.ProfileCatalogue.Calls;
        var feedback = read()!;
        read().Should().NotBeNull();
        feedback.Should().NotBeNull();
        feedback.IsCurrent.Should().BeTrue();
        var action = feedback.Actions.Should().ContainSingle().Which;
        action.Kind.Should().Be(ResponseActionKind.OpenSettings);
        action.Label.Should().Be(label);
        action.SettingsPath.Should().Be(path);
        f.ViewModel.ResponseTitle.Should().Be(title);
        f.ViewModel.ResponseBody.Should().Be(body);
        f.ViewModel.Transcript.Should().Be(transcript);
        f.Events.Should().Equal(events);
        f.WindowActions.Should().Equal(windows);
        f.Audit.Events.Should().Equal(audit);
        f.AudioPreferences.MicrophoneId.Should().Be(microphone);
        f.VoiceConsent.Consent.Should().Be(consent);
        f.Voice.StartCalls.Should().Be(starts);
        f.TextToSpeech.SpeakCalls.Should().Be(speech);
        f.ProfilePreferences.Writes.Should().Be(profileWrites);
        f.ProfileCatalogue.Calls.Should().Be(observations);
        return feedback;
    }
}
