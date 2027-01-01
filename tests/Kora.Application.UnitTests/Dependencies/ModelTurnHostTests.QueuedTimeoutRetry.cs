using System.Collections.Immutable;
using System.Text;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    private static ModelProviderReply TimedOutReply() =>
        new(ModelTurnOutcome.TimedOut, ModelProviderSelection.OllamaCandidate, Reason: ModelTurnReason.DeadlineExceeded);

    private static async Task<(ConversationSubmissionReceipt TimedOut, List<ConversationQueuedSubmission> Held)> TimeOutWithHeldMessagesAsync(
        Fixture f, SessionConversationService service, SessionWorkspaceEntry target, int waiting)
    {
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var original = await service.SubmitQueuedAsync(target, "timed out original", static () => true, Token);
        var held = new List<ConversationQueuedSubmission>();
        for (var index = 0; index < waiting; index++)
        { held.Add(await service.SubmitQueuedAsync(target, "held follow-up " + index, static () => true, Token)); }
        provider.SetResult(TimedOutReply());
        var timedOut = (await original.Completion.WaitAsync(Token)).RequireReceipt();
        f.Adapter.Pending = null;
        timedOut.Message.Outcome.Should().Be(ModelTurnOutcome.TimedOut);
        timedOut.Message.RetryModel.Should().BeNull("a timeout uses the reviewed current-model retry, never one-click same-model retry");
        return (timedOut, held);
    }

    private static async Task<ConversationSubmissionReceipt> ExpireHeldAsync(Fixture f, ConversationQueuedSubmission held)
    {
        // The held message re-arms its own wait after each lane change; fire until its original deadline is observed.
        for (var attempt = 0; attempt < 1000 && !held.Completion.IsCompleted; attempt++)
        {
            f.Time.FireDeadline();
            await Task.Delay(1, Token);
        }
        var expired = (await held.Completion.WaitAsync(Token)).RequireReceipt();
        expired.Message.Outcome.Should().Be(ModelTurnOutcome.Denied);
        expired.Message.Reason.Should().Be(ModelTurnReason.ContextExpired);
        expired.Message.Execution.Should().BeNull();
        return expired;
    }

    [Fact]
    public async Task TimedOutMessageRetriesAheadWithTheCurrentModelWhileWaitingMessagesStayHeldInOrderUntilResume()
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = true;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var (timedOut, held) = await TimeOutWithHeldMessagesAsync(f, service, target, 2);
        var originalModel = f.ProfileCatalogue.Model;
        var chosen = Profile() with { Model = new("second-model") };
        f.ProfileCatalogue.Model = "second-model";
        f.ProfilePreferences.Value = new(ProviderService.Local, [chosen]);
        using var root = f.Root();

        var review = await service.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token);
        review.SameModel.Should().BeFalse("a timeout uses the reviewed current-model retry, never one-click same-model retry");
        review.PreservesLaterMessages.Should().BeTrue();
        review.WaitingMessages.Should().Be(2);
        review.ExpiredMessages.Should().Be(0);
        var wires = new List<string>();
        f.Adapter.OnRun = () => wires.Add(Encoding.UTF8.GetString(f.Adapter.Wire!));
        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("retry answer marker", null));
        var retried = await service.ConfirmNativeRetryAsync(review, Token);

        retried.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.Adapter.Profile.Should().Be(chosen, "the reviewed retry uses the chat's current model, not the timed-out attempt's");
        wires.Should().ContainSingle().Which.Should().NotContain("held follow-up");
        held.Should().OnlyContain(item => !item.Completion.IsCompleted);
        var queue = await service.ReadPendingConversationAsync(target, static () => true, Token);
        queue.Paused.Should().BeTrue("the waiting messages are never released automatically");
        queue.Turns.Select(item => item.Submission.Message.Request)
            .Should().Equal(held.Select(item => item.Receipt.Message.Request));
        f.NativeLinks.Should().ContainSingle().Which.PreservesTail.Should().BeTrue();
        (await service.ReadActivePathAsync(target, static () => true, Token))!.Active.Select(item => item.Request)
            .Should().Equal(held[0].Receipt.Message.Request, held[1].Receipt.Message.Request, retried.Message.Request);
        await service.Invoking(value => value.ConfirmNativeRetryAsync(review, Token)).Should().ThrowAsync<InvalidOperationException>();
        f.Adapter.Calls.Should().Be(2);

        f.ProfileCatalogue.Model = originalModel;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        await service.ResumePendingConversationAsync(target, queue.Revision, static () => true, Token);
        foreach (var item in held)
        { (await item.Completion.WaitAsync(Token)).RequireReceipt().Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded); }
        f.Adapter.Calls.Should().Be(4);
        wires.Skip(1).Should().HaveCount(2).And.OnlyContain(wire => !wire.Contains("retry answer marker", StringComparison.Ordinal),
            "an earlier waiting message never absorbs the physically later retry");
        f.PendingRecords[timedOut.Message.Request.RequestId].Message.Should().Be(timedOut.Message);
    }

    [Fact]
    public async Task ARetryAheadThatTimesOutAgainKeepsMessagesHeldAndPointsToResumeInsteadOfAnotherRetry()
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = true;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var (timedOut, held) = await TimeOutWithHeldMessagesAsync(f, service, target, 1);
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token);
        f.Adapter.Reply = TimedOutReply();
        var repeated = await service.ConfirmNativeRetryAsync(review, Token);

        repeated.Message.Outcome.Should().Be(ModelTurnOutcome.TimedOut);
        var queue = await service.ReadPendingConversationAsync(target, static () => true, Token);
        queue.Paused.Should().BeTrue();
        queue.Turns.Should().ContainSingle().Which.Submission.Message.Request.Should().Be(held[0].Receipt.Message.Request);
        await service.Invoking(value => value.ReviewNativeRetryAsync(target, repeated.Message, static () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*Choose Resume after a problem*");
        await service.Invoking(value => value.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        held[0].Completion.IsCompleted.Should().BeFalse();
        f.Adapter.Calls.Should().Be(2);

        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("answer", null));
        await service.ResumePendingConversationAsync(target, queue.Revision, static () => true, Token);
        (await held[0].Completion.WaitAsync(Token)).RequireReceipt().Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        var lone = await service.ReviewNativeRetryAsync(target, repeated.Message, static () => true, Token);
        lone.PreservesLaterMessages.Should().BeFalse("with nothing waiting the ordinary reviewed retry applies");
        lone.LaterMessages.Should().Be(0);
        lone.WaitingMessages.Should().Be(0);
        lone.ExpiredMessages.Should().Be(0);
        f.Adapter.Calls.Should().Be(3);
        f.NativeLinks.Should().ContainSingle();
    }

    [Fact]
    public async Task AResumedHostedMessageSendsItsEarlierHostedHistoryButNotTheLaterHostedRetryAnswer()
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = true;
        f.ProviderPreferences.Mode = ModelProviderMode.HostedPreferred;
        f.HostedProcessing = SessionHostedProcessingAuthorization.AllowEligibleHistory;
        f.HostedHistoryPage = (_, cursor, limit) =>
        {
            var messages = f.PendingRecords.Values.Select(item => item.Message).OrderBy(item => item.Sequence).ToArray();
            return new(f.Session, messages.Sum(message => message.Revision), messages.Last().Sequence,
                [.. messages.Where(message => message.Sequence > (cursor?.After ?? 0)).Take(limit)], null);
        };
        var copilot = new HostedRuntime();
        var wires = new List<string>();
        copilot.BeforeTransmission = () => wires.Add(Encoding.UTF8.GetString(copilot.ContextBytes!));
        var host = f.LocalAndCopilotProfiles(copilot);
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var local = f.ProfilePreferences.Value;
        var hosted = new ProviderProfilePreferences(ProviderService.Copilot, [Profile(ProviderService.Copilot)]);
        f.ProfilePreferences.Value = hosted;
        copilot.Reply = new(ModelTurnOutcome.Succeeded, "earlier hosted answer marker");
        (await service.SubmitAsync(target, "earlier hosted question", static () => true, Token)).Message.Outcome
            .Should().Be(ModelTurnOutcome.Succeeded);

        f.ProfilePreferences.Value = local;
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var original = await service.SubmitQueuedAsync(target, "timed out original", static () => true, Token);
        f.ProfilePreferences.Value = hosted;
        var held = await service.SubmitQueuedAsync(target, "held hosted follow-up", static () => true, Token);
        provider.SetResult(TimedOutReply());
        var timedOut = (await original.Completion.WaitAsync(Token)).RequireReceipt();
        f.Adapter.Pending = null;
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token);
        review.PreservesLaterMessages.Should().BeTrue();
        copilot.Reply = new(ModelTurnOutcome.Succeeded, "later hosted retry answer marker");
        var retried = await service.ConfirmNativeRetryAsync(review, Token);
        retried.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        retried.Message.Execution!.Selection.Provider.Should().Be(ModelProviderIdentity.Copilot,
            "the later answer is itself eligible hosted history, so only the order rule can keep it out");
        var queue = await service.ReadPendingConversationAsync(target, static () => true, Token);
        copilot.Reply = new(ModelTurnOutcome.Succeeded, "resumed answer");

        await service.ResumePendingConversationAsync(target, queue.Revision, static () => true, Token);

        (await held.Completion.WaitAsync(Token)).RequireReceipt().Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        wires.Should().HaveCount(3);
        wires[1].Should().Contain("earlier hosted answer marker", "the hosted retry carries the same earlier history");
        var resumed = wires[2];
        resumed.Should().Contain("held hosted follow-up");
        resumed.Should().Contain("earlier hosted answer marker", "admitted earlier hosted history is still sent");
        resumed.Should().NotContain("later hosted retry answer marker", "a resumed message never takes the physically later retry as context");
    }

    private sealed partial class Fixture
    {
        internal ModelTurnHost LocalAndCopilotProfiles(ICopilotTurnRuntime runtime)
        {
            Time.ExpectedDeadline = CopilotTurnAuthorization.MaximumDuration;
            Time.AdditionalExpectedDeadline = TimeSpan.FromSeconds(15);
            var reviews = new HostedTransmissionReviewService(this, Time);
            var local = ModelProviderSelection.OllamaCandidate;
            var hosted = local with { Provider = ModelProviderIdentity.Copilot };
            var host = new ModelTurnHost(this, this, this, registry, this, this, Time,
                [new(local, Gates(local), Time.Now.AddMinutes(5), Adapter),
                    new(hosted, Gates(hosted), Time.Now.AddMinutes(5), new CopilotModelTurnAdapter(runtime, reviews, Time,
                        Microsoft.Extensions.Logging.Abstractions.NullLogger<BoundedModelTurnAdapter>.Instance))],
                ProviderConfiguration, ProfileConfiguration, this, hostedReviews: reviews);
            ownedHosts.Add(host);
            return host;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExpiredWaitingMessagesStayInTheChatAsExpiredWhileTheTimeoutRetriesAhead(bool stillWaiting)
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = true;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var (timedOut, held) = await TimeOutWithHeldMessagesAsync(f, service, target, 1);
        var expired = await ExpireHeldAsync(f, held[0]);
        var waiting = stillWaiting ? await service.SubmitQueuedAsync(target, "held after expiry", static () => true, Token) : null;
        using var root = f.Root();

        var review = await service.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token);
        review.PreservesLaterMessages.Should().BeTrue();
        review.ExpiredMessages.Should().Be(1);
        review.WaitingMessages.Should().Be(stillWaiting ? 1 : 0);
        var retried = await service.ConfirmNativeRetryAsync(review, Token);

        retried.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.Adapter.Calls.Should().Be(2);
        f.PendingRecords[expired.Message.Request.RequestId].Message.Should().Be(expired.Message);
        var active = (await service.ReadActivePathAsync(target, static () => true, Token))!.Active.Select(item => item.Request).ToArray();
        active.Should().Equal(stillWaiting
            ? [expired.Message.Request, waiting!.Receipt.Message.Request, retried.Message.Request]
            : [expired.Message.Request, retried.Message.Request]);
        var queue = await service.ReadPendingConversationAsync(target, static () => true, Token);
        queue.Paused.Should().Be(stillWaiting, "only live waiting messages keep sending held");
        if (waiting is not null)
        {
            waiting.Completion.IsCompleted.Should().BeFalse();
            await service.ResumePendingConversationAsync(target, queue.Revision, static () => true, Token);
            (await waiting.Completion.WaitAsync(Token)).RequireReceipt().Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        }
        f.Adapter.Calls.Should().Be(stillWaiting ? 3 : 2, "an expired message is never sent");
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("expired then waiting")]
    [InlineData("two expired")]
    [InlineData("cancelled then expired")]
    [InlineData("expired then cancelled")]
    public async Task MessagesThatExpireWhileTheEarlierOneRunsKeepThatTimeoutRetryAheadOnlyWhenNothingElsePausedTheChat(string sequence)
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = true;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        var original = await service.SubmitQueuedAsync(target, "timed out original", static () => true, Token);
        var held = await service.SubmitQueuedAsync(target, "held follow-up", static () => true, Token);
        var second = sequence is "two expired" ? await service.SubmitQueuedAsync(target, "second held follow-up", static () => true, Token) : null;
        async Task CancelWaitingAsync()
        {
            var cancelled = await service.SubmitQueuedAsync(target, "cancelled follow-up", static () => true, Token);
            var queue = await service.ReadPendingConversationAsync(target, static () => true, Token);
            await service.CancelPendingConversationAsync(target,
                queue.Turns.Single(item => item.Submission == cancelled.Receipt), queue.Revision, static () => true, Token);
        }
        if (sequence is "cancelled then expired") { await CancelWaitingAsync(); }
        var expired = new List<ConversationSubmissionReceipt> { await ExpireHeldAsync(f, held) };
        if (second is not null) { expired.Add(await ExpireHeldAsync(f, second)); }
        if (sequence is "expired then cancelled") { await CancelWaitingAsync(); }
        var waiting = sequence is "expired" or "two expired" ? null
            : await service.SubmitQueuedAsync(target, "held after expiry", static () => true, Token);
        original.Completion.IsCompleted.Should().BeFalse("the earlier message is still running when the held ones expire");
        provider.SetResult(TimedOutReply());
        var timedOut = (await original.Completion.WaitAsync(Token)).RequireReceipt();
        f.Adapter.Pending = null;
        timedOut.Message.Outcome.Should().Be(ModelTurnOutcome.TimedOut);
        var before = (await service.ReadActivePathAsync(target, static () => true, Token))!.Active;
        using var root = f.Root();

        if (sequence.Contains("cancelled", StringComparison.Ordinal))
        {
            await service.Invoking(value => value.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>("another pause means the timeout can't be retried ahead of the held message")
                .WithMessage("UnsupportedProducer: a later older message*", "only the ordinary retry, which refuses the later messages, is offered");
            f.Adapter.Calls.Should().Be(1);
            f.NativeLinks.Should().BeEmpty();
            waiting!.Completion.IsCompleted.Should().BeFalse();
            (await service.ReadPendingConversationAsync(target, static () => true, Token)).Paused.Should().BeTrue();
            (await service.ReadActivePathAsync(target, static () => true, Token))!.Active.Should().Equal(before);
            return;
        }
        var review = await service.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token);
        review.PreservesLaterMessages.Should().BeTrue();
        review.ExpiredMessages.Should().Be(expired.Count);
        review.WaitingMessages.Should().Be(waiting is null ? 0 : 1);
        var retried = await service.ConfirmNativeRetryAsync(review, Token);

        retried.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.Adapter.Calls.Should().Be(2, "expired messages are never sent");
        foreach (var item in expired)
        { f.PendingRecords[item.Message.Request.RequestId].Message.Should().Be(item.Message); }
        var active = (await service.ReadActivePathAsync(target, static () => true, Token))!.Active.Select(item => item.Request).ToArray();
        active.Should().Equal([.. expired.Select(item => item.Message.Request),
            .. waiting is null ? Array.Empty<HostRequest>() : [waiting.Receipt.Message.Request], retried.Message.Request],
            "the expired messages stay in the chat before the waiting one and the retry");
        if (waiting is not null)
        {
            waiting.Completion.IsCompleted.Should().BeFalse("the waiting message is never released automatically");
            var queue = await service.ReadPendingConversationAsync(target, static () => true, Token);
            queue.Paused.Should().BeTrue();
            await service.ResumePendingConversationAsync(target, queue.Revision, static () => true, Token);
            (await waiting.Completion.WaitAsync(Token)).RequireReceipt().Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            f.Adapter.Calls.Should().Be(3);
        }
    }

    [Theory]
    [InlineData("expiry")]
    [InlineData("submit")]
    [InlineData("duplicate")]
    public async Task AQueuedTimeoutRetryReviewBecomesStaleOrUnconfirmedWithoutASecondSend(string fault)
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = true;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var (timedOut, held) = await TimeOutWithHeldMessagesAsync(f, service, target, 1);
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token);
        if (fault is "expiry") { await ExpireHeldAsync(f, held[0]); }
        if (fault is "submit") { held.Add(await service.SubmitQueuedAsync(target, "new waiting message", static () => true, Token)); }
        if (fault is "duplicate") { f.NativeRetryAlreadyCommitted = true; }

        if (fault is "duplicate")
        {
            await service.Invoking(value => value.ConfirmNativeRetryAsync(review, Token))
                .Should().ThrowAsync<ConversationSubmissionUnconfirmedException>();
            f.NativeLinks.Should().ContainSingle();
        }
        else
        {
            await service.Invoking(value => value.ConfirmNativeRetryAsync(review, Token)).Should().ThrowAsync<InvalidOperationException>();
            f.NativeLinks.Should().BeEmpty();
        }
        f.Adapter.Calls.Should().Be(1);
        f.PendingRecords[timedOut.Message.Request.RequestId].Message.Should().Be(timedOut.Message);
        var queue = await service.ReadPendingConversationAsync(target, static () => true, Token);
        queue.Paused.Should().BeTrue();
        queue.Turns.Select(item => item.Submission.Message.Request).Should().Equal(
            held.Where(item => !item.Completion.IsCompleted).Select(item => item.Receipt.Message.Request));
    }

    [Theory]
    [InlineData("unsupported")]
    [InlineData("effect")]
    [InlineData("edit")]
    [InlineData("command")]
    [InlineData("restart")]
    public async Task ATimeoutWithWaitingMessagesIsNotRetriedAheadWithoutEveryRequiredProof(string boundary)
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = boundary is not "unsupported";
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var (timedOut, held) = await TimeOutWithHeldMessagesAsync(f, service, target, 1);
        using var root = f.Root();
        if (boundary is "effect")
        {
            var id = timedOut.Message.Request.RequestId;
            f.NativeSettlements[id] = f.NativeSettlements[id] with { Effects = ConversationAttemptEffects.ConsequentialDispatchObserved };
        }
        if (boundary is "command")
        {
            f.NativeCommandEntries = [new(f.Request, f.Session.Generation, 1, timedOut.Message.Sequence, f.Time.Now, f.Time.Now,
                "version", KoraEntryRetention.Content, KoraEntryOutcome.Information, "Version", "later command")];
        }
        await using var restarted = boundary is "restart" ? f.ConversationService(host, execution: host) : null;
        var reviewer = restarted ?? service;

        await reviewer.Invoking(value => value.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token,
                boundary is "edit" ? "edited prompt" : null))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Adapter.Calls.Should().Be(1);
        f.NativeLinks.Should().BeEmpty();
        held[0].Completion.IsCompleted.Should().BeFalse();
        (await service.ReadPendingConversationAsync(target, static () => true, Token)).Paused.Should().BeTrue();
    }

    [Fact]
    public async Task ATimeoutWithNothingWaitingTakesTheOrdinaryReviewedRetry()
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = true;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var (timedOut, _) = await TimeOutWithHeldMessagesAsync(f, service, target, 0);
        using var root = f.Root();

        var review = await service.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token);
        review.PreservesLaterMessages.Should().BeFalse("nothing is held behind the timeout");
        review.WaitingMessages.Should().Be(0);
        var retried = await service.ConfirmNativeRetryAsync(review, Token);

        retried.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.Adapter.Calls.Should().Be(2);
        f.NativeLinks.Should().ContainSingle().Which.PreservesTail.Should().BeFalse();
    }

    [Theory]
    [InlineData("changed-reference", "*conversation path changed*")]
    [InlineData("missing-waiting", "*waiting messages changed during review*")]
    [InlineData("not-denied", "*already started or finished*")]
    [InlineData("other-reason", "*already started or finished*")]
    [InlineData("was-sent", "*already started or finished*")]
    [InlineData("later-revision", "*already started or finished*")]
    [InlineData("task-not-denied", "*already started or finished*")]
    [InlineData("task-later-revision", "*already started or finished*")]
    [InlineData("task-missing", "*already started or finished*")]
    [InlineData("task-other-request", "*already started or finished*")]
    public async Task ATimeoutIsNotRetriedAheadUnlessEveryLaterMessageIsStillHeldOrProvablyExpiredUnsent(string change, string refusal)
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = true;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var (timedOut, held) = await TimeOutWithHeldMessagesAsync(f, service, target, 1);
        if (change is "changed-reference")
        {
            f.NativePathProjection = path => path with
            {
                Head = path.Head with { MessageRevision = path.Head.MessageRevision + 1 },
                Messages = path.Messages.SetItem(path.Messages.Length - 1, path.Messages[^1] with { Revision = path.Messages[^1].Revision + 1 }),
            };
        }
        if (change is "missing-waiting")
        {
            f.NativePathProjection = path => path with
            {
                Head = path.Head with { Ceiling = path.Head.Ceiling - 1, MessageRevision = path.Head.MessageRevision - path.Messages[^1].Revision },
                Messages = path.Messages.RemoveAt(path.Messages.Length - 1),
            };
        }
        if (change is not ("changed-reference" or "missing-waiting"))
        {
            var expired = await ExpireHeldAsync(f, held[0]);
            var message = expired.Message;
            var request = expired.Task.Request;
            f.PendingRecords[message.Request.RequestId] = change switch
            {
                "not-denied" => expired with { Message = message with { Outcome = ModelTurnOutcome.Cancelled } },
                "other-reason" => expired with { Message = message with { Reason = ModelTurnReason.DeadlineExceeded } },
                "was-sent" => expired with { Message = message with { Execution = timedOut.Message.Execution } },
                "later-revision" => expired with { Message = message with { Revision = 3 } },
                "task-not-denied" => expired with { Task = new(request, new(2), HostTaskState.Cancelled) },
                "task-later-revision" => expired with { Task = new(request, new(3), HostTaskState.Denied) },
                "task-missing" => expired with
                { Task = new(new(request.RequestId, request.SessionId, new(Guid.NewGuid()), request.Origin), new(2), HostTaskState.Denied) },
                _ => expired with
                { Task = new(new(new(Guid.NewGuid()), request.SessionId, request.TaskId, request.Origin), new(2), HostTaskState.Denied) },
            };
        }
        using var root = f.Root();

        await service.Invoking(value => value.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage(refusal);
        f.Adapter.Calls.Should().Be(1);
        f.NativeLinks.Should().BeEmpty();
        f.PendingRecords[timedOut.Message.Request.RequestId].Message.Should().Be(timedOut.Message);
    }

    [Fact]
    public async Task ATimeoutIsNotRetriedAheadWhileAWaitingMessageIsStillBeingAdded()
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = true;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var (timedOut, held) = await TimeOutWithHeldMessagesAsync(f, service, target, 1);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.BeforeRead = async () =>
        {
            f.BeforeRead = null;
            entered.TrySetResult();
            await release.Task;
        };
        var adding = service.SubmitQueuedAsync(target, "message still being added", static () => true, Token);
        await entered.Task.WaitAsync(Token);
        using var root = f.Root();

        try
        {
            await service.Invoking(value => value.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>().WithMessage("MissingCompleteJoin: a waiting message is still being added*");
        }
        finally { release.TrySetResult(); }

        var added = await adding;
        added.Completion.IsCompleted.Should().BeFalse("the new message joins the held messages");
        held[0].Completion.IsCompleted.Should().BeFalse();
        f.Adapter.Calls.Should().Be(1);
        f.NativeLinks.Should().BeEmpty();
    }

    [Fact]
    public async Task AHoldPlacedAfterTheFinalRetryChecksStopsTheRetryAheadBeforeItIsSent()
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = true;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var (timedOut, held) = await TimeOutWithHeldMessagesAsync(f, service, target, 1);
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token);
        var control = (await service.ReadPendingConversationAsync(target, static () => true, Token)).DispatchControl!;
        Task? hold = null;
        f.AfterProfileRead = () =>
        {
            f.AfterProfileRead = null;
            hold = service.SetManualDispatchHoldAsync(control, ConversationDispatchHoldReason.OriginalUser, static () => true, Token);
        };

        await service.Invoking(value => value.ConfirmNativeRetryAsync(review, Token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*waiting messages changed after retry review*");

        await hold!;
        f.Adapter.Calls.Should().Be(1);
        f.NativeLinks.Should().BeEmpty();
        held[0].Completion.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task ATimeoutIsNotRetriedAheadWhileAnotherChatChangeIsSaving()
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = true;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var (timedOut, held) = await TimeOutWithHeldMessagesAsync(f, service, target, 1);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.BeforeRead = async () =>
        {
            f.BeforeRead = null;
            entered.TrySetResult();
            await release.Task;
        };
        using var root = f.Root();
        var saving = service.SaveUnsentAsync(f.Session, "unsent text", static () => true, Token);
        await (await Task.WhenAny(entered.Task, saving).WaitAsync(Token));
        saving.IsCompleted.Should().BeFalse();

        try
        {
            await service.Invoking(value => value.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>().WithMessage("*still owns running or reviewed work*");
        }
        finally { release.TrySetResult(); }

        await saving;
        f.Adapter.Calls.Should().Be(1);
        f.NativeLinks.Should().BeEmpty();
        held[0].Completion.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task ARetryAheadReviewedBeforeResumeIsRefusedOnceTheWaitingMessagesStartSending()
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = true;
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var (timedOut, held) = await TimeOutWithHeldMessagesAsync(f, service, target, 1);
        using var root = f.Root();
        var review = await service.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Adapter.Pending = provider.Task;
        f.Adapter.OnRun = () => running.TrySetResult();
        var queue = await service.ReadPendingConversationAsync(target, static () => true, Token);
        await service.ResumePendingConversationAsync(target, queue.Revision, static () => true, Token);
        await (await Task.WhenAny(running.Task, held[0].Completion).WaitAsync(TimeSpan.FromSeconds(30), Token));
        held[0].Completion.IsCompleted.Should().BeFalse();

        try
        {
            await service.Invoking(value => value.ConfirmNativeRetryAsync(review, Token))
                .Should().ThrowAsync<InvalidOperationException>().WithMessage("This exact retry review changed, expired or was already*");
        }
        finally
        {
            f.Adapter.OnRun = null;
            f.Adapter.Pending = null;
            provider.SetResult(new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("held answer", null)));
        }

        await held[0].Completion.WaitAsync(Token);
        f.NativeLinks.Should().BeEmpty();
    }

    [Fact]
    public async Task ATimeoutIsNotRetriedAheadWhileAnExplicitToolCallIsRunning()
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = true;
        var host = f.ConfiguredProfiles();
        using var source = new McpSource();
        var pending = new TaskCompletionSource<ImmutableArray<byte>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var broker = new McpBroker(source.Account) { PendingCall = pending, EnteredCall = entered };
        var approvals = new McpApprovals(f);
        await using var service = McpService(f, host, source, broker, approvals, await source.Policy());
        var target = new SessionWorkspaceEntry(f.Session, null);
        var (timedOut, held) = await TimeOutWithHeldMessagesAsync(f, service, target, 1);
        f.ReadExplicitTaskBesidePending = true;
        var tool = service.InvokeMcpAsync(target, source.ServerId, source.Account,
            approvals.Present, McpSelect, ExplicitMcpInput, static () => true, Token);
        await (await Task.WhenAny(entered.Task, tool).WaitAsync(TimeSpan.FromSeconds(30), Token));
        tool.IsCompleted.Should().BeFalse();
        using var root = f.Root();

        try
        {
            await service.Invoking(value => value.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>().WithMessage("*still owns running or reviewed work*");
        }
        finally { pending.TrySetException(new OperationCanceledException("synthetic transport-owned cancellation")); }

        (await tool.WaitAsync(TimeSpan.FromSeconds(30), Token)).Outcome.Should().Be(Kora.Application.Mcp.McpExplicitOutcome.Failed);
        f.Adapter.Calls.Should().Be(1);
        f.NativeLinks.Should().BeEmpty();
        held[0].Completion.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task ATimeoutFollowedByACommandReplyIsNotRetriedAheadWhenInstructionsApply()
    {
        using var f = NativeRetryFixture();
        f.QueuedTimeoutRetrySupported = true;
        var host = f.ConfiguredProfiles();
        var (sources, catalogue, _) = InstructionBroker(f, new InstructionSource());
        var workspace = new SessionWorkspaceService(f, new(f), f,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SessionWorkspaceService>.Instance);
        using var scopes = new SessionInstructionScopeBroker(sources, workspace,
            new Kora.Application.UnitTests.Configuration.ProviderProfileConfigurationFixture.ProfileAudit(), f.Time);
        await using var service = f.ConversationService(host, execution: host, instructionScopes: scopes);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var (timedOut, held) = await TimeOutWithHeldMessagesAsync(f, service, target, 1);
        await scopes.ConfirmAsync(await scopes.ReviewAsync(target, catalogue.Artifacts.Single(),
            static () => true, static () => true, Token), static () => true, Token);
        f.NativeCommandEntries = [new(f.Request, f.Session.Generation, 1, timedOut.Message.Sequence, f.Time.Now, f.Time.Now,
            "version", KoraEntryRetention.Content, KoraEntryOutcome.Information, "Version", "later command")];
        using var root = f.Root();

        await service.Invoking(value => value.ReviewNativeRetryAsync(target, timedOut.Message, static () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*command reply follows this message*");
        f.Adapter.Calls.Should().Be(1);
        f.NativeLinks.Should().BeEmpty();
        held[0].Completion.IsCompleted.Should().BeFalse();
    }

    private sealed partial class Fixture
    {
        internal bool QueuedTimeoutRetrySupported { get; set; }
        public bool SupportsQueuedTimeoutRetry => QueuedTimeoutRetrySupported;

        public async ValueTask<ConversationRetryRetention> RetainQueuedTimeoutRetryAsync(HostRequest request,
            SessionWorkspaceEntry target, ConversationPathHead expected, ConversationMessageReference source,
            ImmutableArray<ConversationMessageReference> preservedTail, Func<bool> admitted, CancellationToken token)
        {
            if (PendingRecords.TryGetValue(request.RequestId, out var existing)) { return new(existing, false); }
            var path = await ReadConversationPathAsync(target.Authority.SessionId, token);
            var index = path.Active.IndexOf(source);
            if (path.Head != expected || index < 0 || !admitted() || preservedTail.IsDefaultOrEmpty
                || !path.Active.Skip(index + 1).SequenceEqual(preservedTail))
            { throw new InvalidOperationException("The fake store's exact active path or preserved tail changed before retention."); }
            var original = PendingRecords[source.Request.RequestId].Message;
            var receipt = await RetainConversationMessageAsync(request, target.Authority.Generation,
                target.Metadata?.Revision.Value ?? 0, original.Body, admitted, token);
            NativeLinks.Add(new(request, target.Authority.Generation, receipt.Message.Sequence, source,
                index == 0 ? null : path.Active[index - 1], path.Head) { PreservedTail = ConversationRetryTail.Capture(preservedTail) });
            return new(receipt, !NativeRetryAlreadyCommitted);
        }
    }
}
