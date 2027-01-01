using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.Hosting.SessionRouting;
using Kora.Application.ViewModels;
using Kora.Core.Authorization;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Platform;
using Kora.Core.Storage;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Voice;
using Kora.Application.Voice;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("show presence", SurfaceVisibility.ShowPresence)]
    [InlineData("hide the presence", SurfaceVisibility.HidePresence)]
    [InlineData("show the window", SurfaceVisibility.ShowWindow)]
    [InlineData("hide response window", SurfaceVisibility.HideWindow)]
    public async Task Visibility_commands_reach_only_the_named_surface_without_reopening_or_reasoning(string phrase, SurfaceVisibility action)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        await f.RunAsync("set assistant name to Nova");
        var effects = new List<(SurfaceVisibility, RequestOrigin)>();
        main.BindVisibilityPresenter((target, admitted) =>
        {
            admitted().Should().BeTrue();
            effects.Add((target, HostActivity.RequireCurrent().Request.Origin));
            return true;
        });
        f.WindowActions.Clear();
        var result = await main.RunChatCommandAsync(phrase);
        result.IsCommand.Should().BeTrue();
        result.Retention.Should().Be(Kora.Core.Conversation.KoraEntryRetention.Marker);
        f.WindowActions.Should().BeEmpty();
        await f.RaiseActivatedTranscriptAsync("Nova, " + phrase, 1);
        f.WindowActions.Should().BeEmpty();
        f.Voice.StartedPhrases.Should().Contain("Nova " + phrase);
        await f.RaiseActivatedTranscriptAsync(phrase, 1);
        effects.Should().Equal((action, RequestOrigin.LocalUi), (action, RequestOrigin.ActivatedVoice));
        f.Audit.Events.Where(item => item.ActionId is "presentation.visibility").Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded,
                SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        main.IsChatCommand(phrase + " in a story").Should().BeFalse();
        f.HostStore.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task Visibility_rechecks_the_chat_source_after_audit_and_respects_the_presence_off_switch()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        main.IsPresenceDisplayEnabled = false;
        await main.AppearanceUpdate;
        var live = true;
        main.BindVisibilityPresenter((_, _) => throw new InvalidOperationException("No presentation admitted."));
        (await main.RunChatCommandAsync("show presence")).Outcome.Should().Be(Kora.Core.Conversation.KoraEntryOutcome.Failure);
        main.IsPresenceDisplayEnabled.Should().BeFalse();
        f.Audit.BeforeWrite = item => { if (item.ActionId is "presentation.visibility") { live = false; } };
        (await main.RunChatCommandAsync("hide window", () => live)).Outcome.Should().Be(Kora.Core.Conversation.KoraEntryOutcome.Failure);
        f.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Cancelled);
    }

    [Fact]
    public async Task Visibility_typed_outside_a_chat_uses_the_same_native_route()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        var effects = new List<SurfaceVisibility>();
        main.BindVisibilityPresenter((target, _) =>
        {
            effects.Add(target);
            return true;
        });
        await f.RunAsync("hide window");
        effects.Should().Equal(SurfaceVisibility.HideWindow);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Routed_visibility_turn_does_not_reopen_the_window_to_present_its_answer(bool visibilityRequested)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        main.BindSessionRouting((_, _, _) =>
        {
            var request = HostActivity.RequireCurrent().Request;
            var message = SpeechAnswer(request, "The window is hidden.");
            var target = new SessionWorkspaceEntry(new(request.SessionId, new(1), true),
                new(request.SessionId, new(1), new("Reviewed destination")));
            return Task.FromResult<SessionRoutingReceipt?>(new SessionRoutingReceipt(target,
                new(message, new(request, new(3), message.ExpectedTaskState)) { VisibilityRequested = visibilityRequested }));
        });
        await f.RunAsync("please tuck yourself away for now");
        main.ResponseTitle.StartsWith("Request destination:", StringComparison.Ordinal).Should().Be(!visibilityRequested);
    }

    [Fact]
    public async Task Confirmed_visibility_request_is_not_presented_as_a_new_response()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        var store = BindRequestCommands(f);
        store.VisibilityRequested = true;
        main.PublishForegroundConversationTarget(new(store.Session, static () => true));
        await f.RunAsync("ask this conversation please tuck yourself away");
        await main.ConfirmForegroundRequestAsync();
        store.RequestRetentions.Should().Be(1);
        main.ResponseBody.Should().NotContain("HOST outcome:");
    }

    [Fact]
    public async Task Visibility_cannot_reveal_a_locked_or_cancelled_surface()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        main.BindVisibilityPresenter((_, _) => throw new InvalidOperationException("No private surface may be shown."));
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        (await main.PresentModelVisibilityAsync(SurfaceVisibility.ShowWindow, static () => true, new CancellationToken(true))).Should().BeFalse();
        f.Session.IsUnlocked = false;
        (await main.PresentModelVisibilityAsync(SurfaceVisibility.ShowWindow, static () => true, TestContext.Current.CancellationToken)).Should().BeFalse();
        await main.RunChatCommandAsync("show presence");
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "presentation.visibility", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("capture-unavailable")]
    [InlineData("preference-unavailable")]
    [InlineData("preference-unobserved")]
    [InlineData("capture-busy")]
    [InlineData("release-unbound")]
    [InlineData("routing-owner")]
    [InlineData("retirement")]
    [InlineData("push-to-talk")]
    [InlineData("listening-stop")]
    [InlineData("catalogue")]
    public async Task NamedConversationReplyRefusesMissingOrCompetingCaptureWithoutOpening(string boundary)
    {
        var f = await AutomaticConfirmationHost(captureAvailable: boundary is not "capture-unavailable",
            preferenceAvailable: boundary is not "preference-unavailable");
        await using var main = f.ViewModel;
        int? chosen = -1;
        main.WorkspaceSurfaceRequested += async navigation =>
            chosen = await navigation.VoiceChoice!("Exact numbered page.", navigation.IsAdmitted,
                TestContext.Current.CancellationToken);
        f.TextToSpeech.BeforeSpeak = () =>
        {
            switch (boundary)
            {
                case "capture-busy": f.Voice.PreventQuiescence = true; break;
                case "release-unbound": Field(f, "routingCaptureRelease", null); break;
                case "routing-owner":
                    Field(f, "sessionRoutingVoiceRequest", new SessionRoutingVoiceRequest(string.Empty,
                        HostActivity.RequireCurrent().Request, static () => true, f.ReplyVoice));
                    break;
                case "retirement": Field(f, "sessionRoutingVoiceRetirement", Task.FromCanceled(new CancellationToken(true))); break;
                case "push-to-talk": Field(f, "pushToTalkHeld", 1); break;
                case "listening-stop": Field(f, "listeningStopRequests", 1); break;
                case "catalogue": Field(f, "microphoneCatalogCurrent", false); break;
                case "preference-unobserved": f.ConversationalConfiguration!.HoldUnavailable(); break;
            }
        };
        var opening = () => f.RaiseActivatedTranscriptAsync("Kora, open conversation \"Planning\"", 1);
        if (boundary is "preference-unavailable" or "preference-unobserved") { await opening(); }
        else { await opening.Should().ThrowAsync<InvalidOperationException>(); }
        chosen.Should().Be(boundary is "preference-unavailable" or "preference-unobserved" ? null : -1);
        f.Voice.StartCalls.Should().Be(1);
        f.HostStore.Records.Should().BeEmpty();
        f.Session.LockCalls.Should().Be(0);
        f.Voice.PreventQuiescence = false;
        Field(f, "sessionRoutingVoiceRequest", null);
        Field(f, "sessionRoutingVoiceRetirement", Task.CompletedTask);
        Field(f, "pushToTalkHeld", 0);
        Field(f, "listeningStopRequests", 0);
    }

    [Fact]
    public async Task NamedConversationWakeReplyHandsOverTheClosedOriginalCaptureWithoutAnotherCommand()
    {
        var stage = new HandsFreeStage { SupportedNames = ["Kora"] };
        HandsFreeVoiceRecognitionService? decorated = null;
        var f = new Fixture(enableSpeechInput: true, enableConversationalReplies: true,
            voiceDecorator: native => decorated = new HandsFreeVoiceRecognitionService(native, stage,
                NullLogger<HandsFreeVoiceRecognitionService>.Instance),
            initialSpeechInput: SpeechInputProfileCatalogue.NativeWakeSelection);
        f.ConversationalPreferences.Value = true;
        f.ConversationalConfiguration!.Observe();
        f.VoiceConsent.Consent = true;
        f.Voice.Microphones = [new("mic", "Synthetic headset")];
        f.Voice.DefaultMicrophoneId = "mic";
        f.ViewModel.BindSessionRoutingCaptureRelease(HandsFreeVoiceContinuation.CaptureRelease.Preserved);
        await using var voice = decorated!;
        await using var main = f.ViewModel;
        int? chosen = -1;
        main.WorkspaceSurfaceRequested += async navigation =>
            chosen = await navigation.VoiceChoice!("Exact page.", navigation.IsAdmitted, TestContext.Current.CancellationToken);
        await main.InitializeAsync();
        stage.OpenCount.Should().Be(1);
        voice.State.Should().Be(HandsFreeVoiceState.WakeListening);
        var original = await stage.NextAsync().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        f.TextToSpeech.BeforeSpeak = () =>
        {
            original.IsQuiescent.Should().BeTrue();
            f.Voice.EarlyTranscript = "conversation choice 2";
        };
        original.Wake.SetResult(new(original.Binding.Generation, 12, true));
        await original.CaptureStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        original.Result.SetResult(new("open conversation \"Planning\"", 1, original.Binding.Generation));
        await Task.WhenAny(stage.NextAsync(), voice.Completion)
            .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        chosen.Should().Be(2, main.Transcript);
        stage.OpenCount.Should().Be(2);
        f.Voice.StartCalls.Should().Be(1);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        original.IsQuiescent.Should().BeTrue();
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NamedConversationTypedPageAllowsAnExactVoiceChoiceButRefusesACompetingOpening(bool competingOpening)
    {
        var f = await AutomaticConfirmationHost();
        await using var main = f.ViewModel;
        var presented = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var selected = 0;
        var openings = 0;
        main.WorkspaceSurfaceRequested += async navigation =>
        {
            if (navigation.Target == WorkspaceSurfaceTarget.OpenNamedConversation)
            {
                openings++;
                navigation.VoiceChoice.Should().BeNull();
                presented.SetResult();
                await closed.Task;
            }
            else
            {
                navigation.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                navigation.ChoiceNumber.Should().Be(1);
                selected++;
                closed.TrySetResult();
            }
        };
        var original = f.RunAsync("open conversation \"Planning\"");
        await presented.Task.WaitAsync(TestContext.Current.CancellationToken);
        if (competingOpening)
        {
            await f.RaiseActivatedTranscriptAsync("Kora, open conversation \"Other\"", 1);
            main.ResponseBody.Should().Contain("Finish or cancel");
            closed.TrySetResult();
        }
        else { await f.RaiseActivatedTranscriptAsync("Kora, conversation choice 1", 1); }
        await original;
        selected.Should().Be(competingOpening ? 0 : 1);
        openings.Should().Be(1);
    }

    [Theory]
    [InlineData("silence")]
    [InlineData("failure")]
    [InlineData("retired-events")]
    [InlineData("foreign-evidence")]
    [InlineData("generation")]
    [InlineData("source-stale")]
    [InlineData("preference-off")]
    [InlineData("retire")]
    [InlineData("opening-cancel")]
    [InlineData("opening-failure")]
    [InlineData("acknowledgment-refused")]
    public async Task NamedConversationReplyJoinsItsCaptureAndRefusesTerminalOrStaleAnswers(string boundary)
    {
        var f = await AutomaticConfirmationHost();
        await using var main = f.ViewModel;
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = true;
        int? chosen = -1;
        main.WorkspaceSurfaceRequested += async navigation =>
            chosen = await navigation.VoiceChoice!("Exact numbered page.", () => current && navigation.IsAdmitted(),
                TestContext.Current.CancellationToken);
        Action? retired = null;
        f.TextToSpeech.BeforeSpeak = () =>
        {
            retired = f.Voice.CaptureReviewedTerminalCallback();
            f.Voice.RejectAcknowledgement = boundary is "acknowledgment-refused";
            if (boundary is "opening-failure") { f.Voice.StartException = new System.IO.IOException("Synthetic capture opening failure"); }
            f.Voice.AfterStart = () =>
            {
                if (boundary is "opening-cancel") { main.RetireQuestionVoiceReply(); }
                opened.TrySetResult();
            };
        };
        var opening = f.RaiseActivatedTranscriptAsync("Kora, open conversation \"Planning\"", 1);
        if (boundary is not ("opening-failure" or "opening-cancel" or "acknowledgment-refused"))
        {
            await opened.Task.WaitAsync(TestContext.Current.CancellationToken);
            switch (boundary)
            {
                case "silence":
                    f.Voice.PublishCompletion(new(f.Voice.Generation, VoiceRecognitionCompletionReason.NoSpeechRecognized)); break;
                case "failure": f.Voice.RaiseFailure("Synthetic recognition refusal"); break;
                case "retired-events":
                    retired!();
                    f.Voice.RaiseTranscriptForGeneration(f.Voice.Generation - 1);
                    f.Voice.PublishCaptureState(new(f.Voice.Generation, false));
                    opening.IsCompleted.Should().BeFalse();
                    f.Voice.PublishCompletion(new(f.Voice.Generation, VoiceRecognitionCompletionReason.NoSpeechRecognized));
                    break;
                case "foreign-evidence":
                    await f.Voice.RaiseTranscriptAsync("conversation choice 1", 1, new UnknownWakeEvidence()); break;
                case "generation":
                    f.Voice.AdvanceGeneration();
                    f.Voice.PublishCaptureState(new(f.Voice.Generation, false)); break;
                case "source-stale":
                    current = false;
                    f.Voice.RaiseTranscript("conversation choice 1", 1); break;
                case "preference-off":
                    f.ConversationalPreferences.Value = false;
                    f.ConversationalConfiguration!.Observe(); break;
                case "retire": main.RetireQuestionVoiceReply(); break;
            }
        }
        if (boundary is "opening-failure")
        {
            var failedOpening = async () => await opening;
            await failedOpening.Should().ThrowAsync<System.IO.IOException>();
        }
        else { await opening; }
        chosen.Should().Be(boundary is "opening-failure" ? -1 : 0);
        f.Voice.StartCalls.Should().Be(2);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        f.HostStore.Records.Should().BeEmpty();
        f.Session.LockCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NamedConversationReplyCannotBeginAfterItsSubscriptionRevokesAuthority(bool generationChanged)
    {
        var f = await AutomaticConfirmationHost();
        await using var main = f.ViewModel;
        int? chosen = -1;
        main.WorkspaceSurfaceRequested += async navigation =>
            chosen = await navigation.VoiceChoice!("Exact page.", navigation.IsAdmitted, TestContext.Current.CancellationToken);
        f.TextToSpeech.BeforeSpeak = () => f.ReplyVoice!.OnCaptureStateSubscription = () =>
        {
            if (generationChanged) { f.Voice.AdvanceGeneration(); }
            else { main.RetireQuestionVoiceReply(); }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, open conversation \"Planning\"", 1);
        chosen.Should().Be(0);
        f.Voice.StartCalls.Should().Be(1);
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        f.ReplyVoice!.OnCaptureStateSubscription = null;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NamedConversationReplyRetainsFailedReleaseAndRefusesAnotherAutomaticCapture(bool generationChanged)
    {
        var f = await AutomaticConfirmationHost();
        var main = f.ViewModel;
        int? chosen = -1;
        main.WorkspaceSurfaceRequested += async navigation =>
            chosen = await navigation.VoiceChoice!("Exact page.", navigation.IsAdmitted, TestContext.Current.CancellationToken);
        f.TextToSpeech.BeforeSpeak = () =>
        {
            f.Voice.EarlyTranscript = "conversation choice 1";
            if (generationChanged) { f.Voice.BeforeStopFailure = f.Voice.AdvanceGeneration; }
            else { f.Voice.StopException = new System.IO.IOException("Synthetic capture release failure"); }
        };
        var opening = () => f.RaiseActivatedTranscriptAsync("Kora, open conversation \"Planning\"", 1);
        if (generationChanged) { await opening.Should().ThrowAsync<InvalidOperationException>(); }
        else { await opening.Should().ThrowAsync<System.IO.IOException>(); }
        chosen.Should().Be(-1);
        f.Voice.StopException = null;
        f.Voice.BeforeStopFailure = null;
        f.Voice.CompleteCapture();
        f.TextToSpeech.BeforeSpeak = null;
        await opening.Should().ThrowAsync<InvalidOperationException>();
        f.Voice.StartCalls.Should().Be(3);
        chosen.Should().Be(-1);
        var closing = () => main.DisposeAsync().AsTask();
        if (generationChanged) { await closing.Should().ThrowAsync<InvalidOperationException>(); }
        else { await closing.Should().ThrowAsync<System.IO.IOException>(); }
    }

    [Theory]
    [InlineData("typed")]
    [InlineData("invocation")]
    [InlineData("owner")]
    [InlineData("call")]
    [InlineData("cancelled")]
    [InlineData("late-currentness")]
    public async Task NamedConversationVoiceOpeningRequiresOriginalCurrentVoiceAndCancelsBeforeDisclosure(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        var target = new SessionCommandStore(f).Session;
        target = target with { Metadata = new(target.Authority.SessionId, new(1), new("Planning")) };
        var current = true;
        using var cancellation = new CancellationTokenSource();
        if (boundary is "owner") { current = false; }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        if (boundary is "cancelled") { cancellation.Cancel(); }
        if (boundary is "late-currentness")
        {
            main.PropertyChanged += (_, args) =>
            { if (string.Equals(args.PropertyName, nameof(main.IsSpeaking), StringComparison.Ordinal) && !main.IsSpeaking) { current = false; } };
        }
        var request = HostRequest.Create(boundary is "typed" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice);
        if (boundary is "invocation")
        { request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid())); }
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Desktop, HostOperation.Request);
        var opens = 0;
        var operation = () => main.OpenNamedConversationChoiceByVoiceAsync(target, () => current,
            () => { opens++; return Task.FromResult(true); }, cancellation.Token);
        if (boundary is "cancelled" or "late-currentness") { await operation.Should().ThrowAsync<OperationCanceledException>(); }
        else { await operation.Should().ThrowAsync<InvalidOperationException>(); }
        opens.Should().Be(0);
        f.Audit.Events.Should().NotContain(item => item.ActionId == "session.conversation.open"
            && item.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData("conversation choice 1", 1)]
    [InlineData("conversation choice 25", 25)]
    [InlineData("conversation choice cancel", 0)]
    [InlineData("conversation choice 26", 0)]
    [InlineData("Kora, lock the machine", 0)]
    public async Task NamedConversationAutomaticReplyUsesOneCaptureAndNeverRoutesUnrelatedSpeech(string answer, int? expected)
    {
        var f = await AutomaticConfirmationHost();
        await using var main = f.ViewModel;
        int? chosen = -1;
        main.WorkspaceSurfaceRequested += async navigation =>
        {
            navigation.Target.Should().Be(WorkspaceSurfaceTarget.OpenNamedConversation);
            chosen = await navigation.VoiceChoice!("Exact numbered conversation page.", navigation.IsAdmitted,
                TestContext.Current.CancellationToken);
            navigation.IsAdmitted().Should().BeTrue();
        };
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = answer;
        await f.RaiseActivatedTranscriptAsync("Kora, open conversation \"Planning\"", 1);
        chosen.Should().Be(expected);
        f.Voice.StartCalls.Should().Be(2);
        f.Voice.StartedPhrases.Should().HaveCount(26).And.Contain("conversation choice 25", "conversation choice cancel");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        f.Session.LockCalls.Should().Be(0);
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NamedConversationExplicitChoiceInheritsOnlyTheExactNextInput(bool voice)
    {
        var f = await AutomaticConfirmationHost(enabled: false);
        await using var main = f.ViewModel;
        var presented = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        WorkspaceSurfaceNavigation? original = null;
        WorkspaceSurfaceNavigation? selected = null;
        main.WorkspaceSurfaceRequested += async navigation =>
        {
            if (navigation.Target == WorkspaceSurfaceTarget.OpenNamedConversation)
            {
                original = navigation;
                await navigation.VoiceChoice!("Exact numbered page.", navigation.IsAdmitted, TestContext.Current.CancellationToken);
                presented.SetResult();
                await closed.Task;
            }
            else
            {
                original!.IsAdmitted().Should().BeTrue();
                navigation.ChoiceNumber.Should().Be(2);
                selected = navigation;
                closed.SetResult();
            }
        };
        var opening = f.RaiseActivatedTranscriptAsync("Kora, open conversation \"Planning\"", 1);
        await presented.Task.WaitAsync(TestContext.Current.CancellationToken);
        if (voice)
        {
            await f.RaiseActivatedTranscriptAsync("Kora, conversation choice 2", 1);
        }
        else { await f.RunAsync("conversation choice 2"); }
        await opening;
        selected.Should().NotBeNull();
        selected!.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("input")]
    [InlineData("capture")]
    [InlineData("closed")]
    public async Task NamedConversationChoiceCannotReviveRetiredInputOrCapture(string boundary)
    {
        var f = await AutomaticConfirmationHost(enabled: false);
        await using var main = f.ViewModel;
        var presented = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        WorkspaceSurfaceNavigation? original = null;
        var selected = 0;
        main.WorkspaceSurfaceRequested += async navigation =>
        {
            if (navigation.Target == WorkspaceSurfaceTarget.OpenNamedConversation)
            {
                original = navigation;
                await navigation.VoiceChoice!("Exact numbered page.", navigation.IsAdmitted, TestContext.Current.CancellationToken);
                presented.SetResult();
                await closed.Task;
            }
            else if (navigation.Target == WorkspaceSurfaceTarget.NamedConversationChoice) { selected++; }
        };
        var opening = f.RaiseActivatedTranscriptAsync("Kora, open conversation \"Planning\"", 1);
        await presented.Task.WaitAsync(TestContext.Current.CancellationToken);
        if (boundary is "input") { await f.RunAsync("open all work"); }
        if (boundary is "capture")
        {
            await f.ReplyVoice!.BeginReplyAsync(main.SelectedMicrophone!, ["other"], static () => true, TestContext.Current.CancellationToken);
            await f.ReplyVoice.BeginReplyAsync(main.SelectedMicrophone!, ["other"], static () => true, TestContext.Current.CancellationToken);
        }
        if (boundary is "closed") { closed.SetResult(); await opening; }
        else { original!.IsAdmitted().Should().BeFalse(); }
        await f.RunAsync("conversation choice 1");
        selected.Should().Be(0);
        if (!closed.Task.IsCompleted) { closed.SetResult(); }
        await opening;
    }

    [Theory]
    [InlineData("success")]
    [InlineData("done")]
    [InlineData("refused")]
    [InlineData("speech")]
    [InlineData("stale")]
    public async Task NamedConversationVoiceDecisionReadsItsExactEffectBeforeAuditedOpening(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var main = f.ViewModel;
        var target = new SessionCommandStore(f).Session;
        target = target with { Metadata = new(target.Authority.SessionId, new(1), new("Planning")) };
        if (boundary is "done") { target = target with { Authority = target.Authority with { IsActive = false } }; }
        var current = true;
        var opens = 0;
        if (boundary is "speech") { main.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "stale") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Desktop, HostOperation.Request);
        var operation = async () => await main.OpenNamedConversationChoiceByVoiceAsync(target, () => current, () =>
        {
            f.TextToSpeech.SpokenText.Should().Contain("Planning").And.Contain("existing retained history")
                .And.Contain("no model is called").And.Contain("no permission is granted");
            opens++;
            return Task.FromResult(boundary is "success" or "done");
        }, TestContext.Current.CancellationToken);
        if (boundary is "speech" or "stale") { await operation.Should().ThrowAsync<InvalidOperationException>(); }
        else { (await operation()).Should().Be(boundary is "success" or "done"); }
        opens.Should().Be(boundary is "success" or "done" or "refused" ? 1 : 0);
        f.Audit.Events.Where(item => item.ActionId is "session.conversation.open").Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, boundary is "success" or "done" ? SecurityAuditOutcome.Succeeded
                : boundary is "refused" ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Failed);
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("success")]
    [InlineData("unnamed")]
    [InlineData("not-shown")]
    [InlineData("stale-after-read")]
    [InlineData("speech-disabled")]
    [InlineData("speech-failed")]
    [InlineData("stale-readback")]
    [InlineData("stale-after-playback")]
    [InlineData("cancel-after-playback")]
    [InlineData("cancelled")]
    [InlineData("read-failed")]
    public async Task VoiceSessionLogsReadBackOnlyTheTargetAndAuditTheActualDisplayOutcome(string scenario)
    {
        var f = await ReplyHostAsync();
        var target = new SessionCommandStore(f).Session;
        if (scenario is not "unnamed")
        { target = target with { Metadata = new(target.Authority.SessionId, new(1), new("Exact session name")) }; }
        var current = true;
        using var cancellation = new CancellationTokenSource();
        if (scenario is "speech-disabled") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (scenario is "speech-failed") { f.TextToSpeech.SpeakException = new IOException("Synthetic speech failure"); }
        if (scenario is "stale-readback") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        if (scenario is "cancelled") { cancellation.Cancel(); }
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(f.ViewModel.IsSpeaking) && !f.ViewModel.IsSpeaking)
            {
                if (scenario is "stale-after-playback") { current = false; }
                if (scenario is "cancel-after-playback") { cancellation.Cancel(); }
            }
        };
        var shown = 0;
        using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Desktop, HostOperation.Request);
        async Task<bool> Show()
        {
            shown++;
            f.TextToSpeech.IsSpeaking.Should().BeFalse("the complete target readback must finish before disclosure");
            f.TextToSpeech.SpokenText.Should().Be("Show diagnostic logs for the selected session: "
                + (target.Metadata?.Name.Value ?? "Unnamed conversation")
                + ". Display only. Log contents will not be spoken.");
            HostActivity.RequireCurrent().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            if (scenario is "read-failed") { throw new IOException("Synthetic evidence failure"); }
            if (scenario is "stale-after-read") { current = false; }
            return await Task.FromResult(scenario is not "not-shown");
        }
        var operation = async () => await f.ViewModel.ShowSessionLogsByVoiceAsync(target, () => current, Show, cancellation.Token);
        if (scenario is "cancelled" or "stale-after-playback" or "cancel-after-playback")
        { await operation.Should().ThrowAsync<OperationCanceledException>(); }
        else if (scenario is "speech-disabled" or "stale-readback")
        { await operation.Should().ThrowAsync<InvalidOperationException>(); }
        else if (scenario is "speech-failed" or "read-failed") { await operation.Should().ThrowAsync<IOException>(); }
        else { (await operation()).Should().Be(scenario is "success" or "unnamed"); }
        shown.Should().Be(scenario is "success" or "unnamed" or "not-shown" or "stale-after-read" or "read-failed" ? 1 : 0);
        var audits = f.Audit.Events.Where(item => item.ActionId is "session.logs.read").ToArray();
        audits.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested,
            scenario is "success" or "unnamed" ? SecurityAuditOutcome.Succeeded
                : scenario is "not-shown" or "stale-after-read" or "cancelled" or "stale-after-playback" or "cancel-after-playback"
                    ? SecurityAuditOutcome.Cancelled
                : SecurityAuditOutcome.Failed);
        audits.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand
            && item.TargetId == target.Authority.SessionId.Value.ToString("D"));
        f.HostStore.Records.Should().BeEmpty();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("typed")]
    [InlineData("invoked")]
    [InlineData("stale")]
    [InlineData("call")]
    [InlineData("privacy")]
    [InlineData("disposed")]
    public async Task SessionLogVoiceReadbackNeverPromotesOtherChannelsOrRetiredAdmission(string boundary)
    {
        var f = await ReplyHostAsync();
        var target = new SessionCommandStore(f).Session;
        if (boundary is "call") { f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; }
        if (boundary is "privacy") { f.Session.IsUnlocked = false; }
        if (boundary is "disposed") { f.ViewModel.Dispose(); }
        var request = new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()),
            boundary is "typed" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice,
            boundary is "invoked" ? new HostId<InvocationIdentity>(Guid.NewGuid()) : null);
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Desktop, HostOperation.Request);
        var operation = async () => await f.ViewModel.ShowSessionLogsByVoiceAsync(target,
            () => boundary is not "stale", () => throw new InvalidOperationException("No display may be attempted."), TestContext.Current.CancellationToken);
        await operation.Should().ThrowAsync<InvalidOperationException>();
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "session.logs.read", StringComparison.Ordinal));
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task NamedConversationOpeningCarriesOriginalTypedAndVoiceChannelAndNoModelAuthority()
    {
        var f = await Fixture.CreateInitializedAsync();
        var observed = new List<WorkspaceSurfaceNavigation>();
        f.ViewModel.WorkspaceSurfaceRequested += request =>
        {
            request.IsAdmitted().Should().BeTrue();
            request.Origin.Should().Be(Kora.Core.Diagnostics.HostActivity.RequireCurrent().Request.Origin);
            observed.Add(request);
            return Task.CompletedTask;
        };
        await f.RunAsync("open conversation \"Exact name\"");
        await f.RaiseActivatedTranscriptAsync("Kora, read conversation \"Exact name\"", 1);
        observed.Select(item => item.Origin).Should().Equal(RequestOrigin.LocalUi, RequestOrigin.ActivatedVoice);
        observed.Should().OnlyContain(item => item.Target == WorkspaceSurfaceTarget.OpenNamedConversation
            && item.ConversationName!.Value == "Exact name");
        observed[0].IsAdmitted().Should().BeFalse("another original input retires the first choice");

        f.HostStore.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task NamedOpeningWordsInsideLiteralDictationStayInTheComposer()
    {
        var f = CreateVoicePrivacyFixture();
        f.ViewModel.BindVoiceOwnershipGate(static () => true);
        f.Voice.IsLiteralDictationAvailable = true;
        await f.ViewModel.InitializeAsync();
        using var composer = new DictationTestBuffer();
        await using var service = f.ViewModel.BindComposerDictation(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Kora.Application.Voice.ComposerDictationService>.Instance);
        var calls = 0;
        f.ViewModel.WorkspaceSurfaceRequested += _ => { calls++; return Task.CompletedTask; };
        await service.BeginAsync(composer.Capture(), static () => true, TestContext.Current.CancellationToken);
        await f.Voice.RaiseTranscriptAsync("Kora, open conversation \"One\"", 1);
        await service.EndAsync();
        await service.Quiescence;
        composer.Body.Should().Be("Kora, open conversation \"One\"");
        calls.Should().Be(0);

        await f.ViewModel.ExitAsync();
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task WorkspaceNavigationHasContentFreeHostOwnedRequestRootsAndTruthfulTermination()
    {
        var f = await Fixture.CreateInitializedAsync();
        var scopes = new List<Kora.Core.Diagnostics.HostActivity>();
        using var hostile = new System.Diagnostics.Activity("untrusted incoming")
            .AddBaggage("kora.session.id", Guid.NewGuid().ToString("D")).Start();
        f.ViewModel.WorkspaceSurfaceRequested += _ =>
        {
            var scope = Kora.Core.Diagnostics.HostActivity.RequireCurrent();
            scope.Activity!.ParentId.Should().BeNull();
            scope.Activity.Baggage.Should().BeEmpty();
            scope.Activity.TagObjects.Select(pair => pair.Key).Should().OnlyContain(key => key.StartsWith("kora.", StringComparison.Ordinal));
            scopes.Add(scope);
            return Task.CompletedTask;
        };
        await f.RunAsync("open all work");
        await f.RunAsync("open compact conversation");
        scopes.Should().HaveCount(2).And.OnlyContain(scope => scope.Outcome == Kora.Core.Diagnostics.HostOperationOutcome.Completed);
        scopes[0].Request.Should().NotBe(scopes[1].Request);
        System.Diagnostics.Activity.Current.Should().BeSameAs(hostile);
    }

    [Theory]
    [InlineData("open all work", WorkspaceSurfaceTarget.AllWork)]
    [InlineData("open next request", WorkspaceSurfaceTarget.NextPendingRequest)]
    [InlineData("open compact conversation", WorkspaceSurfaceTarget.CompactConversation)]
    [InlineData("show me the current sessions", WorkspaceSurfaceTarget.Sessions)]
    [InlineData("select the third session", WorkspaceSurfaceTarget.SelectSession)]
    public async Task WorkspaceNavigationUsesTypedAndCurrentNameVoiceWithoutReasoning(string phrase, WorkspaceSurfaceTarget target)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.RunAsync("set assistant name to Nova");
        var observed = new List<(WorkspaceSurfaceTarget Target, RequestOrigin? Origin)>();
        f.ViewModel.WorkspaceSurfaceRequested += request =>
        {
            request.IsAdmitted().Should().BeTrue();
            request.SessionPosition.Should().Be(target == WorkspaceSurfaceTarget.SelectSession ? 3 : null);
            observed.Add((request.Target, Kora.Core.Diagnostics.HostActivity.Current?.Request.Origin));
            return Task.CompletedTask;
        };
        await f.RunAsync(phrase);
        await f.RaiseActivatedTranscriptAsync("Nova, " + phrase, 1);
        observed.Should().Equal((target, RequestOrigin.LocalUi), (target, RequestOrigin.ActivatedVoice));
        f.Voice.StartedPhrases.Should().Contain(phrase).And.Contain("Nova " + phrase)
            .And.Contain("Kora " + phrase).And.NotContain("Aria " + phrase);
        await f.RaiseActivatedTranscriptAsync(phrase, 1);
        observed.Should().HaveCount(2);
        f.ViewModel.ResponseBody.Should().Contain("To open things by voice");

        f.HostStore.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task WorkspaceNavigationHasExplicitUnavailableAndMalformedBoundariesAndRoutesSessionsThroughAdmission()
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.RunAsync("open all work");
        f.ViewModel.ResponseBody.Should().Contain("window service is not connected").And.Contain("no available setup action");
        var calls = 0;
        f.ViewModel.WorkspaceSurfaceRequested += _ => { calls++; return Task.CompletedTask; };
        await f.RunAsync("open saved conversation drafts read selected");
        f.ViewModel.ResponseBody.Should().Contain("didn't recognise that. Try one of these");
        var sessions = 0;
        f.ViewModel.SessionsRequested += (_, _) => sessions++;
        await f.RunAsync("open sessions");
        sessions.Should().Be(0);
        calls.Should().Be(1);

        f.Session.IsUnlocked = false;
        await f.RunAsync("open compact conversation");
        calls.Should().Be(1);
    }

    [Fact]
    public async Task WorkspaceNavigationIsAvailableWhileBusyWithoutDispatchingWork()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.Probe.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var busy = f.ViewModel.DetectMicrophonesAsync();
        var calls = 0;
        f.ViewModel.WorkspaceSurfaceRequested += _ => { calls++; return Task.CompletedTask; };
        f.ViewModel.CommandText = "open all work";
        f.ViewModel.RunTypedCommand.CanExecute(null).Should().BeTrue();
        await f.RunAsync("open all work");
        calls.Should().Be(1);
        f.ViewModel.IsBusy.Should().BeTrue();
        f.Probe.Gate.SetResult();
        await busy;

    }

    [Theory]
    [InlineData("input")]
    [InlineData("edit")]
    [InlineData("owner")]
    [InlineData("call")]
    [InlineData("name")]
    [InlineData("privacy")]
    [InlineData("dispose")]
    public async Task WorkspaceNavigationAdmissionCannotBeReusedAfterEpochChange(string change)
    {
        var f = await Fixture.CreateInitializedAsync();
        long owner = 1;
        f.ViewModel.BindCallOwnershipGate(static () => true, () => owner);
        WorkspaceSurfaceNavigation? captured = null;
        f.ViewModel.WorkspaceSurfaceRequested += request => { captured = request; return Task.CompletedTask; };
        await f.RunAsync("open compact conversation");
        captured!.IsAdmitted().Should().BeTrue();
        var original = captured;
        switch (change)
        {
            case "input": await f.RunAsync("open all work"); break;
            case "edit": f.ViewModel.CommandText = "different input"; break;
            case "owner": owner++; break;
            case "call": f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; break;
            case "name": await f.RunAsync("set assistant name to Nova"); break;
            case "privacy": f.Session.IsUnlocked = false; break;
            case "dispose": f.ViewModel.Dispose(); break;
        }
        original.IsAdmitted().Should().BeFalse();
    }

    [Fact]
    public async Task During_a_call_only_original_typed_composer_navigation_can_open_activity_history()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.CallState.SetState(CallState.Active);
        await f.Dispatcher.LastInvocation;
        var navigation = new List<WorkspaceSurfaceNavigation>();
        f.ViewModel.WorkspaceSurfaceRequested += request => { navigation.Add(request); return Task.CompletedTask; };
        const string phrase = "open activity history";
        foreach (var text in new[] { "show audit history", "show recent diagnostics", "show today's denied actions", "Kora, open all work" })
        {
            await f.ViewModel.CaptureComposerCommand(text, static () => true, dictated: false)();
        }
        await f.ViewModel.CaptureComposerCommand("Kora, " + phrase, static () => true, dictated: true)();
        await f.ViewModel.RunChatCommandAsync(phrase);
        await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1);
        foreach (var request in new[] { HostRequest.Create(RequestOrigin.HostSystem), HostRequest.Create(RequestOrigin.ActivatedVoice),
            new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()), RequestOrigin.LocalUi, new(Guid.NewGuid())) })
        {
            using var scope = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
            await f.ViewModel.CaptureComposerCommand(phrase, static () => true, dictated: false)();
        }
        navigation.Should().BeEmpty();
        var live = true;
        await f.ViewModel.CaptureComposerCommand("show activity history", () => live, dictated: false)();
        var opened = navigation.Should().ContainSingle().Which;
        opened.Target.Should().Be(WorkspaceSurfaceTarget.ActivityHistory);
        opened.Origin.Should().Be(RequestOrigin.LocalUi);
        opened.IsAdmitted().Should().BeTrue();
        live = false;
        opened.IsAdmitted().Should().BeFalse();
        live = true;
        opened.IsAdmitted().Should().BeFalse();
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("original", true)]
    [InlineData("replaced", false)]
    [InlineData("completed", false)]
    [InlineData("stopped", false)]
    public async Task ComposerActivityOpeningRequiresOriginalLiveHostInput(string boundary, bool allowed)
    {
        var f = await Fixture.CreateInitializedAsync();
        f.CallState.SetState(CallState.Active);
        await f.Dispatcher.LastInvocation;
        var navigation = new List<WorkspaceSurfaceNavigation>();
        f.ViewModel.WorkspaceSurfaceRequested += request => { navigation.Add(request); return Task.CompletedTask; };
        using var scope = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        switch (boundary)
        {
            case "replaced": System.Diagnostics.Activity.Current = null; break;
            case "completed": scope.Complete(HostOperationOutcome.Completed); break;
            case "stopped":
                // Stop in a copied execution context so this input still holds the stopped ambient activity.
                await Task.Run(() => scope.Activity!.Stop(), TestContext.Current.CancellationToken);
                break;
        }
        var live = true;
        var send = f.ViewModel.CaptureComposerCommand("open activity history", () => live, dictated: false);
        System.Diagnostics.Activity.Current = scope.Activity;
        var result = await send();
        result.IsCommand.Should().BeTrue();
        result.Retention.Should().Be(Kora.Core.Conversation.KoraEntryRetention.Marker);
        if (allowed)
        {
            var opened = navigation.Should().ContainSingle().Which;
            opened.Target.Should().Be(WorkspaceSurfaceTarget.ActivityHistory);
            opened.Origin.Should().Be(RequestOrigin.LocalUi);
            opened.IsAdmitted().Should().BeTrue();
            live = false;
            opened.IsAdmitted().Should().BeFalse();
            live = true;
            opened.IsAdmitted().Should().BeFalse();
        }
        else
        {
            navigation.Should().BeEmpty();
        }
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ComposerActivityOpeningCannotAcquirePrivateAccessAfterCapture(bool locked)
    {
        var f = await Fixture.CreateInitializedAsync();
        f.CallState.SetState(CallState.Active);
        await f.Dispatcher.LastInvocation;
        var calls = 0;
        f.ViewModel.WorkspaceSurfaceRequested += _ => { calls++; return Task.CompletedTask; };
        var owner = false;
        if (locked) { f.Session.IsUnlocked = false; }
        else { f.ViewModel.BindCallOwnershipGate(() => owner); }
        var send = f.ViewModel.CaptureComposerCommand("open activity history", static () => true, dictated: false);
        f.Session.IsUnlocked = true;
        owner = true;
        await send();
        calls.Should().Be(0);
        f.HostStore.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task ComposerOrdinaryTextDoesNotOpenAWorkspaceSurface()
    {
        var f = await Fixture.CreateInitializedAsync();
        var calls = 0;
        f.ViewModel.WorkspaceSurfaceRequested += _ => { calls++; return Task.CompletedTask; };
        var result = await f.ViewModel.CaptureComposerCommand("ordinary conversation text", static () => true, dictated: false)();
        result.Should().BeSameAs(ChatCommandResult.NotACommand);
        calls.Should().Be(0);
        f.HostStore.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task TypedActivityOpeningOutsideChatUsesOrdinaryAdmissionWithoutReadingRecords()
    {
        var f = await Fixture.CreateInitializedAsync();
        WorkspaceSurfaceNavigation? opened = null;
        f.ViewModel.WorkspaceSurfaceRequested += request => { opened = request; return Task.CompletedTask; };
        await f.RunAsync("open activity history");
        opened.Should().NotBeNull();
        opened!.Target.Should().Be(WorkspaceSurfaceTarget.ActivityHistory);
        opened.Origin.Should().Be(RequestOrigin.LocalUi);
        opened.IsAdmitted().Should().BeTrue();
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("call")]
    [InlineData("owner")]
    [InlineData("input")]
    [InlineData("privacy")]
    public async Task Activity_opening_does_not_recapture_admission_after_the_chat_entry_wait(string change)
    {
        var f = await Fixture.CreateInitializedAsync();
        f.CallState.SetState(CallState.Active);
        await f.Dispatcher.LastInvocation;
        var calls = 0;
        f.ViewModel.WorkspaceSurfaceRequested += _ => { calls++; return Task.CompletedTask; };
        var send = f.ViewModel.CaptureComposerCommand("open activity history", static () => true, dictated: false);
        switch (change)
        {
            case "call": f.CallState.SetState(CallState.Clear); await f.Dispatcher.LastInvocation; break;
            case "owner": f.ViewModel.BindCallOwnershipGate(static () => true); break;
            case "input": await f.RunAsync("open all work"); break;
            case "privacy": f.Session.IsUnlocked = false; break;
        }
        await send();
        calls.Should().Be(0);
    }

    [Theory]
    [InlineData(WindowsSessionState.Locked, "Unlock it")]
    [InlineData(WindowsSessionState.Disconnected, "Reconnect")]
    [InlineData(WindowsSessionState.Unknown, "can't confirm")]
    public async Task Activity_open_failure_identifies_observed_session_state_without_blame_on_calls(
        WindowsSessionState state, string guidance)
    {
        var f = await Fixture.CreateInitializedAsync();
        f.CallState.SetState(CallState.Active);
        await f.Dispatcher.LastInvocation;
        f.PrivacyObservation.Current = f.PrivacyObservation.Current with { SessionState = state };
        var calls = 0;
        f.ViewModel.WorkspaceSurfaceRequested += _ => { calls++; return Task.CompletedTask; };
        await f.RunAsync("open activity history");
        calls.Should().Be(0, "presented windows stay across a lock, but opening Activity history waits for an unlocked session");
        f.ViewModel.ResponseBody.Should().Be(f.ViewModel.ActivityHistoryAccessFailure());
        f.ViewModel.ActivityHistoryAccessFailure().Should().Contain(guidance).And.Contain("workbench").And.NotContain("call");
    }

    [Fact]
    public async Task Activity_open_failure_does_not_infer_lock_or_call_from_a_privacy_hold_or_ownership_loss()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.CloseForObservedPrivacyEvent("Synthetic closure", hidePresentation: true);
        await f.ViewModel.PrivacyClosureTask;
        f.ViewModel.ActivityHistoryAccessFailure().Should().Contain($"Show {f.ViewModel.AssistantName}")
            .And.NotContain("unlock").And.NotContain("call");
        f.ViewModel.ShowApplication();
        f.ViewModel.CanRevealPrivatePresentation.Should().BeTrue();
        f.ViewModel.BindCallOwnershipGate(static () => false);
        f.ViewModel.ActivityHistoryAccessFailure().Should().Contain("owns this session")
            .And.NotContain("unlock").And.NotContain("call");
        f.ViewModel.Dispose();
        f.ViewModel.ActivityHistoryAccessFailure().Should().Contain("closing");
    }

    [Fact]
    public async Task Activity_open_failure_explains_when_required_audit_recording_is_unavailable()
    {
        var f = await ReplyHostAsync();
        var target = new SessionCommandStore(f).Session;
        f.Audit.BeforeWrite = _ => throw new IOException("Synthetic audit write failure");
        var operation = () => f.ViewModel.ShowSessionLogsByVoiceAsync(
            target, static () => true, static () => throw new InvalidOperationException("No read is permitted."),
            TestContext.Current.CancellationToken);
        using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        await operation.Should().ThrowAsync<IOException>();
        f.ViewModel.CanRevealPrivatePresentation.Should().BeFalse();
        f.ViewModel.ActivityHistoryAccessFailure().Should().Contain("required audit record").And.NotContain("unlock");
    }

    [Fact]
    public async Task WorkspaceNavigationRejectsProtectedCallAndUnavailablePrefixWithoutFallback()
    {
        var f = new Fixture();
        f.NamePreferences.Name = "Supported Commands";
        await f.ViewModel.InitializeAsync();
        var calls = 0;
        f.ViewModel.WorkspaceSurfaceRequested += _ => { calls++; return Task.CompletedTask; };
        await f.RunAsync("Kora, open all work");
        f.ViewModel.ResponseBody.Should().Contain("To open things by voice");
        await f.RunAsync("open all work");
        calls.Should().Be(1);
        f.CallState.SetState(CallState.Active);
        await f.Dispatcher.LastInvocation;
        await f.RunAsync("open compact conversation");
        calls.Should().Be(1);
        f.ViewModel.ResponseBody.Should().Contain("protected call").And.Contain("Wait until the call has ended");
    }
}
