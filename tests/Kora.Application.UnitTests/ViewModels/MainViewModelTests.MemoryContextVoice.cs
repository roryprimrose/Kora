using AwesomeAssertions;
using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Memory;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("answer")]
    [InlineData("unavailable")]
    [InlineData("stale-terminal")]
    public async Task MemoryAnswerReportsOnlyTheActualCurrentConversationOutcome(string outcome)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        await AdmitAnswerMemory(service, store);
        var current = true;
        SelectMemoryConversation(f, store, () => current);
        MainViewModel.MemoryContextVoiceCapture? observed = null;
        main.MemoryContextVoiceRequested += capture =>
        {
            observed = capture;
            capture.TryBind(static () => false, () => throw new InvalidOperationException(), static () => { }).Should().BeFalse();
            capture.TryBind(() => current, () =>
            {
                var request = new HostRequest(new(Guid.NewGuid()), capture.Target.Authority.SessionId,
                    new(Guid.NewGuid()), RequestOrigin.ActivatedVoice);
                var message = SpeechAnswer(request, "PRIVATE_FINAL_ANSWER");
                if (outcome is "unavailable") { message = message with { AssistantResponse = null }; }
                if (outcome is "stale-terminal") { current = false; }
                return Task.FromResult<ConversationSubmissionReceipt?>(new(message, new(request, new(3), message.ExpectedTaskState)));
            }, static () => { }).Should().BeTrue();
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, memory list selected", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, memory answer 1 question PRIVATE_QUESTION", 2);
        await f.RaiseActivatedTranscriptAsync("Kora, confirm memory choice", 3);
        main.ResponseTitle.Should().Be(outcome is "answer" ? "Memory answer completed." : outcome is "unavailable"
            ? "Memory answer not confirmed." : "Memory choice ready.");
        main.ResponseBody.Should().NotContain("PRIVATE_FINAL_ANSWER").And.NotContain("PRIVATE_QUESTION");
        observed!.Question.Should().BeEmpty();
        await observed.Invoking(value => value.ConfirmAsync()).Should().ThrowAsync<InvalidOperationException>();
        observed.TryBind(static () => true, () => throw new InvalidOperationException(), static () => { }).Should().BeFalse();
        observed.Dispose();
    }

    private static async Task AdmitAnswerMemory(Kora.Application.Memory.MemoryManagementService service, SessionCommandStore store)
    {
        var row = await SeedMemory(service, store);
        var session = store.Session.Authority.SessionId.Value;
        await service.ExecuteAsync(new(MemoryCommandOperation.Inspect, session, row.Id, row.Revision),
            RequestOrigin.LocalUi, static () => true, TestContext.Current.CancellationToken);
        var reviewed = await service.ExecuteAsync(new(MemoryCommandOperation.Review, session, row.Id, row.Revision, Accept: true),
            RequestOrigin.LocalUi, static () => true, TestContext.Current.CancellationToken);
        await service.ExecuteAsync(new(MemoryCommandOperation.Admit, session, row.Id, reviewed.Memories.Single().Revision),
            RequestOrigin.LocalUi, static () => true, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("confirm memory choice", 1)]
    [InlineData("cancel memory choice", 0)]
    [InlineData("yes", 0)]
    public async Task MemoryAnswerAutomaticChoiceIsContentFreeSingleUseAndVoiceOrigin(string reply, int expected)
    {
        var f = await AutomaticConfirmationHost();
        await using var main = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        await AdmitAnswerMemory(service, store);
        SelectMemoryConversation(f, store);
        var confirmed = 0;
        var retired = 0;
        MainViewModel.MemoryContextVoiceCapture? observed = null;
        main.MemoryContextVoiceRequested += capture =>
        {
            observed = capture;
            HostActivity.RequireCurrent().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            capture.Question.Should().Be("PRIVATE_QUESTION");
            capture.Selection.Should().ContainSingle().Which.Review.Should().Be(MemoryReviewState.Admitted);
            capture.TryBind(static () => true, () =>
            {
                HostActivity.RequireCurrent().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                confirmed++;
                return Task.FromResult<ConversationSubmissionReceipt?>(null);
            }, () => retired++).Should().BeTrue();
            capture.TryBind(static () => true, () => throw new InvalidOperationException(), static () => { }).Should().BeFalse();
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, memory list selected", 1);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        await f.RaiseActivatedTranscriptAsync("Kora, memory answer 1 question PRIVATE_QUESTION", 2);
        confirmed.Should().Be(expected, main.ResponseBody);
        f.TextToSpeech.SpokenText.Should().Contain("Memory conversation").And.Contain("1 chosen memories")
            .And.Contain("Row 1. Classification Decision. Session scope.").And.Contain("LOCAL ONLY, NO TOOLS")
            .And.Contain("Single use within two minutes").And.Contain("not copied into retained conversation history")
            .And.Contain("retention").And.Contain("not guaranteed")
            .And.NotContain(PrivateMemoryValue).And.NotContain("PRIVATE_QUESTION");
        f.Voice.StartedPhrases.Should().Equal("confirm memory choice", "cancel memory choice");
        if (reply is "yes") { await f.RaiseActivatedTranscriptAsync("Kora, cancel memory choice", 3); }
        observed!.Question.Should().BeEmpty();
        observed.Selection.Should().BeEmpty();
        retired.Should().Be(1);
        await f.RaiseActivatedTranscriptAsync("Kora, confirm memory choice", 4);
        confirmed.Should().Be(expected);
    }

    [Theory]
    [InlineData("confirm", 1)]
    [InlineData("selection", 0)]
    [InlineData("memory", 0)]
    [InlineData("readback", 0)]
    [InlineData("review", 0)]
    [InlineData("cancel", 0)]
    [InlineData("typed-confirm", 0)]
    [InlineData("speech", 0)]
    [InlineData("during-confirm", 0)]
    public async Task MemoryAnswerExplicitChoiceRevalidatesSelectionSnapshotAndReview(string boundary, int expected)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        await AdmitAnswerMemory(service, store);
        var current = true;
        var review = true;
        SelectMemoryConversation(f, store, () => current);
        var confirmed = 0;
        main.MemoryContextVoiceRequested += capture =>
        {
            capture.TryBind(() => review, () =>
            {
                confirmed++;
                return Task.FromResult<ConversationSubmissionReceipt?>(null);
            }, static () => { }).Should().BeTrue();
            return Task.FromResult(true);
        };
        await f.RaiseActivatedTranscriptAsync("Kora, memory list selected", 1);
        if (boundary is "readback") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        await f.RaiseActivatedTranscriptAsync("Kora, memory answer 1 question PRIVATE_QUESTION", 2);
        if (boundary is "selection") { current = false; }
        if (boundary is "review") { review = false; }
        if (boundary is "memory")
        {
            var row = (await ReadMemoryRows(service, store)).Memories.Single();
            await service.ExecuteAsync(new(MemoryCommandOperation.Disable, store.Session.Authority.SessionId.Value, row.Id, row.Revision),
                RequestOrigin.LocalUi, static () => true, TestContext.Current.CancellationToken);
        }
        if (boundary is "speech") { main.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "during-confirm") { store.BeforeMemoryRead = () => current = false; }
        if (boundary is "cancel") { await f.RaiseActivatedTranscriptAsync("Kora, cancel memory choice", 3); }
        if (boundary is "typed-confirm") { await f.RunAsync("confirm memory choice"); }
        else { await f.RaiseActivatedTranscriptAsync("Kora, confirm memory choice", 4); }
        confirmed.Should().Be(expected, main.ResponseBody);
        main.ResponseBody.Should().NotContain("PRIVATE_QUESTION").And.NotContain(PrivateMemoryValue);
    }

    [Theory]
    [InlineData("missing-list")]
    [InlineData("out-of-range")]
    [InlineData("pending")]
    [InlineData("typed")]
    [InlineData("missing-handler")]
    [InlineData("unbound")]
    [InlineData("prepare-failure")]
    [InlineData("confirm-failure")]
    public async Task MemoryAnswerUnavailableReviewCannotConfirmOrExposeQuestion(string boundary)
    {
        var f = await AutomaticConfirmationHost(false);
        await using var main = f.ViewModel;
        var (store, service) = BindMemories(f);
        await using var owned = service;
        if (boundary is "pending") { await SeedMemory(service, store); }
        else { await AdmitAnswerMemory(service, store); }
        SelectMemoryConversation(f, store);
        if (boundary is not "missing-handler")
        {
            main.MemoryContextVoiceRequested += capture =>
            {
                if (boundary is "prepare-failure") { throw new IOException("PRIVATE_ERROR"); }
                if (boundary is not "unbound")
                {
                    capture.TryBind(static () => true, () => throw new IOException("PRIVATE_ERROR"), static () => { })
                        .Should().BeTrue();
                }
                return Task.FromResult(true);
            };
        }
        if (boundary is not "missing-list") { await f.RaiseActivatedTranscriptAsync("Kora, memory list selected", 1); }
        var command = "memory answer " + (boundary is "out-of-range" ? "2" : "1") + " question PRIVATE_QUESTION";
        if (boundary is "typed") { await f.RunAsync(command); }
        else { await f.RaiseActivatedTranscriptAsync("Kora, " + command, 2); }
        await f.RaiseActivatedTranscriptAsync("Kora, confirm memory choice", 3);
        main.ResponseTitle.Should().Be("Memory choice not confirmed.");
        main.ResponseBody.Should().NotContain("PRIVATE_ERROR").And.NotContain("PRIVATE_QUESTION").And.NotContain(PrivateMemoryValue);
    }
}
