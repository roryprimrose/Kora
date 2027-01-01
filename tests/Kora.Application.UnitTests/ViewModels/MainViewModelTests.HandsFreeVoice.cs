using System.Threading.Channels;
using System.Reflection;
using AwesomeAssertions;
using Kora.Application.ViewModels;
using Kora.Application.Voice;
using Kora.Application.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Platform;
using Kora.Core.Voice;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("Nova", "version")]
    [InlineData("Nova", "request")]
    [InlineData("Nova", "retired-draft")]
    [InlineData("Nova", "refine")]
    [InlineData("Nova", "restore")]
    [InlineData("Nova", "rename")]
    [InlineData("Nova", "recover-rename")]
    [InlineData("Nova", "details")]
    [InlineData("Stop", "collision")]
    public async Task ReviewedCustomNameCutoverJoinsOldGenerationAndRetainsActualFinalText(string name, string operation)
    {
        var stage = new HandsFreeStage { SupportedNames = ["Nova", "Stop"] };
        await using var details = operation is "details"
            ? new Kora.Application.UnitTests.Configuration.DetailPresentationConfigurationServiceTests.Fixture() : null;
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, value => decorated = value, detailPresentationConfiguration: details?.Service);
        await using var configuration = fixture.InputConfiguration!;
        await using var voice = decorated!;
        await fixture.ViewModel.InitializeAsync();
        var old = await stage.NextAsync();
        old.HoldClose = true;
        var rename = fixture.ViewModel.SetAssistantNameAsync(name);
        await old.Closing.Task.WaitAsync(TestContext.Current.CancellationToken);
        fixture.NamePreferences.SavedName.Should().BeNull();
        stage.OpenCount.Should().Be(1);
        old.ReleaseClose.SetResult();
        await rename;
        old.IsQuiescent.Should().BeTrue();
        fixture.ViewModel.AssistantName.Should().Be(name);
        fixture.ViewModel.IsVoiceEnabled.Should().BeTrue("listening that was on resumes after a rename");
        fixture.ViewModel.SpeechInputResources.Should().Contain(SpeechInputResource.Cpu);
        fixture.ViewModel.HasSpeechInputResourceChoice.Should().BeTrue();
        fixture.ViewModel.SpeechInputResourceChoices.Select(choice => choice.Label)
            .Should().Equal("Let Windows manage resources", "Use the processor (CPU)");
        fixture.ViewModel.SelectedSpeechInputProfile = SpeechInputProfileCatalogue.NativeWakeProfile;
        fixture.ViewModel.SelectedSpeechInputResource = SpeechInputResource.WindowsManaged;
        using (var monitor = fixture.ViewModel.Monitor())
        {
            fixture.ViewModel.SelectedSpeechInputResourceChoice = fixture.ViewModel.SpeechInputResourceChoices[1];
            fixture.ViewModel.SelectedSpeechInputResourceChoice = null;
            monitor.Should().RaisePropertyChangeFor(model => model.SelectedSpeechInputResourceChoice);
            monitor.Should().RaisePropertyChangeFor(model => model.SelectedSpeechInputResidencyChoice);
        }
        fixture.ViewModel.SelectedSpeechInputResource.Should().Be(SpeechInputResource.Cpu);
        fixture.ViewModel.SelectedSpeechInputResidencyChoice!.Label.Should().Be("Unload after each capture");
        await fixture.ViewModel.SaveSpeechInputCommand.ExecuteAsync();
        fixture.ViewModel.HasSpeechInputReview.Should().BeTrue();
        await fixture.ViewModel.ConfirmSpeechInputCommand.ExecuteAsync();
        configuration.Get().Effective!.Selection.Should().Be(SpeechInputProfileCatalogue.NativeWakeSelection);
        fixture.ViewModel.SpeechInputStatus.Should().Contain("Using Local name wake and Windows activated commands.")
            .And.Contain("I check the wake files, the assistant name and the microphone each time you speak.");
        // Listening was on before the rename, so it resumed with the new name without Enable listening. A confirmed
        // profile applies from the next listening start, so restart listening to use it.
        stage.OpenCount.Should().Be(2);
        var resumedAfterRename = await stage.NextAsync();
        resumedAfterRename.Binding.AssistantName.Should().Be(name);
        resumedAfterRename.Binding.Generation.Should().NotBe(old.Binding.Generation);
        await fixture.ViewModel.ToggleListeningCommand.ExecuteAsync();
        fixture.ViewModel.IsVoiceEnabled.Should().BeFalse();
        await fixture.ViewModel.ToggleListeningCommand.ExecuteAsync();
        var current = await stage.NextAsync();
        current.Binding.AssistantName.Should().Be(name);
        current.Binding.Profile.Selection.Should().Be(SpeechInputProfileCatalogue.NativeWakeSelection);
        current.Binding.Generation.Should().NotBe(old.Binding.Generation);
        old.Result.TrySetResult(new("what version are you running", 1, old.Binding.Generation));
        var routed = new List<string>();
        Kora.Core.Hosting.RequestOrigin? routedOrigin = null;
        bool? routedAdmission = null;
        string? instructionOperation = null;
        string? instructionId = null;
        fixture.ViewModel.CustomizationRequested += command =>
        {
            instructionOperation = command.Operation;
            instructionId = command.Name;
            routedOrigin = HostActivity.RequireCurrent().Request.Origin;
            routedAdmission = command.IsCurrent();
            return Task.CompletedTask;
        };
        fixture.ViewModel.BindSessionRouting((text, origin, admitted) =>
        {
            routedOrigin = origin;
            routedAdmission = admitted();
            routed.Add(text);
            return Task.FromResult<Kora.Application.Hosting.SessionRouting.SessionRoutingReceipt?>(null);
        });
        current.Wake.SetResult(new(current.Binding.Generation, 12, true));
        await current.CaptureStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
        var final = operation switch
        {
            "request" => "read a fixture", "retired-draft" => "open new request",
            "refine" => "instructions refine", "rename" => "instructions rename renamed",
            "restore" => "instructions restore",
            "recover-rename" => "instructions recover-rename",
            "details" => "stop asking about details",
            "collision" => "listening", _ => "what version are you running",
        };
        current.Result.SetResult(new(final, 1, current.Binding.Generation));
        if (operation is "collision")
        {
            await voice.Completion;
            fixture.ViewModel.IsVoiceEnabled.Should().BeFalse();
            stage.OpenCount.Should().Be(3);
        }
        else
        {
            var resumed = await stage.NextAsync();
            if (operation is "request")
            {
                routed.Should().Equal([final], because: fixture.ViewModel.ResponseTitle + " / " + fixture.ViewModel.Transcript);
                routedOrigin.Should().Be(Kora.Core.Hosting.RequestOrigin.ActivatedVoice);
                routedAdmission.Should().BeTrue();
            }
            else if (operation is "retired-draft")
            {
                fixture.ViewModel.Transcript.Should().Contain("no longer available").And.Contain("New session");
                routed.Should().BeEmpty();
            }
            else if (operation is "details")
            {
                details!.Preferences.Writes.Should().Be(0);
                fixture.ViewModel.DetailPresentationReviewText.Should().Contain("-> LinkOnly").And.Contain("Confirm separately");
                routed.Should().BeEmpty();
                resumed.Wake.SetResult(new(resumed.Binding.Generation, 12, true));
                await resumed.CaptureStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
                resumed.Result.SetResult(new("confirm detail presentation change", 1, resumed.Binding.Generation));
                await stage.NextAsync();
                details.Preferences.Value.Should().Be(Kora.Core.Presentation.DetailPresentationMode.LinkOnly);
                details.Preferences.Writes.Should().Be(1);
                routed.Should().BeEmpty();
            }
            else if (operation is "refine" or "restore" or "rename" or "recover-rename")
            {
                instructionOperation.Should().Be(operation switch
                {
                    "refine" => "Refine", "restore" => "Restore previous version",
                    "rename" => "Rename", _ => "Finish rename",
                });
                instructionId.Should().Be(operation is "rename" ? "renamed" : null);
                routedOrigin.Should().Be(RequestOrigin.ActivatedVoice);
                routedAdmission.Should().BeTrue();
                routed.Should().BeEmpty();
            }
            else { fixture.ViewModel.ResponseTitle.Should().Be(name + " version"); }
        }

        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task OrdinaryWakeStopWithoutRetainedTargetUsesSharedStopAndResumesAfterCaptureRelease()
    {
        var stage = new HandsFreeStage();
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, value => decorated = value);
        await using var voice = decorated!;
        await fixture.ViewModel.InitializeAsync();
        var wake = await stage.NextAsync();
        var stops = fixture.TextToSpeech.StopCalls;
        wake.Wake.SetResult(new(wake.Binding.Generation, 12, true));
        await wake.CaptureStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
        wake.Result.SetResult(new("Kora, stop speaking", 1, wake.Binding.Generation));
        await stage.NextAsync();
        fixture.TextToSpeech.StopCalls.Should().Be(stops + 1);
        fixture.ViewModel.ResponseTitle.Should().Be("Speech is stopped.");
        fixture.ViewModel.ResponseBody.Should().Be("No speech playback is active.");
        fixture.ViewModel.IsSpeaking.Should().BeFalse();
        wake.IsQuiescent.Should().BeTrue();
        stage.OpenCount.Should().Be(2);
        fixture.VoiceConsent.Consent.Should().BeTrue();
        fixture.ViewModel.Dispose();
    }

    private sealed partial class FakeVoiceRecognitionService
    {
        internal Action CaptureReviewedTerminalCallback()
        {
            var failure = RecognitionFailed;
            var completed = RecognitionCompleted;
            var generation = Generation;
            return () =>
            {
                failure?.Invoke(this, new("PRIVATE_LATE_FAILURE", generation, VoiceRecognitionFailureReason.CaptureFailure));
                completed?.Invoke(this, new(generation, VoiceRecognitionCompletionReason.Failed));
            };
        }
    }

    [Theory]
    [InlineData("exact")]
    [InlineData("different-text")]
    [InlineData("different-request")]
    [InlineData("no-host")]
    [InlineData("different-channel")]
    [InlineData("new-channel-operation")]
    [InlineData("generation")]
    [InlineData("wake-generation")]
    [InlineData("playback")]
    [InlineData("span")]
    [InlineData("policy")]
    public async Task WakeAdmissionRemainsExactAndCannotLeakToAnotherInput(string change)
    {
        var stage = new HandsFreeStage { IsAvailable = false };
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, value => decorated = value);
        await using var voice = decorated!;
        await fixture.ViewModel.InitializeAsync();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var admission = (HandsFreeVoiceAdmission)typeof(MainViewModel).GetMethod("ObserveHandsFreeVoiceAdmission", flags)!
            .Invoke(fixture.ViewModel, null)!;
        var origin = change is "different-channel" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice;
        var request = HostRequest.Create(origin);
        var transcript = new VoiceTranscriptEventArgs("read a fixture", 1,
            change is "generation" ? voice.Generation - 1 : voice.Generation);
        var wake = new WakeWordObservation(change is "wake-generation" ? voice.Generation - 1 : transcript.Generation,
            change is "span" ? -1 : 12, change is not "playback");
        var activation = new HandsFreeCommandActivation(admission, wake, request);
        var scope = typeof(MainViewModel).GetField("wakeDispatch", flags)!.GetValue(fixture.ViewModel)!;
        var value = scope.GetType().GetProperty("Value")!;
        var record = typeof(MainViewModel).GetNestedType("WakeDispatch", BindingFlags.NonPublic)!;
        value.SetValue(scope, Activator.CreateInstance(record, transcript, activation));
        try
        {
            if (change is "policy") { fixture.ViewModel.BindVoiceOwnershipGate(static () => false); }
            using var host = change is "no-host" ? null
                : HostActivity.BeginRoot(change is "different-request" ? HostRequest.Create(origin) : request,
                    HostActivityLayer.Application, HostOperation.Request);
            var text = change is "different-text" ? "read another fixture" : transcript.Transcript;
            typeof(MainViewModel).GetMethod("IsWakeCommand", flags)!.Invoke(fixture.ViewModel, [text])
                .Should().Be(change is "exact" or "new-channel-operation");
            var operationOrigin = change is "new-channel-operation" ? RequestOrigin.LocalUi : origin;
            HostRequest? observed = null;
            Func<Task> operation = () =>
            {
                observed = HostActivity.RequireCurrent().Request;
                return Task.CompletedTask;
            };
            await (Task)typeof(MainViewModel).GetMethod("RunTranscriptOperationAsync", flags)!
                .Invoke(fixture.ViewModel, [operationOrigin, operation])!;
            if (change is "different-request" or "different-channel" or "new-channel-operation" or "no-host")
            {
                observed.Should().NotBeSameAs(request);
            }
            else { observed.Should().BeSameAs(request); }
            host?.Complete(HostOperationOutcome.Completed);
        }
        finally { value.SetValue(scope, null); }
        typeof(MainViewModel).GetMethod("IsWakeCommand", flags)!.Invoke(fixture.ViewModel, [transcript.Transcript]).Should().Be(false);
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task Configured_name_wake_completes_existing_operation_without_push_to_talk_and_rearms_only_afterward()
    {
        var stage = new HandsFreeStage();
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, voice => decorated = voice);
        var voice = decorated!;
        await using var lifetime = voice;
        await fixture.ViewModel.InitializeAsync();
        var first = await stage.NextAsync();
        fixture.ViewModel.IsPushToTalkVisible.Should().BeFalse("push-to-talk is offered only while wake listening is off");
        fixture.ViewModel.CanPushToTalk.Should().BeFalse("the wake listener already owns automatic input");
        fixture.ViewModel.BeginPushToTalkCommand.CanExecute(null).Should().BeFalse();
        first.Binding.AssistantName.Should().Be("Kora");
        fixture.ViewModel.ListeningStatus.Should().Be("Wake listening - local name detection only");
        fixture.ViewModel.TrayInputStatus.Should().Be("Wake listening - local name detection only");
        fixture.Voice.StartCalls.Should().Be(0);
        var completingStatus = string.Empty;
        bool? completingPushToTalk = null;
        EventHandler observe = (_, _) =>
        {
            if (voice.State == HandsFreeVoiceState.CompletingOperation)
            {
                completingStatus = fixture.ViewModel.ListeningStatus;
                completingPushToTalk = fixture.ViewModel.IsPushToTalkVisible;
            }
        };
        voice.Changed += observe;
        first.Wake.SetResult(new(first.Binding.Generation, 12, true));
        await first.CaptureStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
        fixture.ViewModel.ListeningStatus.Should().Be("Capturing command - bounded local transcription");
        fixture.ViewModel.IsPushToTalkVisible.Should().BeFalse("the wake listener owns the command capture");
        first.Result.SetResult(new("what version are you running", 1, first.Binding.Generation));
        var second = await stage.NextAsync();
        fixture.ViewModel.ResponseTitle.Should().Be("Kora version");
        completingStatus.Should().Be("Microphone closed - completing activated command");
        completingPushToTalk.Should().BeFalse("the activated command is still completing");
        voice.Changed -= observe;

        first.IsQuiescent.Should().BeTrue();
        second.Binding.Generation.Should().NotBe(first.Binding.Generation);
        await fixture.ViewModel.ToggleListeningCommand.ExecuteAsync();
        await voice.Completion;
        fixture.ViewModel.IsVoiceEnabled.Should().BeFalse();
        fixture.ViewModel.IsPushToTalkVisible.Should().BeTrue("disabling wake listening restores the push-to-talk microphone");
        voice.IsCaptureQuiescent.Should().BeTrue();
        fixture.ViewModel.ListeningStatus.Should().NotContain("Wake listening");
        fixture.ViewModel.Dispose();
        fixture.ViewModel.IsPushToTalkVisible.Should().BeFalse("a disposed host offers no microphone");
    }

    [Theory]
    [InlineData("not-bound")]
    [InlineData("no-profile")]
    [InlineData("disabled")]
    [InlineData("host")]
    [InlineData("ownership")]
    [InlineData("catalog")]
    [InlineData("topology")]
    [InlineData("consent")]
    public async Task HandsFree_admission_requires_each_fresh_host_owned_gate(string missing)
    {
        var stage = new HandsFreeStage { IsAvailable = false };
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, value => decorated = value, enableProfile: missing is not "no-profile");
        await using var voice = decorated!;
        await fixture.ViewModel.InitializeAsync();
        if (missing is not "no-profile")
        {
            var field = missing switch
            {
                "not-bound" => "handsFreeVoice",
                "disabled" => "voiceEnabled",
                "host" => "privacyPresentationHeld",
                "catalog" => "microphoneCatalogCurrent",
                "topology" => "catalogPrivacyRevision",
                "consent" => "voiceConsent",
                _ => null,
            };
            if (field is not null)
            {
                var target = typeof(MainViewModel).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!;
                target.SetValue(fixture.ViewModel, missing switch
                {
                    "not-bound" => null,
                    "disabled" => 0,
                    "host" => 1,
                    "topology" => -1L,
                    _ => false,
                });
            }
            else { fixture.ViewModel.BindVoiceOwnershipGate(static () => false); }
        }
        var observe = typeof(MainViewModel).GetMethod("ObserveHandsFreeVoiceAdmission", BindingFlags.Instance | BindingFlags.NonPublic)!;
        observe.Invoke(fixture.ViewModel, null).Should().BeNull();
        stage.OpenCount.Should().Be(0);
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task HandsFree_manual_fallback_preserves_native_generation_and_can_resume_only_after_its_command()
    {
        var stage = new HandsFreeStage();
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, value => decorated = value);
        await using var voice = decorated!;
        await fixture.ViewModel.InitializeAsync();
        var wake = await stage.NextAsync();
        await fixture.ViewModel.BeginPushToTalkAsync();
        wake.IsQuiescent.Should().BeTrue();
        fixture.ViewModel.ListeningStatus.Should().Contain("Recording");
        fixture.ViewModel.CanPushToTalk.Should().BeFalse();
        await fixture.ViewModel.EndPushToTalkAsync();
        await fixture.Voice.RaiseTranscriptAsync("what version are you running", 1);
        await stage.NextAsync();
        fixture.ViewModel.ResponseTitle.Should().Be("Kora version");
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task HandsFree_manual_transition_cannot_open_native_capture_when_wake_cleanup_fails()
    {
        var stage = new HandsFreeStage();
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, value => decorated = value);
        var voice = decorated!;
        await fixture.ViewModel.InitializeAsync();
        var wake = await stage.NextAsync();
        wake.FailClose = true;
        await fixture.ViewModel.BeginPushToTalkAsync();
        fixture.Voice.StartCalls.Should().Be(0);
        fixture.ViewModel.IsVoiceEnabled.Should().BeFalse();
        fixture.ViewModel.ResponseTitle.Should().Be("Microphone cleanup needs attention.");
        voice.IsCaptureQuiescent.Should().BeFalse();
        fixture.ViewModel.Dispose();
        var dispose = async () => await voice.DisposeAsync();
        await dispose.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task HandsFree_manual_input_is_unavailable_until_an_explicit_stop_has_joined_capture()
    {
        var stage = new HandsFreeStage();
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, value => decorated = value);
        await using var voice = decorated!;
        await fixture.ViewModel.InitializeAsync();
        var wake = await stage.NextAsync();
        wake.HoldClose = true;
        var stop = fixture.ViewModel.ToggleListeningCommand.ExecuteAsync();
        await wake.Closing.Task.WaitAsync(TestContext.Current.CancellationToken);
        fixture.ViewModel.CanPushToTalk.Should().BeFalse();
        wake.ReleaseClose.SetResult();
        await stop;
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task HandsFree_unknown_call_cannot_become_ambient_activation_even_when_call_listening_preference_allows()
    {
        var stage = new HandsFreeStage { IsAvailable = false };
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, value => decorated = value);
        await using var voice = decorated!;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.AllowVoiceActivationDuringCalls.Should().BeTrue();
        fixture.CallState.SetState(Kora.Core.Communication.CallState.Unknown);
        var observe = typeof(MainViewModel).GetMethod("ObserveHandsFreeVoiceAdmission", BindingFlags.Instance | BindingFlags.NonPublic)!;
        observe.Invoke(fixture.ViewModel, null).Should().BeNull();
        stage.OpenCount.Should().Be(0);
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task HandsFree_retired_dispatch_callback_rejects_foreign_generation_and_lost_policy()
    {
        var stage = new HandsFreeStage { IsAvailable = false };
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, value => decorated = value);
        await using var voice = decorated!;
        await fixture.ViewModel.InitializeAsync();
        // Supplement live lifecycle tests by exercising a callback already queued at the host boundary.
        var callback = (Func<VoiceTranscriptEventArgs, Kora.Core.Hosting.HostRequest, HandsFreeCommandActivation, Task>)
            typeof(HandsFreeVoiceRecognitionService).GetField("dispatch", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(voice)!;
        var request = Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.ActivatedVoice);
        var activation = new HandsFreeCommandActivation(new(new("mic", "Headset"), "Kora",
            new(0, SpeechInputSelection.Default), 0, 0, 0, 0), new(voice.Generation, 12, true), request);
        var foreign = () => callback(new("help", 1, voice.Generation - 1), request, activation);
        await foreign.Should().ThrowAsync<InvalidOperationException>();
        fixture.ViewModel.BindVoiceOwnershipGate(static () => false);
        var revoked = () => callback(new("help", 1, voice.Generation), request, activation);
        await revoked.Should().ThrowAsync<InvalidOperationException>();
        fixture.ViewModel.Dispose();
        var changed = typeof(MainViewModel).GetMethod("OnHandsFreeVoiceStateChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
        changed.Invoke(fixture.ViewModel, [voice, EventArgs.Empty]);
        fixture.Voice.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("generation")]
    [InlineData("admission")]
    [InlineData("revoked")]
    [InlineData("request")]
    [InlineData("wake-generation")]
    [InlineData("playback")]
    [InlineData("span")]
    public async Task QueuedWakeDispatchRejectsChangedTypedLineageBeforeConsumingEvidence(string change)
    {
        var stage = new HandsFreeStage { IsAvailable = false };
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, value => decorated = value);
        await using var voice = decorated!;
        await fixture.ViewModel.InitializeAsync();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var callback = (Func<VoiceTranscriptEventArgs, HostRequest, HandsFreeCommandActivation, Task>)
            typeof(HandsFreeVoiceRecognitionService).GetField("dispatch", flags)!.GetValue(voice)!;
        var admission = (HandsFreeVoiceAdmission)typeof(MainViewModel).GetMethod("ObserveHandsFreeVoiceAdmission", flags)!
            .Invoke(fixture.ViewModel, null)!;
        var request = HostRequest.Create(RequestOrigin.ActivatedVoice);
        var activation = new HandsFreeCommandActivation(
            change is "admission" ? admission with { NameRevision = admission.NameRevision + 1 } : admission,
            new(change is "wake-generation" ? voice.Generation - 1 : voice.Generation,
                change is "span" ? -1 : 12, change is not "playback"),
            change is "request" ? HostRequest.Create(RequestOrigin.ActivatedVoice) : request);
        if (change is "revoked") { fixture.ViewModel.BindVoiceOwnershipGate(static () => false); }
        var rejected = () => callback(new("help", 1,
            change is "generation" ? voice.Generation - 1 : voice.Generation, new UnknownWakeEvidence()), request, activation);
        await rejected.Should().ThrowAsync<InvalidOperationException>();

        fixture.Voice.StartCalls.Should().Be(0);
        stage.OpenCount.Should().Be(0);
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task Rebinding_ownership_retires_wake_without_replaying_the_old_command()
    {
        var stage = new HandsFreeStage();
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, voice => decorated = voice);
        await using var voice = decorated!;
        await fixture.ViewModel.InitializeAsync();
        var old = await stage.NextAsync();
        fixture.ViewModel.BindVoiceOwnershipGate(static () => false);
        await voice.Completion;
        old.Invalidated.Should().BeTrue();
        old.Wake.TrySetResult(new(old.Binding.Generation, 12, true));
        old.Result.TrySetResult(new("what version are you running", 1, old.Binding.Generation));
        fixture.ViewModel.ResponseTitle.Should().NotBe("Kora version");
        stage.OpenCount.Should().Be(1);
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task Failure_is_visible_and_disposal_retires_callbacks_and_closes_owned_input()
    {
        var stage = new HandsFreeStage();
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, voice => decorated = voice);
        await using var voice = decorated!;
        await fixture.ViewModel.InitializeAsync();
        var first = await stage.NextAsync();
        first.Wake.SetResult(new(first.Binding.Generation, 12, false));
        await voice.Completion;
        fixture.ViewModel.ResponseTitle.Should().Be("Listening stopped.");
        fixture.ViewModel.IsVoiceEnabled.Should().BeFalse();
        fixture.ViewModel.ListeningStatus.Should().Be("Listening stopped after a problem. Select Enable listening to check whether listening can resume.");
        fixture.ViewModel.Dispose();
        voice.RequireExplicitRecovery();
        fixture.ViewModel.ResponseTitle.Should().Be("Listening stopped.");
        first.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task ManualInputIntentNeverBecomesAutomaticListeningWhenReadinessIsEnabled()
    {
        var stage = new HandsFreeStage { SupportedNames = ["Kora"] };
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = new Fixture(enableSpeechInput: true, voiceDecorator: native =>
            decorated = new(native, stage, NullLogger<HandsFreeVoiceRecognitionService>.Instance));
        await using var voice = decorated!;
        await using var configuration = fixture.InputConfiguration!;
        fixture.VoiceConsent.Consent = true;
        fixture.Voice.Microphones = [new("manual-test-mic", "Headset")];
        fixture.Voice.DefaultMicrophoneId = "manual-test-mic";
        fixture.ViewModel.BindVoiceOwnershipGate(static () => true);
        await fixture.ViewModel.InitializeAsync();
        await fixture.ViewModel.ToggleListeningCommand.ExecuteAsync();
        await fixture.ViewModel.ToggleListeningCommand.ExecuteAsync();

        fixture.ViewModel.ResponseTitle.Should().Be("Automatic listening is off.");
        fixture.ViewModel.IsWakeWordOn.Should().BeFalse();
        fixture.ViewModel.IsPushToTalkVisible.Should().BeTrue();
        fixture.InputPreferences.Value.Should().BeNull("readiness must not write a wake profile");
        stage.OpenCount.Should().Be(0);
        fixture.Voice.StartCalls.Should().Be(0);
        fixture.ViewModel.Dispose();
    }

    [Fact]
    public async Task Unqualified_adapter_keeps_existing_fallback_truthful_and_does_not_open_audio()
    {
        var stage = new HandsFreeStage { IsAvailable = false };
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, voice => decorated = voice);
        await using var voice = decorated!;
        await fixture.ViewModel.InitializeAsync();
        fixture.ViewModel.IsVoiceEnabled.Should().BeTrue();
        fixture.ViewModel.ResponseTitle.Should().Be("Automatic listening is unavailable.");
        fixture.ViewModel.ListeningStatus.Should().Contain("automatic-listening setup");
        fixture.ViewModel.IsPushToTalkVisible.Should().BeTrue();
        fixture.InputPreferences.Value.Should().Be(SpeechInputProfileCatalogue.NativeWakeSelection);
        fixture.ViewModel.CanPushToTalk.Should().BeTrue();
        fixture.ViewModel.BindVoiceOwnershipGate(static () => true);
        stage.OpenCount.Should().Be(0);
        fixture.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("busy", "Another voice operation is using the microphone.")]
    [InlineData("listening", "Another voice operation is using the microphone.")]
    [InlineData("unbound", "automatic-listening setup")]
    [InlineData("startup-failed", "couldn't check the wake word's speech data")]
    [InlineData("no-profile", "automatic-listening setup")]
    [InlineData("admission", "access or voice readiness changed")]
    [InlineData("changed", "changed before its start could be confirmed")]
    [InlineData("not-started", "Automatic listening did not start.")]
    public async Task Automatic_listening_start_explains_each_start_it_could_not_confirm(string outcome, string recovery)
    {
        var stage = new HandsFreeStage { Closed = outcome is not "busy" };
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, value => decorated = value);
        await using var voice = decorated!;
        var model = fixture.ViewModel;
        await model.InitializeAsync();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        if (outcome is "busy") { await stage.NextAsync(); }
        stage.Closed = outcome is "listening";
        string? startingStatus = null;
        ObserveAutomaticStart(model, starting: () =>
        {
            startingStatus = model.TrayInputStatus;
            if (outcome is "changed")
            {
                var revision = typeof(MainViewModel).GetField("foregroundConversationRevision", flags)!;
                revision.SetValue(model, (long)revision.GetValue(model)! + 1);
            }
            else if (outcome is "not-started") { stage.Closed = true; }
        });
        switch (outcome)
        {
            case "listening":
                typeof(MainViewModel).GetField("isListening", flags)!.SetValue(model, true);
                model.TrayInputStatus.Should().NotStartWith("Starting automatic").And.NotContain("automatic-listening setup");
                model.ListeningStatus.Should().NotStartWith("Starting automatic").And.NotContain("automatic-listening setup");
                break;
            case "startup-failed": typeof(MainViewModel).GetField("wakeWordStartupFailed", flags)!.SetValue(model, true); break;
            case "no-profile": voice.InitializeProfile(null); break;
            case "unbound": typeof(MainViewModel).GetField("handsFreeVoice", flags)!.SetValue(model, null); break;
            case "admission":
                typeof(MainViewModel).GetField("microphoneCatalogCurrent", flags)!.SetValue(model, false);
                var access = typeof(MainViewModel).GetProperty(nameof(model.MicrophoneAccessStatus))!;
                var allowed = access.GetValue(model);
                var recoveryField = typeof(MainViewModel).GetField("automaticListeningRecovery", flags)!;
                recoveryField.SetValue(model, "Sentinel recovery");
                model.ListeningStatus.Should().Be("Sentinel recovery");
                access.SetValue(model, new MicrophoneAccessStatus(MicrophoneAccessState.Denied, "Synthetic"));
                model.ListeningStatus.Should().NotBe("Sentinel recovery", "automatic status needs microphone access");
                access.SetValue(model, allowed);
                recoveryField.SetValue(model, null);
                break;
        }

        var start = (Task)typeof(MainViewModel).GetMethod("StartHandsFreeVoiceAsync", flags)!.Invoke(model, [false])!;
        await start;

        var result = start.GetType().GetProperty("Result")!.GetValue(start)!;
        ((string)result.GetType().GetProperty("Recovery")!.GetValue(result)!).Should().Contain(recovery);
        startingStatus.Should().Be(outcome is "changed" or "not-started" ? "Starting automatic name listening..." : null);
        if (outcome is "listening") { typeof(MainViewModel).GetField("isListening", flags)!.SetValue(model, false); }
        model.Dispose();
    }

    [Theory]
    [InlineData("announce", "Wake listening - local name detection only")]
    [InlineData("announce-closed", "Listening for the configured assistant name.")]
    [InlineData("transcript-closed", "Automatic name listening started.")]
    public async Task Enabling_listening_announces_a_confirmed_automatic_start(string outcome, string body)
    {
        var stage = new HandsFreeStage { Closed = true };
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, value => decorated = value);
        await using var voice = decorated!;
        var model = fixture.ViewModel;
        await model.InitializeAsync();
        stage.Closed = false;
        await model.ToggleListeningCommand.ExecuteAsync();
        var title = model.ResponseTitle;
        ObserveAutomaticStart(model, finished: () =>
        {
            if (outcome is not "transcript-closed") { model.RetireCurrentResponseSpeech(); }
            stage.Closed = outcome is not "announce";
        });

        await model.ToggleListeningCommand.ExecuteAsync();

        stage.OpenCount.Should().Be(1);
        if (outcome is "transcript-closed")
        {
            model.Transcript.Should().Be(body);
            model.ResponseTitle.Should().Be(title);
        }
        else
        {
            model.ResponseTitle.Should().Be("Automatic listening started.");
            model.ResponseBody.Should().Be(body);
        }
        model.Dispose();
    }

    [Theory]
    [InlineData("argument")]
    [InlineData("operation")]
    public async Task A_start_failure_after_voice_setup_changed_is_not_reported_as_current(string failure)
    {
        var stage = new HandsFreeStage { Closed = true };
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, value => decorated = value);
        await using var voice = decorated!;
        var model = fixture.ViewModel;
        await model.InitializeAsync();
        stage.Closed = false;
        await model.ToggleListeningCommand.ExecuteAsync();
        stage.OpenFailure = failure is "argument" ? new ArgumentOutOfRangeException(null, "Fixture microphone failure.")
            : new InvalidOperationException("Fixture start failure.");
        ObserveAutomaticStart(model, finished: () => BumpVoiceRecovery(model));

        await model.ToggleListeningCommand.ExecuteAsync();

        stage.OpenCount.Should().Be(1);
        model.ResponseTitle.Should().NotBe("The selected microphone is unavailable.")
            .And.NotBe("Automatic listening could not start.");
        model.Dispose();
    }

    [Theory]
    [InlineData("unavailable")]
    [InlineData("changed")]
    [InlineData("failed")]
    public async Task Unlock_recovery_reports_automatic_listening_only_for_its_current_setup(string outcome)
    {
        var stage = new HandsFreeStage();
        HandsFreeVoiceRecognitionService? decorated = null;
        var fixture = CreateHandsFreeFixture(stage, value => decorated = value);
        await using var voice = decorated!;
        var model = fixture.ViewModel;
        await model.InitializeAsync();
        await stage.NextAsync();
        PublishVoiceSession(fixture, WindowsSessionState.Locked);
        await model.PrivacyClosureTask;
        stage.Closed = outcome is "unavailable";
        var restored = false;
        model.PropertyChanged += (_, args) =>
        {
            if (outcome is "unavailable" || restored || !model.IsVoiceEnabled
                || !string.Equals(args.PropertyName, nameof(MainViewModel.TrayInputStatus), StringComparison.Ordinal))
            { return; }
            restored = true;
            BumpVoiceRecovery(model);
            if (outcome is "failed") { throw new InvalidOperationException("Fixture restore failure."); }
        };

        PublishVoiceSession(fixture, WindowsSessionState.Unlocked);
        await model.VoiceUnlockRecoveryTask;

        // Unlock reopens automatic listening; only the setup-change case reaches a second microphone open.
        stage.OpenCount.Should().Be(outcome is "changed" ? 2 : 1);
        if (outcome is "unavailable")
        {
            model.ResponseTitle.Should().Be("Automatic listening is unavailable.");
            model.ResponseBody.Should().Contain("automatic-listening setup");
        }
        else
        {
            restored.Should().BeTrue();
            model.ResponseTitle.Should().NotBe("Automatic listening is unavailable.")
                .And.NotBe("Voice recovery needs attention.");
        }
        model.Dispose();
    }

    private static void BumpVoiceRecovery(MainViewModel model)
    {
        var revision = typeof(MainViewModel).GetField("voiceRecoveryRevision", BindingFlags.Instance | BindingFlags.NonPublic)!;
        revision.SetValue(model, (long)revision.GetValue(model)! + 1);
    }

    // Runs the callbacks once when an automatic start begins and when it ends, while its outcome is still being decided.
    private static void ObserveAutomaticStart(MainViewModel model, Action? starting = null, Action? finished = null)
    {
        var active = typeof(MainViewModel).GetField("automaticListeningStarting", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var phase = 0;
        model.PropertyChanged += (_, args) =>
        {
            if (!string.Equals(args.PropertyName, nameof(MainViewModel.TrayInputStatus), StringComparison.Ordinal)) { return; }
            var isStarting = (bool)active.GetValue(model)!;
            if (phase == 0 && isStarting) { phase = 1; starting?.Invoke(); }
            else if (phase == 1 && !isStarting) { phase = 2; finished?.Invoke(); }
        };
    }

    private static Fixture CreateHandsFreeFixture(IHandsFreeAudioStage stage,
        Action<HandsFreeVoiceRecognitionService> created, bool enableProfile = true,
        DetailPresentationConfigurationService? detailPresentationConfiguration = null)
    {
        if (stage is HandsFreeStage fixtureStage)
        {
            fixtureStage.SupportedNames = [SpeechInputProfileCatalogue.WakeName, .. fixtureStage.SupportedNames];
        }
        var fixture = new Fixture(enableSpeechInput: enableProfile, voiceDecorator: native =>
        {
            var voice = new HandsFreeVoiceRecognitionService(native, stage,
                NullLogger<HandsFreeVoiceRecognitionService>.Instance);
            created(voice);
            return voice;
        }, detailPresentationConfiguration: detailPresentationConfiguration,
            initialSpeechInput: enableProfile ? SpeechInputProfileCatalogue.NativeWakeSelection : null);
        fixture.VoiceConsent.Consent = true;
        fixture.Voice.Microphones = [new MicrophoneDevice("mic", "Headset")];
        fixture.Voice.DefaultMicrophoneId = "mic";
        return fixture;
    }

    private sealed class HandsFreeStage : IHandsFreeAudioStage
    {
        public bool InterruptionAvailable { get; set; }
        public bool SupportsSpeechInterruption(string assistantName, SpeechInputSelection selection) => InterruptionAvailable;
        public Task<IHandsFreeAudioSession> OpenSpeechInterruptionAsync(HandsFreeAudioBinding binding, CancellationToken cancellationToken) =>
            OpenAsync(binding, cancellationToken);
        public IReadOnlyList<string> SupportedNames { get; set; } = [];
        internal Func<bool>? Verified { get; init; }
        public bool SupportsProfile(string assistantName, SpeechInputSelection selection) =>
            (Verified?.Invoke() ?? true) && SupportedNames.Contains(assistantName, StringComparer.Ordinal)
                && selection == SpeechInputProfileCatalogue.NativeWakeSelection;
        public Task<IAsyncDisposable> PrepareProfileAsync(string assistantName, SpeechInputSelection selection, CancellationToken cancellationToken) =>
            Task.FromResult<IAsyncDisposable>(new PreparedProfile());
        private sealed class PreparedProfile : IAsyncDisposable
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
        private readonly Channel<HandsFreeSession> openings = Channel.CreateUnbounded<HandsFreeSession>();
        internal TaskCompletionSource? OpeningGate { get; init; }
        internal TaskCompletionSource OpeningStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly bool available = true;
        internal bool Closed { get; set; }
        internal Exception? OpenFailure { get; set; }
        public bool IsAvailable { get => available && !Closed && (Verified?.Invoke() ?? true); init => available = value; }
        public int OpenCount { get; private set; }
        public async Task<IHandsFreeAudioSession> OpenAsync(HandsFreeAudioBinding binding, CancellationToken cancellationToken)
        {
            OpenCount++;
            if (OpenFailure is { } failure) { throw failure; }
            var opened = new HandsFreeSession(binding);
            openings.Writer.TryWrite(opened).Should().BeTrue();
            OpeningStarted.TrySetResult();
            if (OpeningGate is { } pending) { await pending.Task.WaitAsync(TestContext.Current.CancellationToken); }
            return opened;
        }
        public async Task<HandsFreeSession> NextAsync() => await openings.Reader.ReadAsync(TestContext.Current.CancellationToken);
    }

    private sealed class HandsFreeSession(HandsFreeAudioBinding binding) : IHandsFreeAudioSession
    {
        public HandsFreeAudioBinding Binding { get; } = binding;
        public TaskCompletionSource<WakeWordObservation> Wake { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<VoiceTranscriptEventArgs?> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource CaptureStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Invalidated { get; private set; }
        public bool FailClose { get; set; }
        public bool HoldClose { get; set; }
        public TaskCompletionSource Closing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseClose { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool IsQuiescent { get; private set; }
        public Task<WakeWordObservation> WaitForWakeAsync(CancellationToken cancellationToken) => Wake.Task.WaitAsync(cancellationToken);
        public Task<VoiceTranscriptEventArgs?> CaptureCommandAsync(WakeWordObservation wake, CancellationToken cancellationToken)
        {
            CaptureStarted.TrySetResult();
            return Result.Task.WaitAsync(cancellationToken);
        }
        public void Invalidate() => Invalidated = true;
        public async ValueTask DisposeAsync()
        {
            Closing.TrySetResult();
            if (HoldClose) { await ReleaseClose.Task.WaitAsync(TestContext.Current.CancellationToken); }
            if (FailClose) { throw new InvalidOperationException("Wake release failed."); }
            IsQuiescent = true;
        }
    }
}
