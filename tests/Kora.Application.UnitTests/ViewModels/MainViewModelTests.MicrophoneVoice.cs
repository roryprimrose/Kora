using AwesomeAssertions;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task SettingStartupAndMicrophoneGrammarsCannotShadowModelPinsOrFileAccessRepliesInEitherDirection()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        var added = Kora.Application.Configuration.RegisteredSettings.RegisteredSettingSuggestionCommand.SettingPhrases
            .Concat(MicrophoneVoiceCommand.FixedPhrases).Concat(Kora.Application.ViewModels.MainViewModel.StartupVoicePhrases)
            .Append(MicrophoneVoiceCommand.SelectionPrefix + "device-0").ToArray();
        string[] reservedPrefixes = ["pin ", "unpin ", "allow", "never allow", "deny"];
        added.Should().NotContain(phrase => reservedPrefixes.Any(prefix => phrase.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)));
        var existing = Kora.Core.Commands.FileAccessSpokenReply.FixedPhrases.Concat(
            ["pin Current model", "unpin Current model", "allow malformed", "never allow malformed", "deny malformed",
                "allow once for the parent folder", "allow for this session for the selected folder"]).ToArray();
        var startupParse = typeof(Kora.Application.ViewModels.MainViewModel).GetMethod("ParseStartupVoiceOperation",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        foreach (var name in new[] { "Kora", "Nova" })
        {
            await main.SetAssistantNameAsync(name);
            foreach (var phrase in added)
            {
                foreach (var input in new[] { phrase, name + ", " + phrase })
                {
                    Kora.Application.Configuration.ModelPinCommand.Parse(input, name).Should().BeNull();
                    Kora.Core.Commands.FileAccessSpokenReply.Parse(input, name).Should().BeNull();
                }
            }
            foreach (var phrase in existing)
            {
                foreach (var input in new[] { phrase, name + ", " + phrase })
                {
                    MicrophoneVoiceCommand.Parse(input, name).Should().BeNull();
                    Kora.Application.Configuration.RegisteredSettings.RegisteredSettingSuggestionCommand.ParseSetting(input, name)
                        .Should().BeNull();
                    startupParse.Invoke(main, [input]).Should().BeNull();
                }
            }
        }
    }

    [Theory]
    [InlineData("review")]
    [InlineData("confirmation-owner")]
    [InlineData("confirmation-permission")]
    public async Task MicrophoneCommandBoundaryRechecksAuthorityAfterTheLastSuccessfulObservation(string boundary)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        long owner = 1;
        var retireAfterObservation = false;
        main.BindCallOwnershipGate(static () => true, () =>
        {
            var observed = owner;
            if (retireAfterObservation)
            {
                retireAfterObservation = false;
                if (boundary is "confirmation-permission")
                { f.PrivacyObservation.Current = f.PrivacyObservation.Current with { MicrophoneAccess = MicrophoneAccessState.Denied }; }
                else { owner++; }
            }
            return observed;
        });
        if (boundary is not "review")
        {
            await f.RunAsync("review microphone consent");
            main.ResponseTitle.Should().Be("Microphone review.");
        }
        retireAfterObservation = true;
        var control = typeof(Kora.Application.ViewModels.MainViewModel).GetMethod("ControlMicrophoneVoiceAsync",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var command = new MicrophoneVoiceCommand(boundary is "review"
            ? MicrophoneVoiceCommand.Operation.ReconfirmConsent : MicrophoneVoiceCommand.Operation.Confirm);
        using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        await (Task)control.Invoke(main, [command, SecurityAuditInitiator.TypedCommand, false])!;
        retireAfterObservation.Should().BeFalse("the authority change must actually occur");
        main.ResponseTitle.Should().Be("Microphone operation refused.", main.ResponseBody);
        main.ResponseBody.Should().Be("The microphone input or app access changed during the review. Review the current microphone and listening permission before making a new request.");
        f.Audit.Events.Should().BeEmpty();
        f.AudioPreferences.SavedMicrophoneId.Should().BeNull();
        f.VoiceConsent.Consent.Should().BeTrue();
    }

    [Theory]
    [InlineData("withdrawal")]
    [InlineData("replacement")]
    [InlineData("readback")]
    public async Task MicrophoneReconfirmationCannotConfirmASupersededChoiceOrUnconfirmedSavedConsent(string change)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        await f.RunAsync("review microphone consent");
        var nativeChoice = Task.CompletedTask;
        async Task ChooseNatively(bool consent)
        {
            var request = new HostRequest(new(Guid.NewGuid()), HostActivity.RequireCurrent().Request.SessionId,
                new(Guid.NewGuid()), RequestOrigin.LocalUi);
            using var input = HostActivity.BeginRoot(request,
                HostActivityLayer.Application, HostOperation.Request);
            await main.SetVoiceConsentAsync(consent);
        }
        if (change is "readback")
        {
            main.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(Kora.Application.ViewModels.MainViewModel.HasVoiceConsent) && main.HasVoiceConsent)
                { f.VoiceConsent.Consent = false; }
            };
        }
        else
        {
            f.VoiceConsent.BeforeSave = _ =>
            {
                f.VoiceConsent.BeforeSave = null;
                nativeChoice = ChooseNatively(change is "replacement");
            };
        }
        await f.RunAsync("confirm microphone change");
        await nativeChoice;
        main.ResponseTitle.Should().NotBe("Microphone change confirmed.");
        f.Audit.Events.Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded);
        f.VoiceConsent.Consent.Should().Be(change is "replacement");
        if (change is not "replacement")
        {
            main.IsVoiceEnabled.Should().BeFalse();
            main.IsListening.Should().BeFalse();
        }
        f.AudioPreferences.SavedMicrophoneId.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ListeningRecoveryCannotConfirmWhenPermissionOrConsentChangesAtReadinessRefresh(bool withdraw)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        await f.RunAsync("stop listening");
        f.Audit.Events.Clear();
        await f.RunAsync("review listening recovery");
        var withdrawal = Task.CompletedTask;
        f.PrivacyObservation.BeforeRefresh = () =>
        {
            if (withdraw) { withdrawal = main.SetVoiceConsentAsync(false); }
            else
            { f.PrivacyObservation.Current = f.PrivacyObservation.Current with { MicrophoneAccess = MicrophoneAccessState.Denied }; }
        };
        await f.RunAsync("confirm microphone change");
        await withdrawal;
        main.ResponseTitle.Should().NotBe("Microphone change confirmed.");
        main.IsVoiceEnabled.Should().BeFalse();
        main.IsListening.Should().BeFalse();
        f.Audit.Events.Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded);
        f.Audit.Events.Should().Contain(item => item.Outcome == SecurityAuditOutcome.Failed);
    }

    [Theory]
    [InlineData("requested-audit")]
    [InlineData("requested-privacy")]
    [InlineData("terminal-audit")]
    [InlineData("terminal-owner")]
    [InlineData("persistence")]
    public async Task MicrophoneConfirmationNeverPublishesSuccessAfterAuditPersistenceOrAuthorityFailure(string failure)
    {
        var f = await Fixture.CreateInitializedAsync();
        var main = f.ViewModel;
        try
        {
            await f.RunAsync("review microphone consent");
            main.ResponseTitle.Should().Be("Microphone review.");
            if (failure is "persistence") { f.VoiceConsent.Failure = new IOException("synthetic consent save failure"); }
            f.Audit.BeforeWrite = audit =>
            {
                if (audit.ActionId is not "configuration.voice-consent") { return; }
                if (audit.Outcome == SecurityAuditOutcome.Requested)
                {
                    if (failure is "requested-audit") { throw new IOException("synthetic requested audit failure"); }
                    if (failure is "requested-privacy")
                    { f.PrivacyObservation.Current = f.PrivacyObservation.Current with { TopologyRevision = 2 }; }
                }
                if (audit.Outcome == SecurityAuditOutcome.Succeeded)
                {
                    if (failure is "terminal-audit") { throw new IOException("synthetic terminal audit failure"); }
                    if (failure is "terminal-owner") { main.BindCallOwnershipGate(static () => true); }
                }
            };
            await f.RunAsync("confirm microphone change");
            main.ResponseTitle.Should().NotBe("Microphone change confirmed.");
            f.AudioPreferences.SavedMicrophoneId.Should().BeNull();
            if (failure is not "terminal-owner")
            { f.Audit.Events.Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded); }
            else
            { f.Audit.Events.Should().ContainSingle(item => item.Outcome == SecurityAuditOutcome.Succeeded); }
        }
        finally
        {
            if (failure is "requested-audit" or "terminal-audit" or "persistence")
            { await Assert.ThrowsAsync<IOException>(() => main.DisposeAsync().AsTask()); }
            else { await main.DisposeAsync(); }
        }
    }

    private static async Task DeliverMicrophoneCommandAsync(Fixture f, string command)
    {
        f.ViewModel.HasVoiceConsent.Should().BeTrue("this helper must never grant consent");
        if (!f.ViewModel.IsVoiceEnabled) { await f.ViewModel.ToggleListeningCommand.ExecuteAsync(); }
        f.ViewModel.IsVoiceEnabled.Should().BeTrue("the fake transcript needs already-permitted capture");
        await f.ViewModel.BeginPushToTalkAsync();
        await f.ViewModel.EndPushToTalkAsync();
        await f.Voice.RaiseTranscriptAsync("Kora, " + command, 1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public async Task AbsentOrWithdrawnConsentCannotBeGrantedByOriginalVoiceOrMicrophoneCommands(bool? consent)
    {
        var f = new Fixture();
        f.VoiceConsent.Consent = consent;
        f.Voice.Microphones = [new("0", "Headset")];
        f.Voice.DefaultMicrophoneId = "0";
        await using var main = f.ViewModel;
        await main.InitializeAsync();
        var audits = f.Audit.Events.Count;
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request))
        { await main.SetVoiceConsentAsync(true); }
        main.HasVoiceConsent.Should().BeFalse();
        f.VoiceConsent.Consent.Should().Be(consent);
        foreach (var command in new[] { "microphone status", "review microphone consent", "review listening recovery",
            "review microphone selection 0", "confirm microphone change", "cancel microphone review" })
        {
            await f.RunAsync(command);
            main.ResponseTitle.Should().Be("Microphone operation refused.", main.ResponseBody);
        }
        f.Voice.StartCalls.Should().Be(0);
        f.Voice.StartedMicrophone.Should().BeNull();
        f.TextToSpeech.SpeakCalls.Should().Be(0);
        f.AudioPreferences.SavedMicrophoneId.Should().BeNull();
        f.Audit.Events.Skip(audits).Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MicrophoneStatusAndReconfirmationUseExistingConsentAndSeparateConfirmation(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        async Task Run(string command)
        {
            if (voice) { await DeliverMicrophoneCommandAsync(f, command); }
            else { await f.RunAsync(command); }
        }
        f.TextToSpeech.ClearSpokenResponse();
        await Run("microphone status");
        main.ResponseTitle.Should().Be("Microphone review.", main.ResponseBody);
        main.ResponseBody.Should().Contain("Existing ongoing microphone consent: granted").And.Contain("ID");
        await Run("confirm microphone change");
        main.ResponseTitle.Should().Be("Microphone operation refused.");
        await Run("review microphone consent");
        main.ResponseBody.Should().Contain("No new or wider consent");
        f.Audit.Events.Should().BeEmpty();
        await Run("confirm microphone change");
        main.ResponseTitle.Should().Be("Microphone change confirmed.", main.ResponseBody);
        main.HasVoiceConsent.Should().BeTrue();
        f.VoiceConsent.Consent.Should().BeTrue();
        f.AudioPreferences.SavedMicrophoneId.Should().BeNull();
        f.Audit.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        f.Audit.Events.Should().OnlyContain(item => item.ActionId == "configuration.voice-consent"
            && item.Initiator == (voice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand));
        f.TextToSpeech.SpeakCalls.Should().Be(voice ? 3 : 0);
        await Run("confirm microphone change");
        f.Audit.Events.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MicrophoneSelectionSavesOnlyTheExactAvailableDeviceAndKeepsCaptureHeld(bool voice)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        f.Voice.Microphones = [new("0", "Headset"), new("other", "Other device")];
        await main.RefreshMicrophonesAsync();
        f.Audit.Events.Clear();
        if (voice) { await DeliverMicrophoneCommandAsync(f, "review microphone selection other"); }
        else { await f.RunAsync("review microphone selection other"); }
        main.ResponseTitle.Should().Be("Microphone review.", main.ResponseBody);
        main.ResponseBody.Should().Contain("exact device ID other").And.Contain("capture remains held");
        f.AudioPreferences.SavedMicrophoneId.Should().BeNull();
        if (voice) { await DeliverMicrophoneCommandAsync(f, "confirm microphone change"); }
        else { await f.RunAsync("confirm microphone change"); }
        main.ResponseTitle.Should().Be("Microphone change confirmed.", string.Join(", ",
            f.Audit.Events.Select(item => $"{item.Outcome}: {item.ReasonCode}")));
        f.AudioPreferences.SavedMicrophoneId.Should().Be("other");
        main.SelectedMicrophone!.Id.Should().Be("other");
        main.IsVoiceEnabled.Should().BeFalse();
        main.IsListening.Should().BeFalse();
        main.HasVoiceConsent.Should().BeTrue();
        f.Audit.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        f.Audit.Events.Should().OnlyContain(item => item.Initiator == (voice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand));
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("consent")]
    [InlineData("privacy")]
    [InlineData("owner")]
    [InlineData("call")]
    [InlineData("name")]
    [InlineData("channel")]
    [InlineData("readback")]
    [InlineData("unavailable-device")]
    public async Task MicrophoneReviewCannotSurviveAuthorityOrReadbackLoss(string loss)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        await DeliverMicrophoneCommandAsync(f, loss is "unavailable-device"
            ? "review microphone selection missing" : "review microphone consent");
        if (loss is "cancel") { await DeliverMicrophoneCommandAsync(f, "cancel microphone review"); }
        if (loss is "consent") { await main.SetVoiceConsentAsync(false); }
        if (loss is "privacy") { f.PrivacyObservation.Current = f.PrivacyObservation.Current with { TopologyRevision = 2 }; }
        if (loss is "owner") { main.BindCallOwnershipGate(static () => false); }
        if (loss is "call") { f.CallState.SetState(Kora.Core.Communication.CallState.Active); }
        if (loss is "name") { await main.SetAssistantNameAsync("Nova"); }
        if (loss is "readback") { f.TextToSpeech.SpeakCompletionException = new IOException("synthetic playback failure"); }
        if (loss is "channel" or "consent" or "privacy" or "owner" or "call" or "name")
        { await f.RunAsync("confirm microphone change"); }
        else { await DeliverMicrophoneCommandAsync(f, "confirm microphone change"); }
        main.ResponseTitle.Should().NotBe("Microphone change confirmed.");
        f.AudioPreferences.SavedMicrophoneId.Should().BeNull();
        f.VoiceConsent.Consent.Should().Be(loss is not "consent");
        f.Audit.Events.Should().NotContain(item => item.ActionId == "configuration.voice-consent" && item.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Fact]
    public async Task MicrophoneReadbackRevocationAndDisposalJoinTheOwnedOperationWithoutLateConsent()
    {
        var f = await Fixture.CreateInitializedAsync();
        var main = f.ViewModel;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.TextToSpeech.SpeakGate = gate;
        var work = DeliverMicrophoneCommandAsync(f, "review microphone consent");
        try
        {
            await f.TextToSpeech.SpeakStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
            await main.SetVoiceConsentAsync(false);
            var disposal = main.DisposeAsync().AsTask();
            gate.TrySetResult();
            await work;
            await disposal;
            main.HasVoiceConsent.Should().BeFalse();
            f.VoiceConsent.Consent.Should().BeFalse();
            main.IsListening.Should().BeFalse();
            f.Audit.Events.Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded);
        }
        finally { gate.TrySetResult(); await main.DisposeAsync(); }
    }

    [Fact]
    public async Task ListeningRecoveryReviewsExistingPermissionBeforeEndingTheStopHold()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        await f.RunAsync("stop listening");
        main.IsVoiceEnabled.Should().BeFalse();
        f.Audit.Events.Clear();
        await f.RunAsync("review listening recovery");
        main.ResponseTitle.Should().Be("Microphone review.", main.ResponseBody);
        main.IsVoiceEnabled.Should().BeFalse();
        await f.RunAsync("confirm microphone change");
        main.ResponseTitle.Should().Be("Microphone change confirmed.", main.ResponseBody);
        main.IsVoiceEnabled.Should().BeTrue();
        main.HasVoiceConsent.Should().BeTrue();
        f.Audit.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        f.Audit.Events.Should().OnlyContain(item => item.ActionId == "configuration.listening-enabled" && item.Initiator == SecurityAuditInitiator.TypedCommand);
    }
}
