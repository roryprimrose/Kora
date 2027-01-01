using Kora.Application.Dependencies;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    public event Func<ConversationAnswerPresentation, CancellationToken, ValueTask>? ProvisionalAnswerChanged;

    private async Task<ConversationSubmissionReceipt> ExecuteRetainedAsync(SessionWorkspaceEntry target,
        ConversationSubmissionReceipt retained, ModelTurnAdmission admission, ModelContextEnvelope context,
        Func<bool> live, Func<CancellationToken, Task>? validateSource, CancellationToken token,
        Func<ModelTurnResult, ModelTurnResult>? resolveResponse = null, Action<ModelTurnProvenance>? onAdmitted = null,
        Action? terminalCommitted = null, bool joinCancelledResources = false,
        LocalUnavailableContinuation? localHandoff = null, bool ordinaryActiveDeadline = false,
        ConversationAttemptResources? attemptResources = null, TaskResponseOutputReview? output = null)
    {
        var executor = execution
            ?? throw new InvalidOperationException("The admitted model host execution port is not composed.");
        var turn = admission.Turn!;
        var request = retained.Message.Request;
        // Host waits pause, and ordinary check-ins remove, the original context expiry of this exact turn.
        bool Current() => live() && turn.ContextCurrent(time);
        if (admission.Result.Outcome != ModelTurnOutcome.Succeeded || admission.Result.Response is not null
            || admission.Result.Provenance != turn.Provenance || turn.Provenance.Request != request
            || !ReferenceEquals(turn.Context, context) || turn.SessionGeneration != target.Authority.Generation
            || turn.TaskRevision != retained.Task.Revision || turn.ConversationTarget is not null)
        { throw new InvalidDataException("Turn admission does not bind this exact original retained request."); }
        if (validateSource is not null) { await validateSource(token).ConfigureAwait(false); }
        if (!Current() || !ProviderAdmitsSession(request.SessionId)
            || await store.ReadMetadataAsync(request.SessionId, token).ConfigureAwait(false) != target)
        { throw new InvalidOperationException("The original source or exact session changed before model execution."); }
        var runtime = executor as ModelTurnHost;
        await using var running = RegisterRunningConversation(target, turn, live, token);
        turn.PublishExecutionStep = running.PresentExecutionStep;
        turn.PublishResourceStatus = running.PresentResources;
        turn.PublishAnswer = async (update, publicationToken) =>
        {
            if (turn.Scheduled is not null) { return; }
            bool PresentCurrent() => Current()
                && running.CanContinue && turn.IsRunning
                && !running.Token.IsCancellationRequested;
            publicationToken.ThrowIfCancellationRequested();
            if (!PresentCurrent())
            { throw new InvalidOperationException("The exact conversation no longer admits provisional output."); }
            var handlers = ProvisionalAnswerChanged;
            if (handlers is null) { return; }
            var presentation = new ConversationAnswerPresentation(running.Target, update, PresentCurrent);
            foreach (var handler in handlers.GetInvocationList()
                .Cast<Func<ConversationAnswerPresentation, CancellationToken, ValueTask>>())
            {
                publicationToken.ThrowIfCancellationRequested();
                if (!PresentCurrent())
                { throw new InvalidOperationException("Provisional presentation was revoked."); }
                await handler(presentation, publicationToken).ConfigureAwait(false);
            }
        };
        var confirmed = false;
        OrdinaryTurnCheckIns? checkIns = null;
        SlowOnDeviceAnswerWatch? slowOnDevice = null;
        async Task<ConversationSubmissionReceipt> CompleteBeforeDispatchAsync(ModelTurnReason reason)
        {
            running.BeginCompletion();
            var cancelled = running.CancellationAccepted || reason == ModelTurnReason.CallerCancelled;
            var unavailable = await conversations.CompleteConversationSubmissionAsync(request,
                cancelled ? ModelTurnOutcome.Cancelled : ModelTurnOutcome.Unavailable,
                cancelled ? ModelTurnReason.CallerCancelled : reason, live, token).ConfigureAwait(false);
            terminalCommitted?.Invoke();
            await RequireSubmissionReadbackAsync(unavailable, target, request, retained.Message.Body,
                live, validateSource, token).ConfigureAwait(false);
            confirmed = true;
            running.Complete(unavailable.Message.Outcome!.Value, unavailable.Task.State);
            return unavailable;
        }

        try
        {
            if (runtime is not null)
            {
                RunningConversationChanged?.Invoke(running.Status);
                ModelTurnReason resourceReason;
                try
                {
                    resourceReason = await runtime.ReserveConversationResourcesAsync(turn,
                        () => Current() && running.CanContinue, running.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (running.Token.IsCancellationRequested)
                { resourceReason = ModelTurnReason.CallerCancelled; }
                if (resourceReason != ModelTurnReason.None)
                {
                    return await CompleteBeforeDispatchAsync(resourceReason).ConfigureAwait(false);
                }
                if (validateSource is not null) { await validateSource(token).ConfigureAwait(false); }
            }
            ConversationSubmissionReceipt dispatched;
            var dispatchControl = await running.EnterDispatchControlAsync().ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                if (running.CancellationAccepted)
                { return await CompleteBeforeDispatchAsync(ModelTurnReason.CallerCancelled).ConfigureAwait(false); }
                if (!Current()) { throw new InvalidOperationException("Original source admission changed before host capture."); }
                onAdmitted?.Invoke(turn.Provenance);
                token.ThrowIfCancellationRequested();
                if (!Current()) { throw new InvalidOperationException("Original source admission changed during host capture."); }
                if (turn.Scheduled is { } scheduled) { scheduled.DispatchAttempted = true; }
                dispatched = await conversations.BeginConversationExecutionAsync(request, turn.Provenance,
                    target.Metadata?.Revision.Value ?? 0,
                    () => Current() && running.CanContinue && (runtime is null || runtime.ConversationResourcesCurrent(turn)), token).ConfigureAwait(false);
                dispatched.Message.Validate();
                if (dispatched.Message.Request != request
                    || !string.Equals(dispatched.Message.Body, retained.Message.Body, StringComparison.Ordinal)
                    || dispatched.Message.Generation != target.Authority.Generation || dispatched.Message.Sequence != retained.Message.Sequence
                    || dispatched.Message.Execution != turn.Provenance || dispatched.Message.Revision != 2
                    || dispatched.Task.Request != request || dispatched.Task.State != HostTaskState.DispatchRecorded
                    || dispatched.Task.Revision.Value != 2 || !live())
                { throw new IOException("Execution intent readback is unconfirmed; inspect without repeating the turn."); }
                turn.TaskRevision = dispatched.Task.Revision;
                turn.ConversationTarget = target;
                if (metadataInvocations.TryGetValue(turn, out var metadataInvocation))
                { await metadataInvocation.AdmitCallerCommitAsync(dispatched, token).ConfigureAwait(false); }
                if (ordinaryActiveDeadline && runtime is not null && !turn.RequiresFixedTurnForQuestions)
                { checkIns = StartCheckIns(runtime, turn, running); }
                if (turn.Provenance.Selection.Provider == ModelProviderIdentity.Ollama)
                { slowOnDevice = new(turn.Lifetime, time, running.PresentSlowOnDevice); }
                var dispatchReadback = await conversations.ReadConversationMessageAsync(request.SessionId, request.RequestId, token).ConfigureAwait(false);
                if (dispatchReadback != dispatched.Message || !Current())
                { throw new IOException("The original dispatch source readback is unconfirmed; no model turn was repeated."); }
                running.Dispatched(dispatched.Task.Revision);
            }
            finally { dispatchControl.SetResult(); }
            RunningConversationChanged?.Invoke(running.Status);
            var result = await executor.RunAsync(turn, () => running.CanContinue, running.Token, validateSource).ConfigureAwait(false);
            // An unanswered check-in retires with the turn; it is never replayed.
            checkIns?.Dispose();
            slowOnDevice?.Dispose();
            if (!ReferenceEquals(turn.TerminalResult, result) || result.Provenance != turn.Provenance
                || !Enum.IsDefined(result.Outcome) || !Enum.IsDefined(result.Reason)
                || result.Outcome != ModelTurnOutcome.Succeeded && result.Response is not null)
            { throw new InvalidDataException("Only the owning admitted host's exact terminal result may complete this request."); }
            // This gate chooses one winner before any terminal transaction. A commit in progress cannot be rolled back by Cancel.
            if (running.BeginCompletion())
            {
                result = new(ModelTurnOutcome.Cancelled, ModelTurnReason.CallerCancelled, turn.Provenance);
            }
            // Logical timeout/cancellation is not physical completion. Caller shutdown retains its existing Unknown/recovery path.
            var joinResources = !token.IsCancellationRequested || joinCancelledResources;
            if (joinResources)
            {
                if (runtime is not null) { await runtime.JoinConversationResourcesAsync(turn, CancellationToken.None).ConfigureAwait(false); }
                else { await executor.WaitForQuiescenceAsync(CancellationToken.None).ConfigureAwait(false); }
            }
            else
            {
                // The host still owns the unjoined provider; caller retirement cannot issue settlement proof.
                attemptResources?.RetireWithoutSettlement();
            }
            await running.JoinCancellationAsync().ConfigureAwait(false);
            if (attemptResources is not null) { await attemptResources.JoinAsync().ConfigureAwait(false); }
            if (joinResources) { running.MarkResourcesJoined(); }
            if (resolveResponse is not null && result.Outcome == ModelTurnOutcome.Succeeded)
            {
                result = resolveResponse(result);
                if (result is null || result.Provenance != turn.Provenance
                    || !Enum.IsDefined(result.Reason)
                    || result.Outcome is not (ModelTurnOutcome.Succeeded or ModelTurnOutcome.Unknown)
                    || result.Outcome != ModelTurnOutcome.Succeeded && result.Response is not null)
                { throw new InvalidDataException("A host source response projection cannot change turn authority or promote a failure."); }
            }
            result = result with
            {
                SubmittedContext = result.Outcome == ModelTurnOutcome.Succeeded ? turn.SubmittedContext : null,
                ResourceLineage = result.Outcome == ModelTurnOutcome.Succeeded ? turn.ResourceLineage : null,
            };
            ConversationResponse? answer = null;
            if (result.Outcome == ModelTurnOutcome.Succeeded)
            {
                try
                {
                    answer = ConversationResponse.FromResult(result, turn.Provenance, ModelTurnHost.AnswerLimit(turn.Context));
                    (dispatched.Message with
                    {
                        Revision = 3, Outcome = result.Outcome, Reason = result.Reason,
                        AssistantResponse = answer, Observations = result.Observations, SubmittedContext = result.SubmittedContext,
                        ResourceLineage = result.ResourceLineage,
                    }).Validate();
                }
                catch (Exception exception) when (exception is InvalidDataException or ConversationCredentialException)
                {
                    if (result.ProposedSessionTitle is not null)
                    {
                        var withoutTitle = result with { ProposedSessionTitle = null };
                        try
                        {
                            answer = ConversationResponse.FromResult(withoutTitle, turn.Provenance, ModelTurnHost.AnswerLimit(turn.Context));
                            (dispatched.Message with
                            {
                                Revision = 3, Outcome = withoutTitle.Outcome, Reason = withoutTitle.Reason,
                                AssistantResponse = answer, Observations = withoutTitle.Observations,
                                SubmittedContext = withoutTitle.SubmittedContext, ResourceLineage = withoutTitle.ResourceLineage,
                            }).Validate();
                            result = withoutTitle;
                        }
                        catch (Exception invalid) when (invalid is InvalidDataException or ConversationCredentialException)
                        {
                            answer = null;
                            result = new(ModelTurnOutcome.Unknown, ModelTurnReason.InvalidProviderResponse, turn.Provenance);
                        }
                    }
                    else
                    {
                        answer = null;
                        result = new(ModelTurnOutcome.Unknown, ModelTurnReason.InvalidProviderResponse, turn.Provenance);
                    }
                }
            }
            if (validateSource is not null) { await validateSource(token).ConfigureAwait(false); }
            token.ThrowIfCancellationRequested();
            bool RetainCurrent() => live() && (result.Outcome != ModelTurnOutcome.Succeeded
                || Current()
                    && (runtime is not null ? runtime.IsTurnQuiescent(turn) : turns.IsQuiescent));
            if (!RetainCurrent() || await store.ReadMetadataAsync(request.SessionId, token).ConfigureAwait(false) != target)
            { throw new InvalidOperationException("The original source or session changed before terminal retention."); }
            if (result.Outcome == ModelTurnOutcome.Succeeded && turn.ValidateAnswerCommit is { } validateAnswer)
            {
                var reason = await validateAnswer(token).ConfigureAwait(false);
                if (reason != ModelTurnReason.None)
                {
                    result = new(ModelTurnOutcome.DeniedEgress, reason, turn.Provenance);
                    answer = null;
                }
            }
            var handoff = result.Outcome == ModelTurnOutcome.Unavailable && localHandoff is not null
                ? await localHandoff(turn, context, RetainCurrent, token).ConfigureAwait(false) : null;
            var completed = handoff?.Source
                ?? (attemptResources is not null && conversations.SupportsConversationRetry
                    ? await conversations.CompleteSettledConversationExecutionAsync(request, result,
                        attemptResources.Proof(), RetainCurrent, token).ConfigureAwait(false)
                    : await conversations.CompleteConversationExecutionAsync(request, result, RetainCurrent, token).ConfigureAwait(false));
            if (completed.Message.Outcome != result.Outcome || completed.Message.Reason != result.Reason
                || completed.Message.AssistantResponse != answer || completed.Message.Observations != result.Observations
                || completed.Message.SubmittedContext != result.SubmittedContext
                || completed.Message.ResourceLineage != result.ResourceLineage
                || completed.Message.Execution != turn.Provenance
                || completed.Message.Generation != target.Authority.Generation || completed.Message.Sequence != retained.Message.Sequence
                || completed.Message.Revision != 3 || completed.Task.Revision.Value != 3)
            { throw new IOException("Assistant completion is unconfirmed; inspect the exact original request without retry."); }
            terminalCommitted?.Invoke();
            // Metadata admits its exact terminal while that commit is still the authority head, then only its own proven
            // reply-delivery record; the final strict readback still follows every wait.
            var completedMetadata = metadataInvocations.TryGetValue(turn, out var metadata) ? metadata : null;
            if (completedMetadata is not null) { await completedMetadata.AdmitCallerCommitAsync(completed, token).ConfigureAwait(false); }
            (ISessionAttentionStore Writer, bool Written)? recorded = null;
            if (completed.Message.HasAssistantResponse && store is ISessionAttentionStore delivery)
            {
                if (turn.RecordedNotice is { } notice
                    && completed.Message.AssistantResponse!.Body.Contains(notice, StringComparison.OrdinalIgnoreCase))
                {
                    if (output is not null) { output.RepeatsNotice = true; }
                }
                else if (output is { Configured: not Kora.Core.Voice.ResponseOutputMode.VisualOnly })
                {
                    recorded = (delivery, await RecordReplyDeliveryAsync(delivery, completed.Message, ReplyDelivery.Uncertain, output)
                        .ConfigureAwait(false));
                }
                else if (output is null && request.Origin == RequestOrigin.ActivatedVoice && voiceReplyExpected?.Invoke() == true)
                {
                    // The ordinary routed conversation shows a result, but has no automatic answer speaker.
                    recorded = (delivery, await RecordReplyDeliveryAsync(delivery, completed.Message, ReplyDelivery.Suppressed, null)
                        .ConfigureAwait(false));
                }
            }
            if (completedMetadata is not null && recorded is { } write)
            {
                await completedMetadata.AdmitDeliveryCommitAsync(write.Writer, completed.Message, write.Written, token)
                    .ConfigureAwait(false);
            }
            await RequireSubmissionReadbackAsync(completed, target, request, retained.Message.Body, live, validateSource, token).ConfigureAwait(false);
            confirmed = true;
            running.Complete(completed.Message.Outcome!.Value, completed.Task.State);
            return turn.VisibilityRequested ? completed with { VisibilityRequested = true } : completed;
        }
        finally
        {
            checkIns?.Dispose();
            slowOnDevice?.Dispose();
            turn.PublishExecutionStep = null;
            turn.PublishResourceStatus = null;
            turn.PublishAnswer = null;
            // An accepted cancellation owns its join even when audit, privacy, storage or readback subsequently fails.
            try
            {
                if (runtime is not null && turn.ResourceLease is not null
                    && (!turn.ResourceDispatched || !token.IsCancellationRequested || running.CancellationAccepted || joinCancelledResources))
                {
                    await running.WaitForPhysicalResourcesAsync(
                        () => runtime.JoinConversationResourcesAsync(turn, CancellationToken.None)).ConfigureAwait(false);
                }
                else if (runtime is null && running.CancellationAccepted)
                {
                    await running.WaitForPhysicalResourcesAsync(
                        () => executor.WaitForQuiescenceAsync(CancellationToken.None)).ConfigureAwait(false);
                }
            }
            finally { ReleaseRunningConversation(running, confirmed); }
        }
    }

    private async Task RequireSubmissionReadbackAsync(ConversationSubmissionReceipt receipt, SessionWorkspaceEntry target,
        HostRequest request, string body, Func<bool> live, Func<CancellationToken, Task>? validateSource, CancellationToken token)
    {
        receipt.Message.Validate();
        var observed = await store.ReadTaskAsync(request.SessionId, request.TaskId, token).ConfigureAwait(false);
        var message = await conversations.ReadConversationMessageAsync(request.SessionId, request.RequestId, token).ConfigureAwait(false);
        if (validateSource is not null) { await validateSource(token).ConfigureAwait(false); }
        var metadata = await store.ReadMetadataAsync(request.SessionId, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!string.Equals(receipt.Message.Body, body, StringComparison.Ordinal)
            || receipt.Message.Request != request || observed?.Task != receipt.Task
            || message != receipt.Message || !receipt.Task.IsTerminal || receipt.Task.State != receipt.Message.ExpectedTaskState
            || receipt.Task.Request != request || metadata != target || !live())
        { throw new IOException("Submission completion is unconfirmed; inspect exact retained content and task without retry."); }
    }
}