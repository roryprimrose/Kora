using AwesomeAssertions;

using Kora.Application.UnitTests.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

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
}
