using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Configuration;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Dependencies;
using Kora.Core.Voice;
using Kora.Core.Communication;
using Kora.Testing;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private static async Task<Fixture> SpeechComponentCommandFixture(SpeechComponentSetupFixture component, bool automatic = false,
        SpeechComponentSetupService? service = null)
    {
        var fixture = new Fixture(speechComponentSetup: service ?? component.Service, enableSpeechInput: true,
            enableQuestionReplies: automatic, enableConversationalReplies: automatic);
        fixture.Voice.Microphones = [new("0", "Headset")];
        fixture.Voice.DefaultMicrophoneId = "0";
        fixture.ConversationalPreferences.Value = automatic;
        fixture.ConversationalConfiguration?.Observe();
        fixture.ViewModel.BindVoiceOwnershipGate(static () => true);
        fixture.ViewModel.BindSessionRoutingCaptureRelease(HandsFreeVoiceContinuation.CaptureRelease.Preserved);
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.IsVoiceEnabled.Should().BeTrue();
        fixture.TextToSpeech.ClearSpokenResponse();
        return fixture;
    }

    private static async Task RunSpeechComponentCommand(Fixture fixture, string text, bool voice)
    {
        using var host = HostActivity.BeginRoot(HostRequest.Create(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        await fixture.ViewModel.ExecuteSpeechInputCommandAsync(SpeechInputCommand.Parse(text, "Kora")!,
            voice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand);
        host.Complete(HostOperationOutcome.Completed);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SpeechComponentCommandsReadExactInventoryAndRequireSeparateOriginalChannelConfirmation(bool voice, bool remove)
    {
        var component = new SpeechComponentSetupFixture();
        if (remove)
        {
            component.Store.State = new(true, true, SpeechComponentOwnership.Managed, "verified")
            { Inventory = "model.data 4 bytes; tokens.data 4 bytes; receipt 64 bytes.", ExactBytes = 72 };
        }
        var fixture = await SpeechComponentCommandFixture(component);
        await using var configuration = fixture.InputConfiguration!;
        await using var admission = fixture.OutputAdmission;
        var before = fixture.ViewModel.SpeechInputStatus;
        var starts = fixture.Voice.StartCalls;
        await RunSpeechComponentCommand(fixture, $"review settings.speech-audio.input.components {(remove ? "remove" : "install")} fixture-input", voice);
        component.Store.Prepares.Should().Be(0);
        component.Store.Removals.Should().Be(0);
        fixture.ViewModel.ResponseBody.Should().Contain("fixture-input, revision v1")
            .And.Contain("model.data, 4 bytes, SHA256").And.Contain("tokens.data, 4 bytes, SHA256");
        if (remove)
        {
            fixture.ViewModel.ResponseBody.Should().Contain(component.Store.State.Inventory!)
                .And.Contain("Exact total bytes: 72").And.Contain("voice input will stop working after removal")
                .And.Contain("Settings > Speech & audio");
        }
        else { fixture.ViewModel.ResponseBody.Should().Contain("absent; 0 bytes"); }
        if (voice) { fixture.TextToSpeech.SpokenText.Should().Be(fixture.ViewModel.ResponseBody); }
        else { fixture.TextToSpeech.SpokenText.Should().BeNull(); }
        await RunSpeechComponentCommand(fixture, "confirm settings.speech-audio.input.components component", voice);
        component.Store.Prepares.Should().Be(remove ? 0 : 1);
        component.Store.Removals.Should().Be(remove ? 1 : 0);
        component.RuntimeAdapter.Releases.Should().Be(1);
        component.AuditLog.Events.Should().OnlyContain(item => item.Initiator ==
            (voice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand));
        component.AuditLog.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Succeeded);
        fixture.ViewModel.SpeechInputStatus.Should().Be(before);
        fixture.Voice.StartCalls.Should().Be(starts);
        await RunSpeechComponentCommand(fixture, "confirm settings.speech-audio.input.components component", voice);
        component.RuntimeAdapter.Leases.Should().Be(1);
        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("inventory")]
    [InlineData("consumers")]
    [InlineData("channel")]
    [InlineData("selection")]
    [InlineData("privacy")]
    [InlineData("cancel")]
    [InlineData("call")]
    [InlineData("readback")]
    [InlineData("mute")]
    public async Task SpeechComponentVoiceCannotRemoveStaleUnreadOrCancelledInventory(string change)
    {
        var component = new SpeechComponentSetupFixture();
        component.Store.State = new(true, true, SpeechComponentOwnership.Managed, "verified")
        { Inventory = "Exact fixture-owned inventory.", ExactBytes = 72 };
        var fixture = await SpeechComponentCommandFixture(component);
        await using var configuration = fixture.InputConfiguration!;
        await using var admission = fixture.OutputAdmission;
        if (change is "readback") { fixture.TextToSpeech.SpeakException = new IOException("Synthetic playback failure."); }
        if (change is "mute") { fixture.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        await RunSpeechComponentCommand(fixture, "review settings.speech-audio.input.components remove fixture-input", true);
        if (change is not ("readback" or "mute"))
        { fixture.ViewModel.ResponseTitle.Should().Be("Review speech component."); }
        switch (change)
        {
            case "inventory": component.Store.State = component.Store.State with { ExactBytes = 73 }; break;
            case "consumers": component.RuntimeAdapter.ConsumerRevision++; break;
            case "selection": fixture.ViewModel.SelectedSpeechInputProfile = null; break;
            case "privacy": fixture.Session.IsUnlocked = false; break;
            case "cancel": await RunSpeechComponentCommand(fixture, "cancel settings.speech-audio.input.components component", true); break;
            case "call": fixture.CallState.SetState(CallState.Active); await fixture.ViewModel.CallClosureTask; break;
        }
        await RunSpeechComponentCommand(fixture, "confirm settings.speech-audio.input.components component", change is not "channel");
        component.Store.Removals.Should().Be(0);
        component.Store.Prepares.Should().Be(0);
        component.AuditLog.Events.Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded);
        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("unknown")]
    [InlineData("shared")]
    [InlineData("identity")]
    public async Task SpeechComponentCommandNeverReviewsUnownedOrAmbiguousRemoval(string state)
    {
        var component = new SpeechComponentSetupFixture();
        component.Store.State = state is "missing" ? component.Store.State
            : new(true, true, state is "shared" ? SpeechComponentOwnership.Foreign : SpeechComponentOwnership.Managed, "fixture")
            { ExactBytes = state is "unknown" ? null : 72, Inventory = "Exact fixture inventory." };
        var fixture = await SpeechComponentCommandFixture(component);
        await using var configuration = fixture.InputConfiguration!;
        await using var admission = fixture.OutputAdmission;
        await RunSpeechComponentCommand(fixture, "review settings.speech-audio.input.components remove " + (state is "identity" ? "unknown" : "fixture-input"), true);
        await RunSpeechComponentCommand(fixture, "confirm settings.speech-audio.input.components component", true);
        fixture.TextToSpeech.SpokenText.Should().BeNull();
        component.Store.Removals.Should().Be(0);
        component.RuntimeAdapter.Leases.Should().Be(0);
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task SpeechComponentTypedDispatchListsOffersAndCancellationCannotInstall()
    {
        var component = new SpeechComponentSetupFixture();
        var fixture = await SpeechComponentCommandFixture(component);
        await using var configuration = fixture.InputConfiguration!;
        await using var admission = fixture.OutputAdmission;
        await fixture.RunAsync("get settings.speech-audio.input.components components");
        fixture.ViewModel.ResponseBody.Should().Contain("fixture-input");
        await fixture.RunAsync("cancel settings.speech-audio.input.components component");
        await fixture.RunAsync("review settings.speech-audio.input.components install fixture-input");
        await fixture.RunAsync("cancel settings.speech-audio.input.components component");
        await fixture.RunAsync("cancel settings.speech-audio.input.components component");
        await fixture.RunAsync("confirm settings.speech-audio.input.components component");
        component.Store.Prepares.Should().Be(0);
        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SpeechComponentAutomaticReplyJoinsCaptureBeforeConfirmOrCancel(bool confirm)
    {
        var component = new SpeechComponentSetupFixture();
        var definition = SpeechComponentFixture.Definition(identity: new("hands-free-cpu-data", "v1"));
        var service = new SpeechComponentSetupService(new([definition]), component.Store, component.RuntimeAdapter,
            component.AuditLog, component.Logger, component.Time);
        var fixture = await SpeechComponentCommandFixture(component, automatic: true, service);
        await using var configuration = fixture.InputConfiguration!;
        await using var admission = fixture.OutputAdmission;
        fixture.TextToSpeech.BeforeSpeak = () => fixture.Voice.EarlyTranscript =
            confirm ? "confirm settings.speech-audio.input.components component" : "cancel settings.speech-audio.input.components component";
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.ViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(fixture.ViewModel.ResponseTitle)
                && fixture.ViewModel.ResponseTitle is "Speech component operation completed." or "Speech component review cancelled.")
            { completed.TrySetResult(); }
        };
        component.Store.BeforeWrite = () => fixture.Voice.IsCaptureQuiescent.Should().BeTrue();
        await fixture.RaiseActivatedTranscriptAsync("Kora, review settings.speech-audio.input.components install hands-free-cpu-data", 1);
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        component.Store.Inspections.Should().BeGreaterThan(0,
            $"{fixture.ViewModel.ResponseTitle}: {fixture.ViewModel.Transcript}; {string.Join(", ", fixture.Events)}");
        component.Store.Prepares.Should().Be(confirm ? 1 : 0, fixture.ViewModel.Transcript);
        fixture.Voice.StartedPhrases.Should().Equal("confirm settings.speech-audio.input.components component", "cancel settings.speech-audio.input.components component");
        fixture.Voice.IsCaptureQuiescent.Should().BeTrue();
        if (confirm)
        {
            component.AuditLog.Events.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
        }
        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("get")]
    [InlineData("native")]
    [InlineData("profile")]
    [InlineData("cancel")]
    [InlineData("other-channel")]
    public async Task SpeechComponentReadbackCannotOverlapAnotherOperationAndExactCancellationIsJoined(string operation)
    {
        var component = new SpeechComponentSetupFixture();
        var fixture = await SpeechComponentCommandFixture(component);
        await using var configuration = fixture.InputConfiguration!;
        await using var admission = fixture.OutputAdmission;
        fixture.TextToSpeech.SpeakStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var review = RunSpeechComponentCommand(fixture, "review settings.speech-audio.input.components install fixture-input", true);
        await fixture.TextToSpeech.SpeakStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
        try
        {
            switch (operation)
            {
                case "get": await RunSpeechComponentCommand(fixture, "get settings.speech-audio.input.components components", true); break;
                case "native":
                    fixture.ViewModel.BindSpeechComponentNativeLifetime(static () => true);
                    using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request))
                    {
                        await FluentActions.Awaiting(() => fixture.ViewModel.InspectSpeechComponentAsync(component.Component.Identity,
                            TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
                    }
                    break;
                case "profile": await fixture.RunAsync("get settings.speech-audio.input.components"); break;
                case "cancel": await RunSpeechComponentCommand(fixture, "cancel settings.speech-audio.input.components component", true); break;
                case "other-channel": await RunSpeechComponentCommand(fixture, "cancel settings.speech-audio.input.components component", false); break;
            }
        }
        finally { fixture.TextToSpeech.SpeakGate.SetResult(); }
        await review;
        if (operation is "cancel") { fixture.ViewModel.Transcript.Should().Contain("cancelled"); }
        else { await RunSpeechComponentCommand(fixture, "cancel settings.speech-audio.input.components component", true); }
        component.Store.Prepares.Should().Be(0);
        component.RuntimeAdapter.Leases.Should().Be(0);
        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("readback-drift")]
    [InlineData("readback-return-drift")]
    [InlineData("write")]
    [InlineData("cancel")]
    [InlineData("after-write")]
    [InlineData("owner-binding")]
    [InlineData("inventory-unknown")]
    [InlineData("inventory-shared")]
    [InlineData("no-inventory")]
    [InlineData("recovery-unknown")]
    [InlineData("recovery-no-bytes")]
    [InlineData("recovery-no-inventory")]
    public async Task SpeechComponentCommandFailureNeverClaimsSuccessOrDisclosesStaleResults(string failure)
    {
        var component = new SpeechComponentSetupFixture();
        component.Store.State = new(true, true, SpeechComponentOwnership.Managed, "verified")
        { ExactBytes = 72, Inventory = "Exact remaining fixture inventory." };
        var fixture = await SpeechComponentCommandFixture(component);
        await using var configuration = fixture.InputConfiguration!;
        await using var admission = fixture.OutputAdmission;
        if (failure is "readback-drift") { fixture.TextToSpeech.BeforeSpeak = () => fixture.ViewModel.SelectedSpeechInputProfile = null; }
        if (failure is "readback-return-drift")
        {
            fixture.ViewModel.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(fixture.ViewModel.IsSpeaking) && !fixture.ViewModel.IsSpeaking)
                { fixture.ViewModel.SelectedSpeechInputProfile = null; }
            };
        }
        if (failure is "inventory-unknown") { component.Store.State = component.Store.State with { ExactBytes = null }; }
        if (failure is "inventory-shared") { component.Store.State = component.Store.State with { Ownership = SpeechComponentOwnership.Foreign }; }
        if (failure is "no-inventory") { component.Store.State = component.Store.State with { Inventory = null }; }
        var install = failure is "inventory-unknown" or "inventory-shared" or "no-inventory";
        await RunSpeechComponentCommand(fixture, $"review settings.speech-audio.input.components {(install ? "install" : "remove")} fixture-input", true);
        if (failure is "write") { component.Store.WriteFailure = new IOException("Synthetic partial removal."); }
        if (failure.StartsWith("recovery-", StringComparison.Ordinal))
        {
            component.Store.WriteFailure = new IOException("Synthetic partial removal.");
            component.Store.BeforeWrite = () =>
            {
                if (failure is "recovery-unknown") { component.Store.InspectionFailure = new IOException("Synthetic recovery inspection unavailable."); }
                if (failure is "recovery-no-bytes") { component.Store.State = component.Store.State with { ExactBytes = null }; }
                if (failure is "recovery-no-inventory") { component.Store.State = component.Store.State with { Inventory = null }; }
            };
        }
        if (failure is "cancel") { component.Store.WriteFailure = new OperationCanceledException(); }
        if (failure is "after-write") { component.RuntimeAdapter.AfterRelease = () => fixture.Session.IsUnlocked = false; }
        if (failure is "owner-binding") { fixture.ViewModel.BindCallOwnershipGate(static () => true); }
        await RunSpeechComponentCommand(fixture, "confirm settings.speech-audio.input.components component", true);
        if (failure is "after-write")
        {
            component.Store.Removals.Should().Be(1);
            fixture.ViewModel.ResponseTitle.Should().NotBe("Speech component operation completed.");
        }
        else
        {
            component.Store.Removals.Should().Be(0);
            component.AuditLog.Events.Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded);
        }
        if (failure is "write")
        {
            fixture.ViewModel.ResponseBody.Should().Contain("Exact remaining fixture inventory.").And.Contain("bytes: 72");
        }
        if (failure is "recovery-unknown")
        { fixture.ViewModel.ResponseBody.Should().Contain("inventory: Unknown; bytes: Unknown"); }
        if (failure is "recovery-no-bytes") { fixture.ViewModel.ResponseBody.Should().Contain("bytes: Unknown"); }
        if (failure is "recovery-no-inventory") { fixture.ViewModel.ResponseBody.Should().Contain("inventory: Unknown"); }
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task SpeechComponentSetupWithoutProfileConfigurationStillRequiresExactTypedReview()
    {
        var component = new SpeechComponentSetupFixture();
        var fixture = new Fixture(speechComponentSetup: component.Service);
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        await fixture.RunAsync("review settings.speech-audio.input.components install fixture-input");
        fixture.ViewModel.ResponseTitle.Should().Be("Review speech component.");
        await fixture.RunAsync("confirm settings.speech-audio.input.components component");
        component.Store.Prepares.Should().Be(1);
        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SpeechComponentPendingReviewRejectsAnotherChannelsCancellation(bool differentOrigin)
    {
        var component = new SpeechComponentSetupFixture();
        var fixture = await SpeechComponentCommandFixture(component);
        await using var configuration = fixture.InputConfiguration!;
        await using var admission = fixture.OutputAdmission;
        await RunSpeechComponentCommand(fixture, "review settings.speech-audio.input.components install fixture-input", false);
        if (differentOrigin) { await RunSpeechComponentCommand(fixture, "cancel settings.speech-audio.input.components component", true); }
        else
        {
            using var host = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Request);
            await fixture.ViewModel.ExecuteSpeechInputCommandAsync(SpeechInputCommand.Parse("cancel settings.speech-audio.input.components component", "Kora")!,
                SecurityAuditInitiator.ModelSuggestion);
        }
        fixture.ViewModel.Transcript.Should().Contain("another original channel");
        await RunSpeechComponentCommand(fixture, "confirm settings.speech-audio.input.components component", false);
        component.Store.Prepares.Should().Be(1);
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task SpeechProfileReviewPreventsConcurrentComponentInspectionOrCommand()
    {
        var component = new SpeechComponentSetupFixture();
        var fixture = await SpeechComponentCommandFixture(component);
        await using var configuration = fixture.InputConfiguration!;
        await using var admission = fixture.OutputAdmission;
        fixture.ViewModel.BindSpeechComponentNativeLifetime(static () => true);
        var profileReview = await BeginSpeechInputReview(fixture, fixture.ViewModel.SaveSpeechInputCommand.ExecuteAsync);
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request))
        {
            await FluentActions.Awaiting(() => fixture.ViewModel.InspectSpeechComponentAsync(component.Component.Identity,
                TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
        }
        await RunSpeechComponentCommand(fixture, "get settings.speech-audio.input.components components", false);
        fixture.ViewModel.Transcript.Should().Contain("speech operation is active");
        await fixture.ViewModel.CancelSpeechInputCommand.ExecuteAsync();
        await profileReview;
        component.Store.Inspections.Should().Be(0);
        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("service")]
    [InlineData("operation")]
    [InlineData("system")]
    [InlineData("initiator")]
    [InlineData("voice-mismatch")]
    [InlineData("disposed")]
    public async Task SpeechComponentCommandRequiresAvailableServiceAndOriginalUserAuthority(string failure)
    {
        var component = new SpeechComponentSetupFixture();
        var fixture = failure is "service" ? new Fixture() : await SpeechComponentCommandFixture(component);
        await using var configuration = fixture.InputConfiguration;
        await using var admission = fixture.OutputAdmission;
        if (failure is "disposed") { fixture.ViewModel.Dispose(); }
        using var host = HostActivity.BeginRoot(HostRequest.Create(failure is "system" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        await fixture.ViewModel.ExecuteSpeechInputCommandAsync(new(AppearanceCommandOperation.Set,
            Component: new(failure is "operation" ? SpeechComponentOperation.Verify : SpeechComponentOperation.Prepare, "fixture-input")),
            failure is "initiator" ? SecurityAuditInitiator.ModelSuggestion
                : failure is "voice-mismatch" ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand);
        component.Store.Prepares.Should().Be(0);
        component.RuntimeAdapter.Leases.Should().Be(0);
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task SpeechComponentSettingsRequiresLiveOriginalNativeOwningHost()
    {
        var component = new SpeechComponentSetupFixture();
        var fixture = new Fixture(speechComponentSetup: component.Service);
        fixture.ViewModel.SpeechComponentOffers.Should().ContainSingle();
        fixture.ViewModel.SpeechComponentInspectionTargets.Should().ContainSingle();
        await FluentActions.Awaiting(() => fixture.ViewModel.InspectSpeechComponentAsync(component.Component.Identity,
            TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
        using var host = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        await FluentActions.Awaiting(() => fixture.ViewModel.ReviewSpeechComponentAsync(component.Component.Identity,
            SpeechComponentOperation.Prepare, TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
        fixture.ViewModel.BindSpeechComponentNativeLifetime(() => true);
        var plan = await fixture.ViewModel.ReviewSpeechComponentAsync(component.Component.Identity,
            SpeechComponentOperation.Prepare, TestContext.Current.CancellationToken);
        fixture.ViewModel.BindSpeechComponentNativeLifetime(() => true);
        await FluentActions.Awaiting(() => fixture.ViewModel.ApplySpeechComponentAsync(plan, true, component.Progress,
            TestContext.Current.CancellationToken)).Should().ThrowAsync<UnauthorizedAccessException>();
        component.Store.Prepares.Should().Be(0);
        await using var pending = new PendingDetailsQuestion(fixture);
        await pending.PresentAsync();
        var inspections = component.Store.Inspections;
        await FluentActions.Awaiting(() => fixture.ViewModel.InspectSpeechComponentAsync(component.Component.Identity,
            TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
        component.Store.Inspections.Should().Be(inspections);
        fixture.ViewModel.HasDetailsQuestion.Should().BeTrue();
    }

    [Fact]
    public async Task SpeechComponentSettingsCompletesSharedOperationWithoutSelectingVoiceOrOpeningMicrophone()
    {
        var component = new SpeechComponentSetupFixture();
        var fixture = new Fixture(speechComponentSetup: component.Service);
        fixture.ViewModel.BindSpeechComponentNativeLifetime(() => true);
        using var host = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var selectedOutput = fixture.ViewModel.SelectedSpeechProvider;
        var wasListening = fixture.ViewModel.IsListening;
        var wasVoiceEnabled = fixture.ViewModel.IsVoiceEnabled;
        var before = fixture.Events.ToArray();
        var observed = await fixture.ViewModel.InspectSpeechComponentAsync(component.Component.Identity, TestContext.Current.CancellationToken);
        observed.Storage?.Installed.Should().BeFalse();
        var plan = await fixture.ViewModel.ReviewSpeechComponentAsync(component.Component.Identity,
            SpeechComponentOperation.Prepare, TestContext.Current.CancellationToken);
        var result = await fixture.ViewModel.ApplySpeechComponentAsync(plan, true, component.Progress, TestContext.Current.CancellationToken);
        result.Runtime.Functional.Should().Be(Kora.Core.Dependencies.SpeechComponentFunctionalEvidence.Verified);
        fixture.ViewModel.SelectedSpeechProvider.Should().BeSameAs(selectedOutput);
        fixture.ViewModel.IsListening.Should().Be(wasListening);
        fixture.ViewModel.IsVoiceEnabled.Should().Be(wasVoiceEnabled);
        fixture.Events.Should().Equal(before);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SpeechComponentSettingsRejectsUnavailableServiceOrLockedHost(bool withService)
    {
        var component = new SpeechComponentSetupFixture();
        var fixture = new Fixture(speechComponentSetup: withService ? component.Service : null);
        fixture.ViewModel.IsSpeechComponentSetupAvailable.Should().Be(withService);
        fixture.ViewModel.BindSpeechComponentNativeLifetime(() => true);
        fixture.Session.IsUnlocked = false;
        using var host = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        await FluentActions.Awaiting(() => fixture.ViewModel.InspectSpeechComponentAsync(component.Component.Identity,
            TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
        component.Store.Inspections.Should().Be(0);
        if (!withService)
        {
            fixture.ViewModel.SpeechComponentOffers.Should().BeEmpty();
            fixture.ViewModel.SpeechComponentInspectionTargets.Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SpeechComponentSettingsCannotRelabelMissingOrActivatedVoiceContextAsLocalUi(bool activatedVoice)
    {
        var component = new SpeechComponentSetupFixture();
        var fixture = new Fixture(speechComponentSetup: component.Service);
        fixture.ViewModel.BindSpeechComponentNativeLifetime(() => true);
        using var host = activatedVoice
            ? HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Application, HostOperation.Request)
            : null;
        await FluentActions.Awaiting(() => fixture.ViewModel.InspectSpeechComponentAsync(component.Component.Identity,
            TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
        component.Store.Inspections.Should().Be(0);
    }

    [Fact]
    public async Task SpeechComponentSettingsLifetimeRevocationWithSameBindingInvalidatesPendingReview()
    {
        var component = new SpeechComponentSetupFixture();
        var fixture = new Fixture(speechComponentSetup: component.Service);
        var visible = true;
        fixture.ViewModel.BindSpeechComponentNativeLifetime(() => visible);
        using var host = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var plan = await fixture.ViewModel.ReviewSpeechComponentAsync(component.Component.Identity,
            SpeechComponentOperation.Prepare, TestContext.Current.CancellationToken);
        component.Store.AfterInspect = () => visible = false;
        await FluentActions.Awaiting(() => fixture.ViewModel.ApplySpeechComponentAsync(plan, true, component.Progress,
            TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
        component.Store.Prepares.Should().Be(0);
    }

    [Theory]
    [InlineData("profile")]
    [InlineData("resource")]
    [InlineData("residency")]
    [InlineData("saved-state")]
    [InlineData("private")]
    [InlineData("call")]
    [InlineData("owner")]
    [InlineData("consent")]
    public async Task SpeechRemovalReviewCannotSurviveSelectionPrivacyConsentOrCallDrift(string change)
    {
        var component = new SpeechComponentSetupFixture();
        component.Store.State = new(true, true, SpeechComponentOwnership.Managed, "verified")
        { ExactBytes = 72, Inventory = "Exact fixture-owned model, tokens and receipt." };
        var fixture = new Fixture(speechComponentSetup: component.Service, enableSpeechInput: true);
        await using var configuration = fixture.InputConfiguration!;
        await using var admission = fixture.OutputAdmission;
        fixture.VoiceConsent.Consent = true;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.BindSpeechComponentNativeLifetime(() => true);
        using var host = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var plan = await fixture.ViewModel.ReviewSpeechComponentAsync(component.Component.Identity,
            SpeechComponentOperation.Remove, TestContext.Current.CancellationToken);
        switch (change)
        {
            case "profile": fixture.ViewModel.SelectedSpeechInputProfile = null; break;
            case "resource": fixture.ViewModel.SelectedSpeechInputResource = SpeechInputResource.Cpu; break;
            case "residency": fixture.ViewModel.SelectedSpeechInputResidency = SpeechInputResidency.KeepLoaded; break;
            case "saved-state": fixture.InputRuntime.InitializeProfile(null); break;
            case "private": fixture.Session.IsUnlocked = false; break;
            case "call": fixture.CallState.SetState(CallState.Active); break;
            case "owner": fixture.ViewModel.BindCallOwnershipGate(() => false); break;
            case "consent": await fixture.ViewModel.WithdrawVoiceConsentCommand.ExecuteAsync(); break;
        }
        await FluentActions.Awaiting(() => fixture.ViewModel.ApplySpeechComponentAsync(plan, true, component.Progress,
            TestContext.Current.CancellationToken)).Should().ThrowAsync<Exception>();
        component.Store.Removals.Should().Be(0);
        component.RuntimeAdapter.Leases.Should().Be(0);
        fixture.InputPreferences.Value.Should().BeNull();
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task ConfirmedNativeRemovalPreservesSavedChoiceAndAllConsentWithoutFallbackOrAcquisition()
    {
        var component = new SpeechComponentSetupFixture();
        component.Store.State = new(true, true, SpeechComponentOwnership.Managed, "verified")
        { ExactBytes = 72, Inventory = "Exact fixture inventory." };
        var fixture = new Fixture(speechComponentSetup: component.Service, enableSpeechInput: true);
        await using var configuration = fixture.InputConfiguration!;
        await using var admission = fixture.OutputAdmission;
        await fixture.ViewModel.InitializeAsync();
        fixture.InputRuntime.InitializeProfile(null);
        var before = fixture.ViewModel.SpeechInputStatus;
        var voiceConsent = fixture.ViewModel.HasVoiceConsent;
        fixture.ViewModel.BindSpeechComponentNativeLifetime(() => true);
        using var host = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var plan = await fixture.ViewModel.ReviewSpeechComponentAsync(component.Component.Identity,
            SpeechComponentOperation.Remove, TestContext.Current.CancellationToken);
        var result = await fixture.ViewModel.ApplySpeechComponentAsync(plan, true, component.Progress, TestContext.Current.CancellationToken);
        result.Storage!.Ownership.Should().Be(SpeechComponentOwnership.Missing);
        fixture.ViewModel.SpeechInputStatus.Should().Be(before).And.Contain("unavailable");
        fixture.ViewModel.HasVoiceConsent.Should().Be(voiceConsent);
        fixture.InputPreferences.Value.Should().BeNull();
        component.Store.Prepares.Should().Be(0);
        fixture.Voice.StartCalls.Should().Be(0);
        fixture.ViewModel.Dispose();
    }
}