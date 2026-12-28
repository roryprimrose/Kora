using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.UnitTests.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task RetiredDraftCommandWithScheduleStaysLocal()
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var setup = SessionRoutingTests.CreateAutomationQuestion();
        await using var service = setup.Service;
        model.BindAutomationConversation(service);
        model.PublishForegroundConversationTarget(new(setup.Source, static () => true));

        await model.RunChatCommandAsync("Kora, open new request with private text at 9 am every day");

        model.Transcript.Should().Contain("no longer available").And.NotContain("private text");
        setup.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task AutomationOpensOnlyTheExactPendingQuestionWithoutRecordingOrAnswering(bool voice, bool replaced)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var setup = SessionRoutingTests.CreateAutomationQuestion();
        await using var service = setup.Service;
        var recorder = new RecordingReplies(true);
        var navigation = new PendingNavigationFake { DuringCapture = replaced ? setup.Replace : null };
        model.BindPendingQuestionNavigation(navigation);
        model.BindChatReplyRecorder(recorder);
        model.BindAutomationConversation(service);
        model.PublishForegroundConversationTarget(new(setup.Source, static () => true));
        model.BindSessionRouting((_, _, _) => throw new InvalidOperationException("No general routing or inference."));
        async Task<string> Submit(string text)
        {
            if (voice)
            {
                await f.RaiseActivatedTranscriptAsync("Kora, " + text, 1);
                return model.ResponseBody;
            }
            using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Request);
            var result = string.Empty;
            var input = model.CaptureAutomation(text, setup.Source, RequestOrigin.LocalUi)!;
            await model.SubmitChatAutomation(input, setup.Source, static () => true,
                body => { result = body; return static () => { }; }, TestContext.Current.CancellationToken);
            return result;
        }
        (await Submit("What did I miss?")).Should().Contain("Beta: Needs an answer");
        await Submit("Open question 1");
        navigation.Session.Should().Be(setup.Question.Request.SessionId.Value);
        navigation.Task.Should().Be(setup.Question.Request.TaskId.Value);
        navigation.FocusCalls.Should().Be(replaced ? 0 : 1);
        recorder.Admitted.Should().BeEmpty();
        recorder.Retained.Should().BeEmpty();
        setup.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData("retire")]
    [InlineData("privacy")]
    [InlineData("stop-all")]
    public async Task ChatManagementNeedsItsOriginalChatAndChannelAndEndsWhenRetired(string retirement)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var setup = SessionRoutingTests.CreateAutomationQuestion();
        await using var service = setup.Service;
        model.RetireAutomation();
        model.CaptureAutomation("What did I miss?", setup.Source, RequestOrigin.LocalUi).Should().BeNull();
        model.BindAutomationConversation(service);
        model.CaptureAutomation(" ", setup.Source, RequestOrigin.LocalUi).Should().BeNull();
        var other = setup.Source with { Metadata = null };
        using (HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request))
        {
            var moved = model.CaptureAutomation("What did I miss?", setup.Source, RequestOrigin.LocalUi)!;
            await FluentActions.Awaiting(() => model.SubmitChatAutomation(moved, other, static () => true,
                static _ => static () => { }, TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
            var spoken = model.CaptureAutomation("What did I miss?", setup.Source, RequestOrigin.ActivatedVoice)!;
            await FluentActions.Awaiting(() => model.SubmitChatAutomation(spoken, setup.Source, static () => true,
                static _ => static () => { }, TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
            var input = model.CaptureAutomation("What did I miss?", setup.Source, RequestOrigin.LocalUi)!;
            await model.SubmitChatAutomation(input, setup.Source, static () => true, static _ => static () => { },
                TestContext.Current.CancellationToken);
        }
        model.CaptureAutomation("Why did they fail?", setup.Source, RequestOrigin.LocalUi).Should().NotBeNull();
        switch (retirement)
        {
            case "privacy": model.CloseForObservedPrivacyEvent("Windows session locked.", hidePresentation: false); break;
            case "stop-all":
                model.BindAllWorkStop(static (_, _, _) => Task.FromResult(new AllWorkStopResult(AllWorkStopResult.OutcomeKind.NothingToStop)));
                (await model.StopAllWorkAsync(token: TestContext.Current.CancellationToken)).Outcome
                    .Should().Be(AllWorkStopResult.OutcomeKind.NothingToStop);
                break;
            default: model.RetireAutomation(); break;
        }
        model.CaptureAutomation("Why did they fail?", setup.Source, RequestOrigin.LocalUi).Should().BeNull();
        setup.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData("focus")]
    [InlineData("hidden")]
    [InlineData("superseded")]
    public async Task ChatManagementIsNotShownWhenTheChatRetiresBeforePresentation(string stage)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var presented = true;
        var late = false;
        AutomationConversationService? owner = null;
        var setup = SessionRoutingTests.CreateAutomationQuestion(audit =>
        {
            if (!late || audit.Outcome != SecurityAuditOutcome.Succeeded) { return; }
            if (string.Equals(stage, "hidden", StringComparison.Ordinal)) { presented = false; }
            else { owner!.Retire(); }
        });
        await using var service = owner = setup.Service;
        var navigation = new PendingNavigationFake { DuringCapture = () => presented = false };
        model.BindPendingQuestionNavigation(navigation);
        model.BindAutomationConversation(service);
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        async Task<string?> Submit(string text)
        {
            string? shown = null;
            var input = model.CaptureAutomation(text, setup.Source, RequestOrigin.LocalUi)!;
            await model.SubmitChatAutomation(input, setup.Source, () => presented,
                body => { shown = body; return static () => { }; }, TestContext.Current.CancellationToken);
            return shown;
        }
        if (string.Equals(stage, "focus", StringComparison.Ordinal))
        {
            (await Submit("What did I miss?")).Should().NotBeNull();
            await FluentActions.Awaiting(() => Submit("Open question 1")).Should().ThrowAsync<OperationCanceledException>();
            navigation.FocusCalls.Should().Be(0);
        }
        else
        {
            late = true;
            string? shown = "unset";
            await FluentActions.Awaiting(async () => shown = await Submit("What did I miss?"))
                .Should().ThrowAsync<OperationCanceledException>();
            shown.Should().Be("unset");
        }
        setup.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData("current")]
    [InlineData("stale")]
    [InlineData("retired")]
    [InlineData("late")]
    public async Task TypedManagementUsesOnlyTheCurrentForegroundChat(string state)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var live = true;
        var setup = SessionRoutingTests.CreateAutomationQuestion(audit =>
        {
            if (string.Equals(state, "late", StringComparison.Ordinal) && audit.Outcome == SecurityAuditOutcome.Succeeded)
            { live = false; }
        });
        await using var service = setup.Service;
        var navigation = new PendingNavigationFake { DuringCapture = () => live = false };
        model.BindPendingQuestionNavigation(navigation);
        model.BindAutomationConversation(service);
        model.BindSessionRouting((_, _, _) => throw new InvalidOperationException("No general routing or inference."));
        model.PublishForegroundConversationTarget(new(setup.Source, () => live));
        if (string.Equals(state, "stale", StringComparison.Ordinal)) { live = false; }
        await f.RunAsync("What did I miss?");
        switch (state)
        {
            case "stale":
                model.ResponseTitle.Should().Be("Management is unavailable.");
                break;
            case "late":
                model.ResponseTitle.Should().NotBe("Session management").And.NotBe("I couldn't confirm the request.");
                model.ResponseBody.Should().NotContain("Beta");
                break;
            case "retired":
                model.ResponseBody.Should().Contain("Beta: Needs an answer");
                await f.RunAsync("Open question 1");
                navigation.Captures.Should().Be(1);
                navigation.FocusCalls.Should().Be(0);
                model.ResponseTitle.Should().NotBe("Session management").And.NotBe("I couldn't confirm the request.");
                break;
            default:
                model.ResponseTitle.Should().Be("Session management");
                model.ResponseBody.Should().Contain("Beta: Needs an answer");
                break;
        }
        setup.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData("speak")]
    [InlineData("silent")]
    [InlineData("interrupted")]
    [InlineData("retired")]
    public async Task SpokenReminderReviewIsReadExactlyBeforeItIsShown(string mode)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var setup = SessionRoutingTests.CreateAutomationQuestion();
        await using var service = setup.Service;
        var live = true;
        model.BindAutomationConversation(service);
        model.BindSessionRouting((_, _, _) => throw new InvalidOperationException("No general routing or inference."));
        model.PublishForegroundConversationTarget(new(setup.Source, () => live));
        if (string.Equals(mode, "silent", StringComparison.Ordinal)) { model.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (string.Equals(mode, "interrupted", StringComparison.Ordinal)) { f.TextToSpeech.BeforeSpeak = () => live = false; }
        if (string.Equals(mode, "retired", StringComparison.Ordinal))
        {
            model.PropertyChanged += (_, e) =>
            {
                if (string.Equals(e.PropertyName, nameof(f.ViewModel.IsSpeaking), StringComparison.Ordinal)
                    && !model.IsSpeaking && f.TextToSpeech.SpokenText is not null) { live = false; }
            };
        }
        await f.RaiseActivatedTranscriptAsync("Kora, Remind me in 30 minutes to call John", 1);
        switch (mode)
        {
            case "speak":
                f.TextToSpeech.SpokenText.Should().Contain("call John");
                model.ResponseTitle.Should().Be("Session management");
                model.ResponseBody.Should().Be(f.TextToSpeech.SpokenText);
                break;
            case "silent":
                model.ResponseTitle.Should().Be("I couldn't confirm the request.");
                break;
            default:
                f.TextToSpeech.SpokenText.Should().Contain("call John");
                model.ResponseTitle.Should().NotBe("Session management").And.NotBe("I couldn't confirm the request.");
                break;
        }
        setup.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task SpokenManagementNeedsTheAssistantNameAndOtherSpeechRetiresItsReview()
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var setup = SessionRoutingTests.CreateAutomationQuestion();
        await using var service = setup.Service;
        model.BindAutomationConversation(service);
        model.BindSessionRouting((_, _, _) => throw new InvalidOperationException("No general routing or inference."));
        model.PublishForegroundConversationTarget(new(setup.Source, static () => true));
        await f.RaiseActivatedTranscriptAsync("What did I miss?", 1);
        model.ResponseTitle.Should().Be("Activate me first.");
        await f.RaiseActivatedTranscriptAsync("Kora, What did I miss?", 2);
        model.CaptureAutomation("Why did they fail?", setup.Source, RequestOrigin.ActivatedVoice).Should().NotBeNull();
        await f.RaiseActivatedTranscriptAsync("Kora, stop speaking", 3);
        model.CaptureAutomation("Why did they fail?", setup.Source, RequestOrigin.ActivatedVoice).Should().BeNull();
        setup.Messages.Should().BeEmpty();
    }
}
