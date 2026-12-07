using AwesomeAssertions;
using Kora.Application.ViewModels;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Communication;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnswerReplyAndNamedConversationHandoverCannotConsumeEachOthersDecision(bool namedFirst)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var selection = BindEvidenceSelection(main);
        main.BindAssistantReplyVoiceSelection(() => selection);
        var submitted = 0;
        main.AssistantReplyVoiceRequested += capture =>
        {
            capture.TryBind(static () => true, () =>
            {
                submitted++;
                return Task.FromResult<ConversationSubmissionReceipt?>(null);
            }, static () => { }).Should().BeTrue();
            return Task.FromResult(true);
        };
        var presented = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Kora.Application.Hosting.WorkspaceSurfaceNavigation? original = null;
        var chosen = 0;
        main.WorkspaceSurfaceRequested += async navigation =>
        {
            if (navigation.Target == Kora.Core.Commands.WorkspaceSurfaceTarget.OpenNamedConversation)
            {
                original = navigation;
                await navigation.VoiceChoice!("Exact numbered page.", navigation.IsAdmitted,
                    TestContext.Current.CancellationToken);
                presented.TrySetResult();
                await closed.Task;
            }
            else if (navigation.Target == Kora.Core.Commands.WorkspaceSurfaceTarget.NamedConversationChoice)
            { chosen++; }
        };
        if (namedFirst)
        {
            var opening = f.RaiseActivatedTranscriptAsync("Kora, open conversation \"Planning\"", 1);
            await presented.Task.WaitAsync(TestContext.Current.CancellationToken);
            await f.RaiseActivatedTranscriptAsync("Kora, confirm answer reply", 1);
            original!.IsAdmitted().Should().BeFalse();
            await f.RunAsync("conversation choice 1");
            closed.TrySetResult();
            await opening;
        }
        else
        {
            await f.RaiseActivatedTranscriptAsync("Kora, reply to latest answer PRIVATE_VOICE_BODY", 1);
            main.Transcript.Should().Contain("Readback complete");
            await f.RaiseActivatedTranscriptAsync("Kora, conversation choice 1", 1);
            await f.RaiseActivatedTranscriptAsync("Kora, confirm answer reply", 1);
        }
        submitted.Should().Be(0);
        chosen.Should().Be(0);
        f.HostStore.Records.Should().BeEmpty();
        main.Transcript.Should().NotContain("PRIVATE_VOICE_BODY");
    }

    [Fact]
    public async Task RenamingWithListeningOnCannotReviveOrConfirmPendingAnswerReply()
    {
        var f = await AutomaticConfirmationHost(false);
        await using var host = f.ViewModel;
        var selection = BindEvidenceSelection(host);
        host.BindAssistantReplyVoiceSelection(() => selection);
        MainViewModel.AssistantReplyVoiceCapture? review = null;
        var submissions = 0;
        var retired = false;
        host.AssistantReplyVoiceRequested += capture =>
        {
            review = capture;
            capture.TryBind(() => !retired, () =>
            {
                submissions++;
                return Task.FromResult<ConversationSubmissionReceipt?>(null);
            }, () => retired = true).Should().BeTrue();
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, reply to latest answer PRIVATE_VOICE_BODY", 1);
        host.Transcript.Should().Contain("Readback complete");
        review.Should().NotBeNull();
        review!.IsCurrent.Should().BeTrue();
        host.IsVoiceEnabled.Should().BeTrue();

        await host.SetAssistantNameAsync("Nova");
        host.AssistantName.Should().Be("Nova");
        host.IsVoiceEnabled.Should().BeTrue();
        review.IsAdmitted.Should().BeFalse();
        review.IsCurrent.Should().BeFalse();
        await f.RaiseActivatedTranscriptAsync("Nova, confirm answer reply", 1);

        submissions.Should().Be(0);
        retired.Should().BeTrue();
        host.Transcript.Should().Contain("Answer reply was not confirmed").And.NotContain("PRIVATE_VOICE_BODY");
        f.TextToSpeech.SpokenText.Should().NotContain("PRIVATE_VOICE_BODY");
    }

    [Fact]
    public async Task UnexpectedAnswerReplyFailureReleasesOwnedBusyStateAndIsSurfaced()
    {
        var f = await AutomaticConfirmationHost(false);
        await using var host = f.ViewModel;
        var selection = BindEvidenceSelection(host);
        host.BindAssistantReplyVoiceSelection(() => selection);
        var calls = 0;
        host.AssistantReplyVoiceRequested += capture =>
        {
            calls++;
            if (calls == 1) { throw new NotSupportedException("private marker"); }
            capture.Refusal = "Another answer is selected for Reply.";
            return Task.FromResult(false);
        };
        var first = () => f.RaiseActivatedTranscriptAsync("Kora, reply to latest answer Follow-up", 1);
        await first.Should().ThrowAsync<NotSupportedException>();
        host.Transcript.Should().NotContain("private marker");
        await f.RaiseActivatedTranscriptAsync("Kora, reply to latest answer Follow-up", 1);
        calls.Should().Be(2);
        host.Transcript.Should().Contain("Another answer");
    }

    [Theory]
    [InlineData("answer")]
    [InlineData("unavailable")]
    [InlineData("stale-terminal")]
    public async Task AnswerReplyReportsOnlyActualCurrentTerminalOutcome(string outcome)
    {
        var f = await AutomaticConfirmationHost();
        await using var host = f.ViewModel;
        await host.SetAssistantNameAsync("Nova");
        var current = true;
        var selection = BindEvidenceSelection(host, () => current, named: false);
        host.BindAssistantReplyVoiceSelection(() => selection);
        host.AssistantReplyVoiceRequested += capture =>
        {
            capture.TryBind(() => false, () => throw new InvalidOperationException(), () => { }).Should().BeFalse();
            capture.TryBind(() => current, () =>
            {
                var message = SpeechAnswer(capture.Request, "private final answer");
                if (outcome is "unavailable") { message = message with { AssistantResponse = null }; }
                if (outcome is "stale-terminal") { current = false; }
                return Task.FromResult<ConversationSubmissionReceipt?>(new(message,
                    new(capture.Request, new(3), message.ExpectedTaskState)));
            }, () => { }).Should().BeTrue();
            return Task.FromResult(true);
        };
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = "confirm answer reply";
        await f.RaiseActivatedTranscriptAsync("Nova, reply to latest answer Private follow-up", 1);
        f.TextToSpeech.SpokenText.Should().Contain("Replying to Nova's latest answer")
            .And.Contain("otherwise Nova records").And.NotContain("Kora");
        host.Transcript.Should().Contain(outcome is "answer" ? "Nova answered" : outcome is "unavailable"
            ? "Nova did not answer" : "No answer claimed").And.NotContain("private final answer");
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("native")]
    [InlineData("speech")]
    public async Task AnswerReplyChangedDuringReadbackNeverConfirms(string change)
    {
        var f = await AutomaticConfirmationHost();
        await using var host = f.ViewModel;
        var selected = true;
        var current = true;
        var selection = BindEvidenceSelection(host, () => selected);
        host.BindAssistantReplyVoiceSelection(() => selection);
        var calls = 0;
        host.AssistantReplyVoiceRequested += capture =>
        {
            capture.TryBind(() => current, () =>
            {
                calls++;
                return Task.FromResult<ConversationSubmissionReceipt?>(null);
            }, () => { });
            return Task.FromResult(true);
        };
        f.TextToSpeech.BeforeSpeak = () =>
        {
            f.Voice.EarlyTranscript = "confirm answer reply";
            f.Voice.BeforeStopFailure = () =>
            {
                if (change is "selection") { selected = false; }
                else if (change is "native") { current = false; }
                else { host.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
            };
        };
        await f.RaiseActivatedTranscriptAsync("Kora, reply to latest answer Follow-up", 1);
        calls.Should().Be(0);
    }

    [Fact]
    public async Task AnswerReplyPreparationCannotBeReenteredOrPublishAfterNewInput()
    {
        var f = await AutomaticConfirmationHost(false);
        await using var host = f.ViewModel;
        var selection = BindEvidenceSelection(host);
        host.BindAssistantReplyVoiceSelection(() => selection);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        host.AssistantReplyVoiceRequested += async capture =>
        {
            calls++;
            entered.TrySetResult();
            await release.Task;
            capture.TryBind(() => true, () => throw new InvalidOperationException(), () => { }).Should().BeFalse();
            return false;
        };
        var operation = f.RaiseActivatedTranscriptAsync("Kora, reply to latest answer Follow-up", 1);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await f.RunAsync("Kora, reply to latest answer Replacement");
        release.TrySetResult();
        await operation;
        calls.Should().Be(1);
    }

    [Theory]
    [InlineData("confirm answer reply", 1)]
    [InlineData("cancel answer reply", 0)]
    [InlineData("yes", 0)]
    public async Task AnswerReplyRequiresExactDecisionAndNeverSpeaksBodyOrAnswer(string reply, int expected)
    {
        var f = await AutomaticConfirmationHost();
        await using var host = f.ViewModel;
        var selection = BindEvidenceSelection(host);
        host.BindAssistantReplyVoiceSelection(() => selection);
        var calls = 0;
        var retired = false;
        host.AssistantReplyVoiceRequested += capture =>
        {
            capture.Body.Should().Be(" Private follow-up!  ");
            capture.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            capture.Conversation.Should().BeSameAs(selection);
            capture.TryBind(() => !retired, () =>
            {
                HostActivity.RequireCurrent().Request.Should().BeSameAs(capture.Request);
                calls++;
                return Task.FromResult<ConversationSubmissionReceipt?>(null);
            }, () => retired = true).Should().BeTrue();
            capture.TryBind(() => true, () => throw new InvalidOperationException(), () => { }).Should().BeFalse();
            return Task.FromResult(true);
        };
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        await f.RaiseActivatedTranscriptAsync("Kora, reply to latest answer  Private follow-up!  ", 1);
        calls.Should().Be(expected, host.Transcript);
        retired.Should().BeTrue();
        f.TextToSpeech.SpokenText.Should().Contain("Selected conversation").And.Contain("latest answer")
            .And.Contain("local-only").And.Contain("no tools").And.Contain("60 seconds")
            .And.Contain("earlier user message is not included").And.NotContain("Private follow-up!");
        f.Voice.StartedPhrases.Should().Equal("confirm answer reply", "cancel answer reply");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        await f.RaiseActivatedTranscriptAsync("Kora, confirm answer reply", 1);
        calls.Should().Be(expected, "confirmation is single-use");
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("stale")]
    [InlineData("input")]
    [InlineData("selection")]
    [InlineData("binding")]
    [InlineData("owner")]
    [InlineData("speech")]
    [InlineData("name")]
    [InlineData("privacy")]
    [InlineData("typed")]
    [InlineData("unprefixed")]
    public async Task ExplicitAnswerReplyRevalidatesOriginalSourceAndVoiceAuthority(string change)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var host = f.ViewModel;
        var selected = true;
        var selection = BindEvidenceSelection(host, () => selected);
        host.BindAssistantReplyVoiceSelection(() => selection);
        var current = true;
        var calls = 0;
        host.AssistantReplyVoiceRequested += capture =>
        {
            capture.TryBind(() => current, () =>
            {
                calls++;
                return Task.FromResult<ConversationSubmissionReceipt?>(null);
            }, () => current = false).Should().BeTrue();
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, reply to latest answer Follow-up", 1);
        host.Transcript.Should().Contain("Readback complete");
        switch (change)
        {
            case "stale": current = false; break;
            case "input": await f.RunAsync("help"); break;
            case "selection": selected = false; break;
            case "binding": host.BindAssistantReplyVoiceSelection(null); break;
            case "owner": host.BindVoiceOwnershipGate(() => false); break;
            case "speech": host.DefaultResponseMode = ResponseOutputMode.VisualOnly; break;
            case "name": await host.SetAssistantNameAsync("Nova"); break;
            case "privacy": host.CloseForObservedPrivacyEvent("fixture", true); break;
        }
        if (change is "typed") { await f.RunAsync("confirm answer reply"); }
        else { await f.RaiseActivatedTranscriptAsync((change is "unprefixed" ? "" : "Kora, ")
            + (change is "cancel" ? "cancel answer reply" : "confirm answer reply"), 1); }
        calls.Should().Be(change is "confirm" ? 1 : 0, host.Transcript);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("no-selection")]
    [InlineData("unbound")]
    [InlineData("stale")]
    [InlineData("prepare-fault")]
    [InlineData("playback")]
    [InlineData("speech")]
    [InlineData("invalid")]
    [InlineData("refusal")]
    public async Task UnavailableAnswerReplyCannotLeaveConfirmableAuthority(string fault)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var host = f.ViewModel;
        var selection = BindEvidenceSelection(host, named: false);
        host.BindAssistantReplyVoiceSelection(() => fault is "no-selection" ? null : selection);
        var calls = 0;
        if (fault is not "missing")
        {
            host.AssistantReplyVoiceRequested += capture =>
            {
                if (fault is "prepare-fault") { throw new IOException("private marker"); }
                if (fault is "refusal") { capture.Refusal = "Another answer is selected for Reply."; return Task.FromResult(false); }
                if (fault is not "unbound")
                {
                    capture.TryBind(() => fault is not "stale", () =>
                    {
                        calls++;
                        return Task.FromResult<ConversationSubmissionReceipt?>(null);
                    }, () => { });
                }
                return Task.FromResult(true);
            };
        }
        if (fault is "playback") { f.TextToSpeech.SpeakException = new IOException("private marker"); }
        if (fault is "speech") { host.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        await f.RaiseActivatedTranscriptAsync("Kora, reply to latest answer" + (fault is "invalid" ? "" : " Follow-up"), 1);
        if (fault is "refusal") { host.Transcript.Should().Contain("Another answer"); }
        await f.RaiseActivatedTranscriptAsync("Kora, confirm answer reply", 1);
        calls.Should().Be(0);
        host.Transcript.Should().NotContain("private marker");
    }
}
