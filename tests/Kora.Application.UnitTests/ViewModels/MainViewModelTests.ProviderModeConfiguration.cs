using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(ModelProviderMode.HostedPreferred)]
    public async Task CurrentProvidersPresentationPreparesStaticModesAndRetiredChoicesWithoutProviderIo(ModelProviderMode? saved)
    {
        var f = new Fixture(enableProviderModeConfiguration: true, enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        if (saved is { } mode) { f.ProviderPreferences.Save(mode); }
        await main.InitializeAsync();
        main.NeedsProviderModePreparation.Should().BeTrue();
        await main.PrepareProviderModeAsync(static () => true, TestContext.Current.CancellationToken);
        main.NeedsProviderModePreparation.Should().BeFalse();
        main.ProviderModeChoices.Select(choice => choice.Mode).Should().Equal(ModelProviderModePreference.Choices);
        main.SelectedProviderModeChoice!.Mode.Should().Be(saved ?? ModelProviderModePreference.Default);
        var retired = main.SelectedProviderModeChoice;
        await f.RunAsync("set settings.providers.default-mode to LocalFirst");
        main.NeedsProviderModePreparation.Should().BeTrue();
        await main.PrepareProviderModeAsync(static () => false, TestContext.Current.CancellationToken);
        main.ProviderModeChoices.Should().BeEmpty("a hidden view cannot issue native choices");
        await main.PrepareProviderModeAsync(static () => true, TestContext.Current.CancellationToken);
        main.SelectedProviderModeChoice!.Mode.Should().Be(ModelProviderMode.LocalFirst);
        main.SelectedProviderModeChoice.Should().NotBeSameAs(retired);
        f.ProfileCatalogue.Calls.Should().Be(0);
        f.ProfilePreferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("visible")]
    [InlineData("hidden")]
    [InlineData("disposed")]
    public async Task ProviderModeReadFailureDoesNotSaveOrPublishFeedbackToARetiredView(string phase)
    {
        var f = new Fixture(enableProviderModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        var visible = true;
        var before = main.ResponseBody;
        f.ProviderPreferences.BeforeLoad = () =>
        {
            if (phase is "hidden") { visible = false; }
            if (phase is "disposed") { main.Dispose(); }
        };
        f.ProviderPreferences.LoadException = new IOException("Synthetic preference read failure");

        await main.PrepareProviderModeAsync(() => visible, TestContext.Current.CancellationToken);

        main.ProviderModeChoices.Should().BeEmpty();
        f.ProviderPreferences.Mode.Should().BeNull();
        if (phase is "visible")
        {
            main.ResponseTitle.Should().Be("AI service mode couldn't be read.");
            main.ResponseBody.Should().NotContain("Synthetic");
        }
        else { main.ResponseBody.Should().Be(before); }
    }

    [Fact]
    public async Task NativeTypedAndActivatedProviderSettingsSharePersistenceWithoutDispatch()
    {
        var f = new Fixture(enableProviderModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        f.Voice.Microphones = [new MicrophoneDevice("voice-fixture", "Synthetic microphone")];
        f.Voice.DefaultMicrophoneId = "voice-fixture";
        await f.ViewModel.InitializeAsync();
        f.TextToSpeech.ClearSpokenResponse();
        await f.RunAsync("Kora, list provider settings");
        f.ViewModel.ResponseBody.Should().Contain("\"source\":\"default\"").And.Contain("\"desired\":\"LocalOnly\"");
        await f.RunAsync("set settings.providers.default-mode to HostedPreferred");
        f.ProviderPreferences.Mode.Should().Be(ModelProviderMode.HostedPreferred);
        await f.RunAsync("get settings.providers.default-mode");
        f.ViewModel.ResponseBody.Should().Contain("\"saved\":\"HostedPreferred\"");
        await f.ViewModel.RefreshProviderModeCommand.ExecuteAsync();
        f.ViewModel.SelectedProviderModeChoice = f.ViewModel.ProviderModeChoices.Single(choice => choice.Mode == ModelProviderMode.LocalFirst);
        await f.ViewModel.SaveProviderModeCommand.ExecuteAsync();
        f.ProviderPreferences.Mode.Should().Be(ModelProviderMode.LocalFirst);
        await f.ViewModel.ResetProviderModeCommand.ExecuteAsync();
        f.ProviderPreferences.Mode.Should().Be(ModelProviderMode.LocalOnly);
        await f.RaiseActivatedTranscriptAsync("Kora, set settings.providers.default-mode to LocalFirst", 1);
        f.ProviderPreferences.Mode.Should().Be(ModelProviderMode.LocalFirst);
        f.Voice.StartedPhrases.Should().Contain("set settings.providers.default-mode to HostedPreferred");
        f.TextToSpeech.SpokenText.Should().BeNull();

        f.ProviderPreferences.Pending.Should().BeFalse();
        f.OutputPreferences.SavedMode.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DirectVoiceSettingsPreserveOriginalChannelAndProtectedCallRefusal(bool protectedCall)
    {
        var f = new Fixture(enableProviderModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        f.Voice.Microphones = [new MicrophoneDevice("voice-fixture", "Synthetic microphone")];
        f.Voice.DefaultMicrophoneId = "voice-fixture";
        await f.ViewModel.InitializeAsync();
        if (protectedCall) { f.CallState.SetState(CallState.Unknown); await f.Dispatcher.LastInvocation; }
        HostActivity.Current.Should().BeNull();
        await f.ViewModel.ExecuteProviderModeCommandAsync(new(AppearanceCommandOperation.Reset), SecurityAuditInitiator.VoiceCommand,
            cancellationToken: TestContext.Current.CancellationToken);
        f.ProviderPreferences.Mode.Should().Be(protectedCall ? null : ModelProviderMode.LocalOnly);
        f.ViewModel.ResponseBody.Should().Contain(protectedCall ? "\"outcome\":\"denied\"" : "\"outcome\":\"saved\"");

    }

    public sealed class FakeProviderPreferences : IModelProviderModePreferences
    {
        public ModelProviderMode? Mode { get; private set; }
        public bool Pending { get; private set; }
        public Exception? LoadException { get; set; }
        public Exception? SaveException { get; set; }
        public Action? BeforeSave { get; set; }
        public Action? BeforeLoad { get; set; }
        public ModelProviderMode? Load()
        {
            BeforeLoad?.Invoke();
            return LoadException is { } exception ? throw exception : Pending ? throw new InvalidDataException() : Mode;
        }
        public ModelProviderMode? ReadBack() => Mode;
        public void BeginWrite() => Pending = true;
        public void Save(ModelProviderMode mode)
        {
            BeforeSave?.Invoke();
            if (SaveException is { } exception) { throw exception; }
            Mode = mode;
        }
        public void ConfirmWrite() => Pending = false;
    }

    [Fact]
    public async Task MissingDisposedInvalidAndCancelledProviderControlsNeverInferOrSave()
    {
        var missing = new Fixture();
        missing.ViewModel.ProviderModeChoices.Should().BeEmpty();
        missing.ViewModel.ProviderModeConfigurationStatus.Should().Contain("unavailable");
        await missing.RunAsync("reset settings.providers.default-mode");
        var f = new Fixture(enableProviderModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.Invoking(model => model.SaveProviderModeCommand.ExecuteAsync()).Should().ThrowAsync<InvalidOperationException>();
        await f.ViewModel.RefreshProviderModeCommand.ExecuteAsync();
        f.ViewModel.ProviderModeConfigurationStatus.Should().Contain("On-device only for new sessions");
        await f.RunAsync("set settings.providers.default-mode to 1");
        f.ViewModel.ResponseTitle.Should().Be("Clarify the provider setting.");
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await f.ViewModel.ExecuteProviderModeCommandAsync(new(AppearanceCommandOperation.Reset),
            SecurityAuditInitiator.TypedCommand, cancellationToken: cancelled.Token);
        f.ViewModel.ProviderModeConfigurationStatus.Should().Be("This setting could not be used. Kora couldn't confirm the AI service mode, so it isn't shown and can't be changed. To check it again, choose Refresh from the actions menu beside the Providers heading (the gear icon at the top right of this page).");
        f.ViewModel.Dispose();
        await f.ViewModel.ResetProviderModeCommand.ExecuteAsync();
        f.ProviderPreferences.Mode.Should().BeNull();
        f.ViewModel.CanChangeProviderMode.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProviderPreferenceResultsPreserveCompleteSpeakingResponseIncludingWriteFailures(bool fail)
    {
        var f = new Fixture(enableProviderModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.RefreshProviderModeCommand.ExecuteAsync();
        f.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var speaking = f.RunAsync("what power action is pending");
        await f.TextToSpeech.SpeakStarted.Task;
        var body = f.ViewModel.ResponseBody;
        if (fail) { f.ProviderPreferences.SaveException = new IOException("owned atomic failure"); }
        f.ViewModel.SelectedProviderModeChoice = f.ViewModel.ProviderModeChoices.Single(choice => choice.Mode == ModelProviderMode.LocalFirst);
        await f.ViewModel.SaveProviderModeCommand.ExecuteAsync();
        // A typed command's exact readback goes to the transcript rather than replacing the spoken response.
        if (!fail)
        {
            await f.ViewModel.ExecuteProviderModeCommandAsync(new(AppearanceCommandOperation.Get), SecurityAuditInitiator.TypedCommand,
                cancellationToken: TestContext.Current.CancellationToken);
            f.ViewModel.Transcript.Should().Contain("\"outcome\":\"observed\"");
        }
        f.TextToSpeech.SpeakGate.TrySetResult();
        await speaking;
        f.ViewModel.ResponseBody.Should().Be(body);
        f.ViewModel.IsVisualResponseVisible.Should().BeTrue();
        f.ProviderPreferences.Mode.Should().Be(fail ? null : ModelProviderMode.LocalFirst);
        if (fail) { f.ViewModel.Transcript.Should().Contain("not confirmed"); }
    }

    [Theory]
    [InlineData("receipt")]
    [InlineData("disposed")]
    [InlineData("presentation")]
    [InlineData("no-subscriber")]
    public async Task ProviderPresentationRechecksLateOwnershipAndDisposal(string stage)
    {
        var f = new Fixture(subscribeToWindowActions: stage is not "no-subscriber", enableProviderModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (string.Equals(args.PropertyName, nameof(f.ViewModel.ProviderModeChoices), StringComparison.Ordinal))
            {
                if (stage is "receipt") { f.Session.IsUnlocked = false; }
                if (stage is "disposed") { f.ViewModel.Dispose(); }
            }
            if (stage is "presentation" && string.Equals(args.PropertyName, nameof(f.ViewModel.ResponseBody), StringComparison.Ordinal))
            { f.Session.IsUnlocked = false; }
        };
        await f.RunAsync("get settings.providers.default-mode");
        f.ProviderPreferences.Mode.Should().BeNull();
    }

    [Fact]
    public async Task ReentrantProviderCommandCannotAcquireCommittingPresentation()
    {
        var f = new Fixture(enableProviderModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        Task? reentrant = null;
        var notified = false;
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (notified || !string.Equals(args.PropertyName, nameof(f.ViewModel.CanChangeProviderMode), StringComparison.Ordinal)) { return; }
            notified = true;
            reentrant = f.RunAsync("reset settings.providers.default-mode");
        };
        await f.RunAsync("get settings.providers.default-mode");
        await reentrant!;
        f.ProviderPreferences.Mode.Should().BeNull();
    }

    [Fact]
    public async Task SettingsPageModeChangesKeepTheDropdownFilledAndShowNoRawJson()
    {
        var f = new Fixture(enableProviderModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        var (title, body) = (f.ViewModel.ResponseTitle, f.ViewModel.ResponseBody);
        await f.ViewModel.RefreshProviderModeCommand.ExecuteAsync();
        f.ViewModel.SelectedProviderModeChoice = f.ViewModel.ProviderModeChoices.Single(choice => choice.Mode == ModelProviderMode.LocalFirst);

        await f.ViewModel.SaveProviderModeCommand.ExecuteAsync();

        f.ProviderPreferences.Mode.Should().Be(ModelProviderMode.LocalFirst);
        (f.ViewModel.ResponseTitle, f.ViewModel.ResponseBody).Should().Be((title, body));
        f.ViewModel.SelectedProviderModeChoice!.Mode.Should().Be(ModelProviderMode.LocalFirst, "a save must not leave the dropdown blank");
        f.ViewModel.ProviderModeConfigurationStatus.Should().Be("Prefer on-device for new sessions. Saved on this device.");

        // A typed change retires the dropdown's choices without reading them again, so the page says how to fill it.
        await f.RunAsync("set settings.providers.default-mode to HostedPreferred");
        f.ViewModel.ProviderModeChoices.Should().BeEmpty();
        f.ViewModel.ProviderModeConfigurationStatus.Should().Be("Prefer online for new sessions. Saved on this device. To change it, choose "
            + "Refresh from the actions menu beside the Providers heading (the gear icon at the top right of this page).");
        f.ViewModel.ResponseTitle.Should().Be("Provider configuration.");
    }

    [Fact]
    public async Task ARefusedSettingsPageModeChangeSaysPlainlyThatNothingWasSaved()
    {
        var f = new Fixture(enableProviderModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.RefreshProviderModeCommand.ExecuteAsync();
        f.ViewModel.SelectedProviderModeChoice = f.ViewModel.ProviderModeChoices.Single(choice => choice.Mode == ModelProviderMode.LocalFirst);
        // A refusal at the commit itself, after the choice was checked, is the only way a Settings page change is refused.
        f.Audit.BeforeWrite = audit => { if (audit.Outcome == SecurityAuditOutcome.Requested) { ((Kora.Application.Communication.CallCommunicationPolicy)f.ViewModel.AuthorizationPolicyGate).HoldManualControlEvidenceUnavailable(); } };

        await f.ViewModel.SaveProviderModeCommand.ExecuteAsync();

        f.ProviderPreferences.Mode.Should().BeNull();
        f.ViewModel.ResponseTitle.Should().Be("AI service setting not saved.");
    }

    [Fact]
    public async Task UnreadProviderSettingsExplainWhyTheyAreNotShownAndHowToLoadThem()
    {
        var f = new Fixture(enableProviderModeConfiguration: true, enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;

        f.ViewModel.ProviderModeConfigurationStatus.Should().Be("This setting could not be used. I read AI service preferences when I first need them, for example when a session starts, "
            + "or when you ask, and neither has happened in this window yet. To read them now, choose Refresh from the actions menu beside the "
            + "Providers heading (the gear icon at the top right of this page).");
        f.ViewModel.ProviderProfileConfigurationStatus.Should().Be("This setting could not be used. I check your AI services when you open Providers or a session's model picker, because checking reads "
            + "Ollama on this PC and your signed-in AI accounts. To check them again, choose Refresh from this setting's actions menu (the gear icon on the right).");
    }

    [Fact]
    public async Task RefreshedModeChoicesArePublishedBeforeTheSelectionThatRefersToThem()
    {
        var f = new Fixture(enableProviderModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        IReadOnlyList<ProviderModeChoice>? published = null;
        var selectionsInPublishedChoices = new List<bool>();
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (string.Equals(args.PropertyName, nameof(f.ViewModel.ProviderModeChoices), StringComparison.Ordinal))
            { published = f.ViewModel.ProviderModeChoices; }
            else if (string.Equals(args.PropertyName, nameof(f.ViewModel.SelectedProviderModeChoice), StringComparison.Ordinal)
                && f.ViewModel.SelectedProviderModeChoice is { } selected)
            { selectionsInPublishedChoices.Add(published?.Any(choice => ReferenceEquals(choice, selected)) == true); }
        };

        await f.ViewModel.RefreshProviderModeCommand.ExecuteAsync();
        await f.ViewModel.RefreshProviderModeCommand.ExecuteAsync();
        await f.Dispatcher.LastInvocation;

        selectionsInPublishedChoices.Should().HaveCountGreaterThanOrEqualTo(2).And.OnlyContain(inPublished => inPublished);
        f.ViewModel.ProviderModeChoices.Select(choice => choice.ToString()).Should().Equal(f.ViewModel.ProviderModeChoices.Select(choice => choice.Label));
    }

    [Fact]
    public async Task OriginalAmbientVoiceIsPreservedAndInvalidReadIsExplicit()
    {
        var f = new Fixture(enableProviderModeConfiguration: true);
        await using var admission = f.OutputAdmission;
        f.Voice.Microphones = [new MicrophoneDevice("voice-fixture", "Synthetic microphone")];
        f.Voice.DefaultMicrophoneId = "voice-fixture";
        await f.ViewModel.InitializeAsync();
        f.CallState.SetState(CallState.Unknown);
        await f.Dispatcher.LastInvocation;
        using (var activity = HostActivity.BeginRoot(Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request))
        {
            await f.ViewModel.ExecuteProviderModeCommandAsync(new(AppearanceCommandOperation.Reset), SecurityAuditInitiator.LocalUser,
                cancellationToken: TestContext.Current.CancellationToken);
        }
        f.ProviderPreferences.Mode.Should().BeNull();
        f.ProviderPreferences.LoadException = new InvalidDataException("corrupt");
        await f.RunAsync("get settings.providers.default-mode");
        f.ViewModel.State.Should().Be(AssistantState.Failure);
    }
}
