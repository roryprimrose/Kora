using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Application.Hosting.SessionRouting;
using Kora.Application.Configuration;
using Kora.Application.Configuration.RegisteredSettings;
using Kora.Application.Context;
using Kora.Application.Maintenance;
using Kora.Application.UnitTests.Interaction;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Hosting;
using Kora.Core.Context;
using Kora.Core.Maintenance;
using Kora.Application.ViewModels;
using Kora.Core.Voice;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private static async Task<Fixture> AutomaticConfirmationHost(bool enabled = true, bool clipboard = false,
        bool captureAvailable = true, bool preferenceAvailable = true)
    {
        var f = new Fixture(enableQuestionReplies: captureAvailable, enableConversationalReplies: preferenceAvailable,
            enableClipboardExplanation: clipboard, enableInCallFeedback: true);
        f.ConversationalPreferences.Value = enabled;
        f.ConversationalConfiguration?.Observe();
        f.VoiceConsent.Consent = true;
        f.Voice.Microphones = [new("mic", "Synthetic headset")];
        f.Voice.DefaultMicrophoneId = "mic";
        f.ViewModel.BindVoiceOwnershipGate(static () => true);
        f.ViewModel.BindSessionRoutingCaptureRelease(HandsFreeVoiceContinuation.CaptureRelease.Preserved);
        await f.ViewModel.InitializeAsync();
        return f;
    }

    [Theory]
    [InlineData("grant revocation confirm", 1)]
    [InlineData("grant revocation cancel", 0)]
    [InlineData("confirm external browser", 0)]
    [InlineData("Kora, lock the machine", 0)]
    public async Task AutomaticGrantReplyAcceptsOnlyItsExactChoiceAndNeverRoutesOtherSpeech(string answer, int revokes)
    {
        var f = await AutomaticConfirmationHost();
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        await using var model = f.ViewModel;
        await grants.InspectAsync();
        model.BindGrantVoiceTarget(() => grants.State);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = answer;
        await f.RaiseActivatedTranscriptAsync("Kora, grant revocation review", 1);
        grants.Store.Revokes.Should().Be(revokes, model.Transcript);
        f.Voice.StartCalls.Should().Be(2, "one command capture and exactly one automatic reply");
        f.Voice.StartedPhrases.Should().Equal("grant revocation confirm", "grant revocation cancel");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        f.Session.LockCalls.Should().Be(0);
        f.HostStore.Records.Should().BeEmpty();
        if (revokes != 0) { grants.Store.RevokeRequest!.Origin.Should().Be(RequestOrigin.ActivatedVoice); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutomaticBrowserReplyUsesExistingReadbackReceiptBeforeExactVoiceConfirmation(bool cancel)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var launch = new BrowserLauncher();
        model.BindExternalBrowserWorkflow(new(launch, new BrowserNetwork(), f.Audit, TimeProvider.System));
        model.BindFinalExternalBrowserVoice(new object(), () => [BrowserFinalVoiceTarget(f)]);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = cancel ? "cancel external browser" : "confirm external browser";
        await f.RaiseActivatedTranscriptAsync("Kora, review external browser", 1);
        launch.Calls.Should().Be(cancel ? 0 : 1, model.Transcript);
        f.Voice.StartedPhrases.Should().Equal("confirm external browser", "cancel external browser");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        if (!cancel)
        {
            f.Audit.Events.Should().Contain(item => item.ActionId == "network.open-external-browser"
                && item.Initiator == SecurityAuditInitiator.VoiceCommand && item.Outcome == SecurityAuditOutcome.Succeeded);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutomaticUndoReplyCompletesReadbackAndUsesSeparateVoiceWrite(bool cancel)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        model.ThemeMode = ApplicationThemeMode.Dark;
        await model.AppearanceUpdate;
        var audits = f.Audit.Events.Count;
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = cancel ? "cancel settings undo" : "confirm settings undo";
        await f.RaiseActivatedTranscriptAsync("Kora, undo the last settings change", 1);
        f.AppearancePreferences.Mode.Should().Be(cancel ? ApplicationThemeMode.Dark : null, model.SettingsUndoDescription);
        f.Audit.Events.Skip(audits).Should().HaveCount(cancel ? 0 : 2);
        f.Audit.Events.Skip(audits).Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
        f.Voice.StartedPhrases.Should().Equal("confirm settings undo", "cancel settings undo");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("off")]
    [InlineData("playback")]
    [InlineData("privacy")]
    [InlineData("owner")]
    [InlineData("selection")]
    public async Task AutomaticGrantReplyNeverOpensAfterOffRefusedPlaybackOrChangedAdmission(string boundary)
    {
        var f = await AutomaticConfirmationHost(enabled: boundary is not "off");
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        await using var model = f.ViewModel;
        await grants.InspectAsync();
        model.BindGrantVoiceTarget(() => grants.State);
        if (boundary is "playback") { f.TextToSpeech.SpeakException = new InvalidOperationException("Synthetic playback refusal"); }
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "privacy") { model.CloseForObservedPrivacyEvent("fixture", true); }
            if (boundary is "owner") { model.BindVoiceOwnershipGate(static () => false); }
            if (boundary is "selection") { grants.State.Selected = null; }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, grant revocation review", 1);
        f.Voice.StartCalls.Should().Be(1);
        grants.Store.Revokes.Should().Be(0);
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("capture-unavailable")]
    [InlineData("preference-unavailable")]
    [InlineData("capture-busy")]
    [InlineData("release-unbound")]
    [InlineData("routing-owner")]
    [InlineData("push-to-talk")]
    [InlineData("listening-stop")]
    [InlineData("catalogue")]
    public async Task AutomaticGrantReplyRefusesUnavailableOrCompetingCaptureAfterSuccessfulReadback(string boundary)
    {
        var f = await AutomaticConfirmationHost(captureAvailable: boundary is not "capture-unavailable",
            preferenceAvailable: boundary is not "preference-unavailable");
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        await using var model = f.ViewModel;
        await grants.InspectAsync();
        model.BindGrantVoiceTarget(() => grants.State);
        f.TextToSpeech.BeforeSpeak = () =>
        {
            switch (boundary)
            {
                case "capture-busy": f.Voice.PreventQuiescence = true; break;
                case "release-unbound": Field(f, "routingCaptureRelease", null); break;
                case "routing-owner":
                    Field(f, "sessionRoutingVoiceRequest", new SessionRoutingVoiceRequest(string.Empty,
                        Kora.Core.Diagnostics.HostActivity.RequireCurrent().Request, static () => true, f.ReplyVoice));
                    break;
                case "push-to-talk": Field(f, "pushToTalkHeld", 1); break;
                case "listening-stop": Field(f, "listeningStopRequests", 1); break;
                case "catalogue": Field(f, "microphoneCatalogCurrent", false); break;
            }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, grant revocation review", 1);
        grants.Store.Revokes.Should().Be(0);
        f.Voice.StartCalls.Should().Be(1);
        f.HostStore.Records.Should().BeEmpty();
        f.Voice.PreventQuiescence = false;
        Field(f, "sessionRoutingVoiceRequest", null);
        Field(f, "pushToTalkHeld", 0);
        Field(f, "listeningStopRequests", 0);
    }

    [Theory]
    [InlineData("silence")]
    [InlineData("failure")]
    [InlineData("retired-events")]
    [InlineData("foreign-evidence")]
    [InlineData("generation")]
    [InlineData("source-stale")]
    [InlineData("admission-stale")]
    [InlineData("preference-off")]
    [InlineData("owner-replaced")]
    [InlineData("retire")]
    [InlineData("dispose")]
    [InlineData("opening-cancel")]
    [InlineData("opening-failure")]
    [InlineData("acknowledgment-refused")]
    public async Task AutomaticGrantReplyJoinsExactlyOneCaptureWithoutExecutingAfterTerminalOrStaleInput(string boundary)
    {
        var f = await AutomaticConfirmationHost();
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        await using var model = f.ViewModel;
        await grants.InspectAsync();
        model.BindGrantVoiceTarget(() => grants.State);
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Action? retired = null;
        f.TextToSpeech.BeforeSpeak = () =>
        {
            retired = f.Voice.CaptureReviewedTerminalCallback();
            f.Voice.RejectAcknowledgement = boundary is "acknowledgment-refused";
            if (boundary is "opening-failure") { f.Voice.StartException = new IOException("Synthetic capture opening failure"); }
            f.Voice.AfterStart = () =>
            {
                if (boundary is "opening-cancel") { model.RetireQuestionVoiceReply(); }
                opened.TrySetResult();
            };
        };
        var review = f.RaiseActivatedTranscriptAsync("Kora, grant revocation review", 1);
        if (boundary is not ("opening-failure" or "opening-cancel" or "acknowledgment-refused"))
        {
            await opened.Task.WaitAsync(TestContext.Current.CancellationToken);
            review.IsCompleted.Should().BeFalse();
            switch (boundary)
            {
                case "silence":
                    f.Voice.PublishCompletion(new(f.Voice.Generation, VoiceRecognitionCompletionReason.NoSpeechRecognized));
                    break;
                case "failure": f.Voice.RaiseFailure("PRIVATE_SYNTHETIC_FAILURE"); break;
                case "retired-events":
                    retired!();
                    f.Voice.RaiseTranscriptForGeneration(f.Voice.Generation - 1);
                    f.Voice.PublishCaptureState(new(f.Voice.Generation, false));
                    review.IsCompleted.Should().BeFalse();
                    f.Voice.PublishCompletion(new(f.Voice.Generation, VoiceRecognitionCompletionReason.NoSpeechRecognized));
                    break;
                case "foreign-evidence":
                    await f.Voice.RaiseTranscriptAsync("grant revocation confirm", 1, new UnknownWakeEvidence());
                    break;
                case "generation":
                    f.Voice.AdvanceGeneration();
                    f.Voice.PublishCaptureState(new(f.Voice.Generation, false));
                    break;
                case "source-stale":
                    grants.State.Selected = null;
                    f.Voice.RaiseTranscript("grant revocation confirm", 1);
                    break;
                case "admission-stale":
                    Field(f, "microphoneCatalogCurrent", false);
                    f.Voice.RaiseTranscript("grant revocation confirm", 1);
                    break;
                case "preference-off":
                    f.ConversationalPreferences.Value = false;
                    f.ConversationalConfiguration!.Observe();
                    f.Voice.RaiseTranscript("grant revocation confirm", 1);
                    break;
                case "owner-replaced":
                    model.BindVoiceOwnershipGate(static () => false);
                    f.Voice.PublishCaptureState(new(f.Voice.Generation, false));
                    break;
                case "retire": model.RetireQuestionVoiceReply(); break;
                case "dispose": model.Dispose(); break;
            }
        }
        await review;
        grants.Store.Revokes.Should().Be(0);
        f.Voice.StartCalls.Should().Be(2);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        f.HostStore.Records.Should().BeEmpty();
        f.Session.LockCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutomaticGrantReplyPreservesUnconfirmedReleaseAndCannotOpenAnotherAutomaticCapture(bool generationChanged)
    {
        var f = await AutomaticConfirmationHost();
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        var model = f.ViewModel;
        await grants.InspectAsync();
        model.BindGrantVoiceTarget(() => grants.State);
        f.TextToSpeech.BeforeSpeak = () =>
        {
            f.Voice.EarlyTranscript = "grant revocation confirm";
            if (generationChanged) { f.Voice.BeforeStopFailure = f.Voice.AdvanceGeneration; }
            else { f.Voice.StopException = new IOException("Synthetic capture release failure"); }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, grant revocation review", 1);
        grants.Store.Revokes.Should().Be(0);
        f.Voice.StartCalls.Should().Be(2);
        model.Transcript.Should().Contain("unconfirmed");
        f.Voice.StopException = null;
        f.Voice.BeforeStopFailure = null;
        f.Voice.CompleteCapture();
        f.TextToSpeech.BeforeSpeak = null;
        await f.RaiseActivatedTranscriptAsync("Kora, grant revocation review", 1);
        f.Voice.StartCalls.Should().Be(3, "the explicit command may capture, but the failed automatic release is not fresh authority");
        grants.Store.Revokes.Should().Be(0);
        var closing = () => model.DisposeAsync().AsTask();
        if (generationChanged) { await closing.Should().ThrowAsync<InvalidOperationException>(); }
        else { await closing.Should().ThrowAsync<IOException>(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutomaticNonappearanceUndoReplyRestoresOnlyTheReviewedPreferenceWithVoiceAudit(bool cancel)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        await f.RunAsync("set settings.speech-audio.output.summary-words to 40");
        var changed = f.Preferences.SummaryLimits;
        var audits = f.Audit.Events.Count;
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = cancel ? "cancel settings undo" : "confirm settings undo";
        await f.RaiseActivatedTranscriptAsync("Kora, undo the last settings change", 1);
        f.Preferences.SummaryLimits.Should().Be(cancel ? changed : null);
        f.Audit.Events.Skip(audits).Should().HaveCount(cancel ? 0 : 2);
        f.Audit.Events.Skip(audits).Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
        f.Voice.StartCalls.Should().Be(2);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task AutomaticUndoReplyCannotConfirmAReplacementReviewDuringCaptureRelease()
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        await f.RunAsync("set settings.speech-audio.output.summary-words to 40");
        var changed = f.Preferences.SummaryLimits;
        var audits = f.Audit.Events.Count;
        var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.TextToSpeech.BeforeSpeak = () =>
        {
            f.Voice.EarlyTranscript = "confirm settings undo";
            f.Voice.StopGate = release;
            f.Voice.BeforeStopFailure = () => stopping.TrySetResult();
        };
        var original = f.RaiseActivatedTranscriptAsync("Kora, undo the last settings change", 1);
        try
        {
            await stopping.Task.WaitAsync(TestContext.Current.CancellationToken);
            original.IsCompleted.Should().BeFalse();
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => model.ExecuteSettingsUndoAsync(
                RegisteredSettingSuggestionOperation.Review, SecurityAuditInitiator.LocalUser,
                TestContext.Current.CancellationToken, static () => true));
            model.CanConfirmSettingsUndo.Should().BeTrue();
            release.TrySetResult();
            await original;
            f.Preferences.SummaryLimits.Should().Be(changed, "an answer to the retired review cannot confirm its replacement");
            f.Audit.Events.Should().HaveCount(audits);
            model.CanConfirmSettingsUndo.Should().BeTrue("the replacement still requires its own confirmation");
            f.Voice.StartCalls.Should().Be(2);
            f.Voice.IsCaptureQuiescent.Should().BeTrue();
        }
        finally
        {
            release.TrySetResult();
            await original;
            f.Voice.StopGate = null;
            f.Voice.BeforeStopFailure = null;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutomaticGrantReplyCannotBeginHandoverAfterNativeObserverRevokesItsOpening(bool generationChanged)
    {
        var f = await AutomaticConfirmationHost();
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        await using var model = f.ViewModel;
        await grants.InspectAsync();
        model.BindGrantVoiceTarget(() => grants.State);
        f.TextToSpeech.BeforeSpeak = () => f.ReplyVoice!.OnCaptureStateSubscription = () =>
        {
            if (generationChanged) { f.Voice.AdvanceGeneration(); }
            else { model.RetireQuestionVoiceReply(); }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, grant revocation review", 1);
        f.Voice.StartCalls.Should().Be(1);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        grants.Store.Revokes.Should().Be(0);
        f.HostStore.Records.Should().BeEmpty();
        f.ReplyVoice!.OnCaptureStateSubscription = null;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutomaticWakeGrantReplyHandsOverOnlyTheOriginalClosedWakeCapture(bool cancel)
    {
        var stage = new HandsFreeStage { SupportedNames = ["Kora"] };
        HandsFreeVoiceRecognitionService? decorated = null;
        var f = new Fixture(enableSpeechInput: true, enableConversationalReplies: true,
            voiceDecorator: native => decorated = new HandsFreeVoiceRecognitionService(native, stage,
                NullLogger<HandsFreeVoiceRecognitionService>.Instance),
            initialSpeechInput: Kora.Core.Voice.SpeechInputProfileCatalogue.NativeWakeSelection);
        f.ConversationalPreferences.Value = true;
        f.ConversationalConfiguration!.Observe();
        f.VoiceConsent.Consent = true;
        f.Voice.Microphones = [new("mic", "Synthetic headset")];
        f.Voice.DefaultMicrophoneId = "mic";
        f.ViewModel.BindSessionRoutingCaptureRelease(HandsFreeVoiceContinuation.CaptureRelease.Preserved);
        await using var voice = decorated!;
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        await using var model = f.ViewModel;
        await grants.InspectAsync();
        model.BindGrantVoiceTarget(() => grants.State);
        await model.InitializeAsync();
        stage.OpenCount.Should().Be(1);
        model.ListeningStatus.Should().Be("Wake listening - local name detection only");
        var original = await stage.NextAsync().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        f.TextToSpeech.BeforeSpeak = () =>
        {
            original.IsQuiescent.Should().BeTrue();
            f.Voice.EarlyTranscript = cancel ? "grant revocation cancel" : "grant revocation confirm";
        };
        original.Wake.SetResult(new(original.Binding.Generation, 12, true));
        await original.CaptureStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
        original.Result.SetResult(new("grant revocation review", 1, original.Binding.Generation));
        await Task.WhenAny(stage.NextAsync(), voice.Completion)
            .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        stage.OpenCount.Should().Be(2, model.Transcript);
        grants.Store.Revokes.Should().Be(cancel ? 0 : 1, model.Transcript);
        f.Voice.StartCalls.Should().Be(1);
        f.Voice.StartedPhrases.Should().Equal("grant revocation confirm", "grant revocation cancel");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        original.IsQuiescent.Should().BeTrue();
        if (!cancel) { grants.Store.RevokeRequest!.Origin.Should().Be(RequestOrigin.ActivatedVoice); }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task AutomaticDispositionReplyPinsTheReviewedDecisionWithoutAnotherWindow(bool cancel, bool stopWork)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var executions = 0;
        var presenter = new DispositionPresenter
        {
            Decision = new("Exact session disposition review. Confirm or cancel.", static () => true,
                (origin, current, _) =>
                {
                    origin.Should().Be(RequestOrigin.ActivatedVoice);
                    current().Should().BeTrue();
                    f.Voice.IsCaptureQuiescent.Should().BeTrue();
                    executions++;
                    return Task.FromResult(true);
                }),
        };
        model.BindSessionDispositionReview(presenter);
        var input = stopWork ? DispositionInput.Replace("session disposition", "session stop-and-delete", StringComparison.Ordinal) : DispositionInput;
        var choice = (cancel ? "cancel" : "confirm") + " " + input["review ".Length..];
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = choice;
        await f.RaiseActivatedTranscriptAsync("Kora, " + input, 1);
        executions.Should().Be(cancel ? 0 : 1, model.Transcript);
        f.Voice.StartCalls.Should().Be(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutomaticDispositionReplyNeverCapturesWithoutTheExactCurrentNativeDecision(bool missing)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var presenter = new DispositionPresenter
        {
            Decision = missing ? null : new("Stale decision", static () => false,
                (_, _, _) => throw new InvalidOperationException("A stale decision must not execute.")),
        };
        model.BindSessionDispositionReview(presenter);
        await f.RaiseActivatedTranscriptAsync("Kora, " + DispositionInput, 1);
        f.Voice.StartCalls.Should().Be(1);
        f.HostStore.Records.Should().BeEmpty();
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutomaticRetentionReplyCannotChangeTheHoldUntilTheExactReplyCaptureJoins(bool cancel)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var store = BindRetentionCommands(f, (review, _, _) =>
        {
            f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript =
                "session retention " + (cancel ? "cancel " : "confirm ")
                + review.Observation.State.SessionId.Value.ToString("D") + " " + review.Id.ToString("D");
            return Task.CompletedTask;
        });
        store.BeforeRetentionWrite = request =>
        {
            f.Voice.IsCaptureQuiescent.Should().BeTrue();
            request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, session retention review "
            + store.Session.Authority.SessionId.Value.ToString("D") + " keep", 1);
        store.RetentionWrites.Should().Be(cancel ? 0 : 1, model.ResponseBody);
        f.Voice.StartCalls.Should().Be(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutomaticCallSettingReplyKeepsTheExistingVoiceAuditAndNeverGrantsConsent(bool cancel)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var saves = f.CallPreferences.SaveCalls;
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript =
            (cancel ? "cancel " : "confirm ") + InCallFeedbackCommand.SpokenApprovalsId;
        await RunCallSettingVoice(f, "set " + InCallFeedbackCommand.SpokenApprovalsId + " to On");
        f.CallPreferences.SaveCalls.Should().Be(saves + (cancel ? 0 : 1), model.Transcript);
        f.Voice.StartCalls.Should().Be(1);
        model.HasVoiceConsent.Should().BeTrue();
        f.Audit.Events.Should().Contain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutomaticClipboardReplyNeverRecapturesOrRoutesTheQuestionText(bool cancel)
    {
        var f = await AutomaticConfirmationHost(clipboard: true);
        await using var model = f.ViewModel;
        await model.PreviewClipboardAsync();
        var source = model.ClipboardPreview!;
        ClipboardQuestionReview? shown = null;
        model.BindClipboardQuestionVoiceTarget(() => new MainViewModel.ClipboardQuestionVoiceTarget(
            source, static () => true, review => shown = review, () => shown,
            model.AnswerClipboardQuestionAsync, () => { shown?.Retire(); return Task.CompletedTask; }));
        await f.RaiseActivatedTranscriptAsync("Kora, clipboard question What does this mean?", 1);
        var starts = f.Voice.StartCalls;
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = "clipboard question " + (cancel ? "cancel" : "confirm");
        await f.RaiseActivatedTranscriptAsync("Kora, clipboard question review", 1);
        model.ClipboardExplanation.Should().Be(cancel ? null : "Genuine synthetic local explanation.", model.Transcript);
        f.ClipboardReader.Calls.Should().Be(1);
        f.Voice.StartCalls.Should().Be(starts + 2);
        if (f.ClipboardWorkflowLifetime is { } lifetime) { await lifetime.DisposeAsync(); }
    }

    private sealed class AutomaticMaintenanceCommands : IMaintenanceCommands
    {
        internal bool Reviewed { get; private set; }
        internal MaintenanceCommand? Choice { get; private set; }
        public Task<string> ExecuteAsync(MaintenanceCommand command, RequestOrigin origin, Func<bool> eligible,
            CancellationToken cancellationToken) => throw new InvalidOperationException("Only the reviewed route is expected.");
        public async Task<string> ExecuteReviewedAsync(MaintenanceCommandParser.Request command, RequestOrigin origin,
            Func<bool> eligible, Func<string, Func<bool>, CancellationToken, Task> speak, CancellationToken cancellationToken)
        {
            if (command.Command is MaintenanceCommand.Confirm or MaintenanceCommand.Cancel)
            {
                Reviewed.Should().BeTrue();
                eligible().Should().BeTrue();
                origin.Should().Be(RequestOrigin.ActivatedVoice);
                Choice = command.Command;
            }
            else
            {
                using var activity = Kora.Core.Diagnostics.HostActivity.BeginRoot(HostRequest.Create(origin),
                    Kora.Core.Diagnostics.HostActivityLayer.Application, Kora.Core.Diagnostics.HostOperation.Request);
                await speak("Exact maintenance action. Confirm or cancel.", eligible, cancellationToken);
                Reviewed = true;
                activity.Complete(Kora.Core.Diagnostics.HostOperationOutcome.Completed);
            }
            return "Exact maintenance result.";
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AutomaticMaintenanceReplyWaitsForReadbackPublicationBeforeExistingConfirmation(bool cancel)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var commands = new AutomaticMaintenanceCommands();
        model.BindMaintenanceCommands(commands);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = "maintenance " + (cancel ? "cancel" : "confirm");
        await f.RaiseActivatedTranscriptAsync("Kora, maintenance open", 1);
        commands.Choice.Should().Be(cancel ? MaintenanceCommand.Cancel : MaintenanceCommand.Confirm, model.ResponseBody);
        f.Voice.StartCalls.Should().Be(2);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
    }
}
