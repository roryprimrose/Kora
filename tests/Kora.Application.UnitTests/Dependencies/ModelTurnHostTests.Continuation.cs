using System.Collections.Immutable;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    private const string ContinuationChanged = "The independent request or earlier work changed before submission.";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IndependentRequestResumesAnUnconfirmedLaneOnlyThroughItsExactCurrentContinuation(bool heldDuringRetain)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        await using var service = f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        f.Adapter.Reply = new(ModelTurnOutcome.Unknown, ModelProviderSelection.OllamaCandidate);
        var earlier = await service.SubmitQueuedAsync(target, "earlier  prompt", static () => true, Token);
        var unconfirmed = (await earlier.Completion).RequireReceipt().Message;
        unconfirmed.Outcome.Should().Be(ModelTurnOutcome.Unknown);
        var paused = await service.ReadPendingConversationAsync(target, static () => true, Token);
        paused.Paused.Should().BeTrue();
        f.InspectContinuation = control => Task.FromResult<ConversationContinuation?>(new(control,
            ImmutableDictionary<HostRequest, string>.Empty.Add(unconfirmed.Request, ConversationContinuation.PromptKey(unconfirmed.Body))));
        var continuation = await service.InspectContinuationAsync(target, static () => true, Token);
        continuation.Should().NotBeNull();

        // The same words, differently spaced or cased, are not an independent request; voice cannot use the visual review.
        await service.Invoking(value => value.SubmitQueuedAsync(target, " EARLIER prompt\r\n", static () => true, Token,
            continuation: continuation)).Should().ThrowAsync<InvalidOperationException>().WithMessage(ContinuationChanged);
        await service.Invoking(value => value.SubmitQueuedAsync(target, "spoken request", static () => true, Token,
                origin: RequestOrigin.ActivatedVoice, continuation: continuation))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage(ContinuationChanged);
        var refused = await service.ReadPendingConversationAsync(target, static () => true, Token);
        refused.Revision.Should().Be(paused.Revision);
        refused.Paused.Should().BeTrue();
        f.IndependentRetains.Should().BeEmpty();
        f.Adapter.Calls.Should().Be(1);

        f.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate, new("answer", null));
        if (heldDuringRetain)
        {
            f.BeforeIndependentRetain = async () =>
            {
                Task<ConversationPendingSnapshot> hold;
                using (ExecutionContext.SuppressFlow())
                {
                    hold = Task.Run(async () => await service.SetManualDispatchHoldAsync(
                        (await service.ReadPendingConversationAsync(target, static () => true, Token)).DispatchControl!,
                        ConversationDispatchHoldReason.OriginalUser, static () => true, Token));
                }
                await hold;
            };
        }
        var independent = await service.SubmitQueuedAsync(target, "a different request", static () => true, Token,
            continuation: continuation);
        f.IndependentRetains.Should().ContainSingle().Which.Should().Be(continuation);
        if (heldDuringRetain)
        {
            // A deliberate decision made while the request was being saved is not overridden by the earlier observation.
            independent.Position.Should().Be(1);
            var held = await service.ReadPendingConversationAsync(target, static () => true, Token);
            held.Paused.Should().BeTrue();
            held.ManualHoldReason.Should().Be(ConversationDispatchHoldReason.OriginalUser);
            independent.Completion.IsCompleted.Should().BeFalse();
            f.Adapter.Calls.Should().Be(1);
            return;
        }
        (await independent.Completion).RequireReceipt().Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.Adapter.Calls.Should().Be(2);
        (await service.ReadPendingConversationAsync(target, static () => true, Token)).Paused.Should().BeFalse();

        // The consumed observation cannot be replayed for another request.
        await service.Invoking(value => value.SubmitQueuedAsync(target, "a third request", static () => true, Token,
            continuation: continuation)).Should().ThrowAsync<InvalidOperationException>().WithMessage(ContinuationChanged);
        f.IndependentRetains.Should().ContainSingle();
        f.Adapter.Calls.Should().Be(2);
    }

    [Theory]
    [InlineData("current")]
    [InlineData("missing")]
    [InlineData("admitted")]
    [InlineData("private")]
    [InlineData("control")]
    [InlineData("closed")]
    [InlineData("lifecycle")]
    [InlineData("delete")]
    [InlineData("running")]
    [InlineData("entry")]
    [InlineData("manual")]
    [InlineData("unconfirmed")]
    [InlineData("failed")]
    [InlineData("target")]
    [InlineData("revision")]
    [InlineData("stale")]
    [InlineData("provider")]
    [InlineData("turns")]
    [InlineData("generation")]
    public async Task ContinuationInspectionOffersOnlyAnIdleCurrentPrivateLane(string change)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var host = ConfigureCancellation(f);
        var admission = new TestAdmission(ModelTurnOutcome.Succeeded);
        await using var service = change is "provider"
            ? f.ConversationService(admission)
            : f.ConversationService(host, execution: host);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var provider = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? running = null;
        Task<bool>? deleteHold = null;
        ApplicationLifecycleReview? review = null;
        var admitted = true;
        var inspections = 0;
        if (change is "running")
        {
            f.Adapter.Pending = provider.Task;
            f.Adapter.OnRun = () => started.TrySetResult();
        }
        if (change is "unconfirmed" or "failed")
        {
            f.Adapter.Reply = new(change is "unconfirmed" ? ModelTurnOutcome.Unknown : ModelTurnOutcome.Unavailable,
                ModelProviderSelection.OllamaCandidate);
            var earlier = await service.SubmitQueuedAsync(target, "earlier", static () => true, Token);
            await earlier.Completion;
        }
        if (change is "entry" or "manual" or "turns" or "generation")
        {
            await service.SetManualDispatchHoldAsync((await service.ReadPendingConversationAsync(target, static () => true, Token))
                .DispatchControl!, ConversationDispatchHoldReason.OriginalUser, static () => true, Token);
        }
        if (change is "turns" or "generation")
        { await service.SubmitQueuedAsync(target, "held original", static () => true, Token); }
        var original = f.Session;
        if (change is "generation")
        {
            f.Session = original with { Generation = new(2) };
            target = new(f.Session, null);
        }
        f.InspectContinuation = async control =>
        {
            inspections++;
            switch (change)
            {
                case "admitted": admitted = false; break;
                case "private": f.InspectOverride = false; break;
                case "control": f.InspectOverride = true; f.CanControl = false; break;
                case "closed": await service.DisposeAsync(); break;
                case "lifecycle":
                    review = await service.ReviewApplicationLifecycleAsync(ApplicationLifecycleOperation.Restart,
                        RequestOrigin.LocalUi, static () => true, Token);
                    break;
                case "delete": deleteHold = service.WithIdleRetentionAsync(control.Target.Authority.SessionId, () => release.Task, Token); break;
                case "entry": await service.SubmitQueuedAsync(control.Target, "arrived during inspection", static () => true, Token); break;
                case "running":
                    running = service.SubmitAsync(control.Target, "direct original", static () => true, Token);
                    await started.Task;
                    break;
                case "revision": f.ControlRevision++; break;
                case "provider": admission.IsQuiescent = false; break;
            }
            var observed = new ConversationContinuation(control, ImmutableDictionary<HostRequest, string>.Empty);
            return change switch
            {
                "missing" => null,
                "target" => observed with { Control = control with { Target = control.Target with
                    { Metadata = new(control.Target.Authority.SessionId, new(1), new("Another conversation")) } } },
                "stale" => observed with { Control = control with { LaneRevision = control.LaneRevision + 1 } },
                _ => observed,
            };
        };
        try
        {
            var result = await service.InspectContinuationAsync(target, () => admitted, Token);

            if (change is "current") { result!.Control.Target.Should().Be(target); }
            else { result.Should().BeNull(); }
            inspections.Should().Be(change is "turns" or "generation" ? 0 : 1);
            f.IndependentRetains.Should().BeEmpty();
            f.Adapter.Calls.Should().Be(change is "running" or "unconfirmed" or "failed" ? 1 : 0);
            admission.Calls.Should().Be(0);
        }
        finally
        {
            review?.Dispose();
            release.TrySetResult(true);
            if (deleteHold is not null) { await deleteHold; }
            f.Session = original;
            f.InspectOverride = null;
            f.CanControl = true;
            provider.TrySetResult(LateAnswer());
            if (running is not null) { await running; }
        }
    }

    private sealed partial class Fixture : IConversationContinuationStore
    {
        internal Func<ConversationDispatchControl, Task<ConversationContinuation?>>? InspectContinuation { get; set; }
        internal Func<Task>? BeforeIndependentRetain { get; set; }
        internal List<ConversationContinuation> IndependentRetains { get; } = [];

        public async ValueTask<ConversationContinuation?> InspectContinuationAsync(ConversationDispatchControl control,
            CancellationToken token) => InspectContinuation is { } inspect ? await inspect(control) : null;

        public async ValueTask<ConversationSubmissionReceipt> RetainIndependentMessageAsync(HostRequest request,
            ConversationContinuation observed, string body, bool ordinaryText, Func<bool> admitted, CancellationToken token)
        {
            IndependentRetains.Add(observed);
            if (BeforeIndependentRetain is { } before) { await before(); }
            var retained = await RetainConversationMessageAsync(request, observed.Control.Target.Authority.Generation,
                observed.Control.Target.Metadata?.Revision.Value ?? 0, body, admitted, token);
            var receipt = retained with { Message = retained.Message with { OrdinaryText = ordinaryText } };
            RememberPendingRecord(receipt);
            return receipt;
        }
    }
}
