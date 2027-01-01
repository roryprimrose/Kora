using System.Collections.Immutable;
using System.Text;

using Kora.Application.Dependencies;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    public bool SupportsNativeRetry => conversations.SupportsConversationRetry;

    public async Task<ConversationPathSnapshot?> ReadActivePathAsync(SessionWorkspaceEntry target,
        Func<bool> admitted, CancellationToken token)
    {
        if (!SupportsNativeRetry) { return null; }
        var control = access.ControlRevision;
        if (!access.CanInspect || !admitted()) { throw new InvalidOperationException("Private history inspection is unavailable."); }
        var path = await conversations.ReadConversationPathAsync(target.Authority.SessionId, token).ConfigureAwait(false);
        if (!access.CanInspect || access.ControlRevision != control || !admitted())
        { throw new InvalidOperationException("The exact private conversation path changed."); }
        if (path.Head.Generation != target.Authority.Generation
            || await store.ReadMetadataAsync(target.Authority.SessionId, token).ConfigureAwait(false) != target)
        { throw new SubmissionTargetChangedException(); }
        _ = path.Active;
        return path;
    }

    public async Task<ConversationRetryReview> ReviewNativeRetryAsync(SessionWorkspaceEntry target,
        ConversationMessage source, Func<bool> admitted, CancellationToken token, string? editedBody = null)
    {
        RequireOriginalSource(HostActivity.RequireCurrent().Request.Origin);
        if (HostActivity.RequireCurrent().Request.Origin != RequestOrigin.LocalUi || !target.Authority.IsActive)
        { throw new InvalidOperationException("Retry requires your current native input in an Active session."); }
        var control = access.ControlRevision;
        bool Live() => access.CanInspect && access.CanControl && access.ControlRevision == control && admitted();
        var path = await ReadActivePathAsync(target, Live, token).ConfigureAwait(false)
            ?? throw new InvalidOperationException("UnsupportedProducer: native history retry is unavailable in this store.");
        if (!path.IsActive(source) || source.Outcome is null or ModelTurnOutcome.Unknown || source.Request.Origin == RequestOrigin.Scheduled)
        { throw new InvalidOperationException("Select a current, completed USER prompt. Running work must finish before retry."); }
        var sameModel = editedBody is null && source is { Execution: not null, IsConfirmedFailure: true };
        if (sameModel && source.RetryModel is null)
        { throw new InvalidOperationException("UnsupportedProducer: the exact original model was not recorded. Send a new message instead."); }
        if (sameModel && (source.Generation != target.Authority.Generation || source.Sequence != path.Head.Ceiling))
        { throw new InvalidOperationException("Only the latest failed prompt can be retried without changing later history."); }
        var body = editedBody ?? source.Body;
        ConversationText.Validate(body, submission: true);
        if (await conversations.ReadConversationMessageAsync(target.Authority.SessionId, source.Request.RequestId, token).ConfigureAwait(false) != source)
        { throw new InvalidOperationException("The exact original prompt changed."); }
        var task = await store.ReadTaskAsync(target.Authority.SessionId, source.Request.TaskId, token).ConfigureAwait(false);
        if (task?.Task.Request != source.Request || !task.Task.IsTerminal || task.Task.Revision.Value != source.Revision)
        { throw new InvalidOperationException("MissingCompleteJoin: the original task is still unconfirmed."); }
        if (source.Execution is null)
        {
            try { new ExpiredOrdinaryRequestSource(source, task.Task).Validate(); }
            catch (InvalidOperationException exception)
            { throw new InvalidOperationException("UnsupportedProducer: this older request has no supported never-dispatched expiry proof. Its original Details and Audit remain available.", exception); }
            _ = await workspace.ReadExpiredOrdinarySourceAsync(target, source, Live, token).ConfigureAwait(false);
        }
        else
        {
            var settlement = await conversations.ReadAttemptSettlementAsync(target.Authority.SessionId, source.Request.RequestId, token).ConfigureAwait(false);
            if (settlement is null)
            { throw new InvalidOperationException("MissingCompleteJoin: this older attempt has no complete provider and tool cleanup receipt. Details and Audit can show its recorded outcome, but cannot recover the missing proof."); }
            if (settlement.Effects != ConversationAttemptEffects.NoConsequentialDispatch)
            { throw new InvalidOperationException("MissingOwningEffectReceipts: an earlier action may have changed external state. Its outcome must remain uncertain; inspect its Details and Audit."); }
        }
        var waiting = editedBody is null && conversations.SupportsQueuedTimeoutRetry && IsNativeTimeout(source)
            ? CaptureTimeoutHeldMessages(target, source) : null;
        var queued = waiting is null ? null
            : await ReviewQueuedTimeoutTailAsync(target, path, source, waiting.Value, token).ConfigureAwait(false);
        foreach (var later in queued is null ? path.Active.Skip(path.Active.IndexOf(ConversationMessageReference.From(source)) + 1)
            : Enumerable.Empty<ConversationMessageReference>())
        {
            var message = await conversations.ReadConversationMessageAsync(target.Authority.SessionId, later.Request.RequestId, token).ConfigureAwait(false);
            var laterTask = await store.ReadTaskAsync(target.Authority.SessionId, later.Request.TaskId, token).ConfigureAwait(false);
            if (ConversationMessageReference.From(message) != later || laterTask?.Task.IsTerminal != true
                || message.Outcome == ModelTurnOutcome.Unknown)
            { throw new InvalidOperationException("MissingCompleteJoin: a later message is still running or unconfirmed. Finish it or use its separate Stop review."); }
            if (message.Execution is null)
            {
                try { new ExpiredOrdinaryRequestSource(message, laterTask.Task).Validate(); }
                catch (InvalidOperationException exception)
                { throw new InvalidOperationException("UnsupportedProducer: a later older message has no supported cleanup proof. Its Details and Audit remain available.", exception); }
            }
            else
            {
                var settlement = await conversations.ReadAttemptSettlementAsync(target.Authority.SessionId, later.Request.RequestId, token).ConfigureAwait(false);
                if (settlement is null)
                { throw new InvalidOperationException("MissingCompleteJoin: a later older message has no complete cleanup receipt. Details and Audit do not recover that missing proof."); }
                if (settlement.Effects != ConversationAttemptEffects.NoConsequentialDispatch)
                { throw new InvalidOperationException("MissingOwningEffectReceipts: a later action has no recorded external completion receipt. It cannot be hidden by retry."); }
            }
        }
        if (queued is null)
        {
            RequireNoHeldMessagesAfterTimeout(target, source);
            RequireIdleRetryLane(target);
        }
        else { RequireQueuedRetryLane(target); }
        var host = turns as ModelTurnHost ?? throw new InvalidOperationException("UnsupportedProducer: the current model owner cannot retry.");
        var provider = await host.ReviewCurrentRetryProviderAsync(target, Live, token, sameModel ? source : null).ConfigureAwait(false);
        var toolProfile = !sameModel && provider.Selection.Provider == ModelProviderIdentity.Copilot && copilotToolAdmission is not null
            ? await copilotToolAdmission.ResolveAsync(target.Authority, token).ConfigureAwait(false) : null;
        if (toolProfile is not null && toolProfile != provider.Profile)
        { throw new InvalidOperationException("The current Copilot tool profile changed during retry review."); }
        var hostedTools = !sameModel && (provider.Selection.Provider == ModelProviderIdentity.Claude || toolProfile is not null);
        var instruction = provider.Selection.Provider == ModelProviderIdentity.Ollama && sessionInstructionScopes is not null
            ? await sessionInstructionScopes.PrepareRequestAsync(target, body, RequestOrigin.LocalUi, token).ConfigureAwait(false) : null;
        var selections = await SelectActiveHistoryAsync(path, source.Sequence, provider.Selection.Provider,
            body, HostActivity.RequireCurrent().Request, instruction, hostedTools, token,
            sameModel ? ModelToolMode.None : ModelToolMode.InteractiveConversation, sameModel ? provider.Profile : null,
            isRetry: true).ConfigureAwait(false);
        var entries = await conversations.ReadKoraEntriesAsync(target.Authority.SessionId, token).ConfigureAwait(false);
        if (entries.Length != path.Head.KoraCeiling)
        { throw new InvalidOperationException("The command-reply timeline changed during retry review."); }
        var removedAnchors = path.Active.Skip(path.Active.IndexOf(ConversationMessageReference.From(source))).Select(item => item.Sequence).ToHashSet();
        var removedEntries = entries.Count(entry => removedAnchors.Contains(entry.AfterMessageSequence));
        if (queued is not null && entries.Any(entry => entry.AfterMessageSequence >= source.Sequence))
        {
            instruction?.Retire();
            throw new InvalidOperationException("UnsupportedProducer: a command reply follows this message, so it can't be sent again ahead of the waiting messages. Choose Resume after a problem to send them, or remove them first.");
        }
        var current = await ReadActivePathAsync(target, Live, token).ConfigureAwait(false);
        if (current?.Head != path.Head || !Live() || sameModel && removedEntries != 0
            || queued is not null && !QueuedTimeoutTailCurrent(target, source, queued))
        { instruction?.Retire(); throw new InvalidOperationException("The disclosed conversation path changed during review."); }
        return new(this, target, source, path, provider, selections.History, selections.Omitted, selections.Ineligible,
            time.GetUtcNow().AddSeconds(60), Live, instruction, hostedTools, removedEntries, editedBody, queued);
    }

    internal sealed record QueuedTimeoutTail(Guid AdmissionId, long LaneRevision,
        ImmutableArray<PendingConversation> Waiting, ImmutableArray<ConversationMessageReference> Tail);

    private static bool IsNativeTimeout(ConversationMessage message) =>
        message is { Outcome: ModelTurnOutcome.TimedOut, Reason: ModelTurnReason.DeadlineExceeded, Execution: not null }
        && message.Request.Origin == RequestOrigin.LocalUi;

    private (Guid AdmissionId, long LaneRevision, ImmutableArray<PendingConversation> Waiting)? CaptureTimeoutHeldMessages(
        SessionWorkspaceEntry target, ConversationMessage source)
    {
        lock (cancellationGate)
        {
            if (!conversationLanes.TryGetValue(target.Authority.SessionId, out var lane) || lane.Target != target
                || !lane.Paused || lane.TimeoutPause != source.Request)
            { return null; }
            if (lane.Entries.Any(item => item.Phase != ConversationPendingPhase.Pending || item.Retained is null || item.NativeRetry is not null))
            { throw new InvalidOperationException("MissingCompleteJoin: a waiting message is still being added. Wait until it shows as waiting, then review again."); }
            return (lane.AdmissionId, lane.Revision, [.. lane.Entries]);
        }
    }

    // The later active path must be the held messages, still waiting in their original order, and any of them that
    // expired without being sent. Expired messages stay in the chat as expired and are never sent.
    private async Task<QueuedTimeoutTail?> ReviewQueuedTimeoutTailAsync(SessionWorkspaceEntry target, ConversationPathSnapshot path,
        ConversationMessage source, (Guid AdmissionId, long LaneRevision, ImmutableArray<PendingConversation> Waiting) held,
        CancellationToken token)
    {
        var tail = ImmutableArray.CreateBuilder<ConversationMessageReference>();
        var waiting = 0;
        foreach (var later in path.Active.Skip(path.Active.IndexOf(ConversationMessageReference.From(source)) + 1))
        {
            var message = await conversations.ReadConversationMessageAsync(target.Authority.SessionId, later.Request.RequestId, token).ConfigureAwait(false);
            if (ConversationMessageReference.From(message) != later)
            { throw new InvalidOperationException("The disclosed conversation path changed during review."); }
            if (message.Outcome is null && waiting < held.Waiting.Length && held.Waiting[waiting].Retained!.Message.Request == later.Request)
            { waiting++; }
            else if (!await IsExpiredBeforeSendingAsync(target, message, token).ConfigureAwait(false))
            { throw new InvalidOperationException("MissingCompleteJoin: a later message has already started or finished, so this one can't be sent again ahead of the waiting messages. Choose Resume after a problem to send them, or wait for them to finish."); }
            tail.Add(later);
        }
        if (waiting != held.Waiting.Length)
        { throw new InvalidOperationException("MissingCompleteJoin: the waiting messages changed during review. Review this message again."); }
        return tail.Count == 0 ? null : new(held.AdmissionId, held.LaneRevision, held.Waiting, tail.ToImmutable());
    }

    private async Task<bool> IsExpiredBeforeSendingAsync(SessionWorkspaceEntry target, ConversationMessage message, CancellationToken token)
    {
        if (message.Outcome != ModelTurnOutcome.Denied || message.Reason != ModelTurnReason.ContextExpired
            || message.Execution is not null || message.Revision != 2)
        { return false; }
        // Only proof that it expired before dispatch is needed; it is never sent again, so no bare-text source check applies.
        var task = (await store.ReadTaskAsync(target.Authority.SessionId, message.Request.TaskId, token).ConfigureAwait(false))?.Task;
        return task is not null && task.State == HostTaskState.Denied && task.Revision.Value == 2 && task.Request == message.Request;
    }

    // A queued review captured its lane, and lanes are never removed, so the lane still exists on every re-check.
    private bool QueuedTimeoutTailCurrent(SessionWorkspaceEntry target, ConversationMessage source, QueuedTimeoutTail queued)
    {
        lock (cancellationGate)
        { return QueuedTimeoutTailCurrent(conversationLanes[target.Authority.SessionId], target, source, queued, submitting: null); }
    }

    internal bool QueuedTimeoutTailCurrent(ConversationRetryReview review)
    {
        lock (cancellationGate) { return QueuedTimeoutTailCurrent(conversationLanes[review.Target.Authority.SessionId], review); }
    }

    // Callers re-check only a queued review.
    private bool QueuedTimeoutTailCurrent(ConversationLane lane, ConversationRetryReview review) =>
        QueuedTimeoutTailCurrent(lane, review.Target, review.Source, review.Queued!, review);

    private bool QueuedTimeoutTailCurrent(ConversationLane lane, SessionWorkspaceEntry target, ConversationMessage source,
        QueuedTimeoutTail queued, ConversationRetryReview? submitting)
    {
        lock (cancellationGate)
        {
            return !pendingClosed && lane.Target == target && lane.AdmissionId == queued.AdmissionId
                && lane.Revision == queued.LaneRevision && lane.Paused && lane.TimeoutPause == source.Request
                && lane.ManualHoldReason == ConversationDispatchHoldReason.None && !lane.PendingClearHeld && !lane.MarkDoneHeld
                && lane.Entries.Where(item => submitting is null || !ReferenceEquals(item.NativeRetry, submitting))
                    .SequenceEqual(queued.Waiting)
                && queued.Waiting.All(item => item.Phase == ConversationPendingPhase.Pending);
        }
    }

    // A timeout without the exact retry-ahead marker, such as a retry that timed out again, waits for the held messages.
    private void RequireNoHeldMessagesAfterTimeout(SessionWorkspaceEntry target, ConversationMessage source)
    {
        if (!IsNativeTimeout(source)) { return; }
        lock (cancellationGate)
        {
            if (conversationLanes.TryGetValue(target.Authority.SessionId, out var lane) && lane.Paused
                && lane.Entries.Any(item => item.Phase == ConversationPendingPhase.Pending))
            { throw new InvalidOperationException("MissingCompleteJoin: messages are still waiting in this chat, so this one can't be sent again yet. Choose Resume after a problem to send them, then review this message again when they finish."); }
        }
    }

    private void RequireQueuedRetryLane(SessionWorkspaceEntry target)
    {
        lock (cancellationGate)
        {
            RequireConversationDispatchOpen(target.Authority.SessionId);
            if (OwnsRunningOrNamingWork(target.Authority.SessionId))
            { throw new InvalidOperationException("This session still owns running or reviewed work. Finish or separately stop that work before retry."); }
        }
    }

    // Callers first run RequireConversationDispatchOpen, which already refuses an in-progress automatic name commit.
    private bool OwnsRunningOrNamingWork(HostId<SessionIdentity> session) =>
        runningConversations.ContainsKey(session) || workspace.ObserveNameControl(session).Pending;

    private void RequireIdleRetryLane(SessionWorkspaceEntry target, ConversationRetryReview? submitting = null)
    {
        lock (cancellationGate)
        {
            RequireConversationDispatchOpen(target.Authority.SessionId);
            if (runningConversations.ContainsKey(target.Authority.SessionId)
                || workspace.ObserveNameControl(target.Authority.SessionId).Pending
                || conversationLanes.TryGetValue(target.Authority.SessionId, out var lane)
                    && (lane.Entries.Any(item => submitting is null || !ReferenceEquals(item.NativeRetry, submitting))
                        || submitting is { SameModel: true } && lane.Paused && lane.FailedPromptPause != submitting.Source.Request
                        || lane.ManualHoldReason != ConversationDispatchHoldReason.None))
            { throw new InvalidOperationException("This session still owns running, pending or reviewed work. Finish or separately stop that work before retry."); }
        }
    }

    public async Task<ConversationSubmissionReceipt> ConfirmNativeRetryAsync(ConversationRetryReview review,
        CancellationToken token)
    {
        var submitted = await StartNativeRetryAsync(review, token).ConfigureAwait(false);
        return (await submitted.Completion.WaitAsync(token).ConfigureAwait(false)).RequireReceipt();
    }

    internal async Task<ConversationQueuedSubmission> StartNativeRetryAsync(ConversationRetryReview review,
        CancellationToken token)
    {
        review.Consume(this, time.GetUtcNow());
        async Task Validate(CancellationToken cancellation)
        {
            if (!review.Current) { throw new InvalidOperationException("The native retry source or current model changed."); }
            if (await store.ReadMetadataAsync(review.Target.Authority.SessionId, cancellation).ConfigureAwait(false) != review.Target
                || await conversations.ReadConversationMessageAsync(review.Target.Authority.SessionId,
                    review.Source.Request.RequestId, cancellation).ConfigureAwait(false) != review.Source)
            { throw new InvalidOperationException("The exact original retry source changed."); }
            if (!review.Accepted)
            {
                var path = await ReadActivePathAsync(review.Target, () => review.Current, cancellation).ConfigureAwait(false);
                if (path?.Head != review.Path.Head) { throw new InvalidOperationException("Later conversation content changed after review."); }
                if (review.Queued is null) { RequireIdleRetryLane(review.Target, review); }
                else { RequireQueuedRetryLane(review.Target); }
            }
            await review.Provider.ValidateAsync(cancellation).ConfigureAwait(false);
            if (review.Instruction is { } instruction) { await instruction.ValidateSourceAsync(cancellation).ConfigureAwait(false); }
        }
        await Validate(token).ConfigureAwait(false);
        return await SubmitQueuedCoreAsync(review.Target, review.Body, () => review.Current, Validate,
            null, RequestOrigin.LocalUi, false, () => review.Accepted = true, null, token, nativeRetry: review).ConfigureAwait(false);
    }

    private async Task<(ImmutableArray<ConversationHistorySelection> History, int Omitted, int Ineligible)>
        SelectActiveHistoryAsync(ConversationPathSnapshot path, long before, ModelProviderIdentity provider, string body,
        HostRequest request, ScopedInstructionUseBroker.InstructionContextReview? instruction, bool hostedTools, CancellationToken token,
        ModelToolMode localMode = ModelToolMode.InteractiveConversation, Kora.Core.Providers.ProviderProfileTuple? retryProfile = null,
        bool isRetry = false)
    {
        var selected = new List<ConversationHistorySelection>();
        var omitted = 0;
        var ineligible = 0;
        var now = time.GetUtcNow();
        var empty = BuildPathContext(request, body, [], provider, now, instruction, preview: true, isRetry, hostedTools, localMode);
        var budget = provider == ModelProviderIdentity.Claude && turns is ModelTurnHost historyHost
            ? await historyHost.PrepareClaudeHistoryInputBudgetAsync(empty, static () => null, token, retryProfile: retryProfile).ConfigureAwait(false) : null;
        var inputLimit = provider == ModelProviderIdentity.Claude && hostedTools ? ClaudeToolHistoryInputUtf8Bytes
            : ModelContextEnvelope.MaximumInputUtf8Bytes;
        if (budget is not null && await budget.Measure(empty, token).ConfigureAwait(false) > inputLimit)
        { throw new InvalidOperationException("RetryInputLimit: the complete prompt and required model input do not fit this model."); }
        foreach (var reference in path.Active.Where(item => item.Sequence < before).Reverse())
        {
            var message = await conversations.ReadConversationMessageAsync(path.Head.Session, reference.Request.RequestId, token).ConfigureAwait(false);
            if (ConversationMessageReference.From(message) != reference)
            { throw new InvalidOperationException("An earlier history source changed."); }
            foreach (var role in new[] { ConversationHistoryRole.Assistant, ConversationHistoryRole.User })
            {
                var eligible = message.Outcome is not null && (role != ConversationHistoryRole.Assistant || message.AssistantResponse is not null)
                    && message is not { Outcome: ModelTurnOutcome.Unknown, Execution.Selection.Provider: ModelProviderIdentity.Copilot };
                if (provider != ModelProviderIdentity.Ollama)
                {
                    eligible &= message.Outcome == ModelTurnOutcome.Succeeded
                        && (role != ConversationHistoryRole.Assistant || message.ResourceLineage is null
                            && message.Execution!.Selection.Provider is ModelProviderIdentity.Copilot or ModelProviderIdentity.Claude);
                }
                if (!eligible) { ineligible++; continue; }
                var text = role == ConversationHistoryRole.User ? message.Body : message.AssistantResponse!.Body;
                if (selected.Count == ModelContextEnvelope.MaximumEvidenceItems - (instruction is null ? 0 : 1)
                    || Encoding.UTF8.GetByteCount(text) > ModelContextEnvelope.MaximumInputUtf8Bytes)
                { omitted++; continue; }
                var candidate = selected.Append(new(message, role)).OrderBy(item => item.Message.Sequence).ThenBy(item => item.Role).ToArray();
                var context = BuildPathContext(request, body, candidate, provider, now, instruction, preview: true, isRetry, hostedTools, localMode);
                if (context.Serialize().Length > (context.Constraints?.InputUtf8Bytes ?? ModelContextEnvelope.MaximumInputUtf8Bytes))
                { omitted++; continue; }
                if (context.Evidence.Length != candidate.Length + (instruction is null ? 0 : 1)
                    || budget is not null && await budget.Measure(context, token).ConfigureAwait(false) > inputLimit)
                { omitted++; continue; }
                selected = [.. candidate];
            }
        }
        var final = BuildPathContext(request, body, selected, provider, now, instruction, preview: true, isRetry, hostedTools, localMode);
        final.RequireCompleteInputLimit();
        return ([.. selected], omitted, ineligible);
    }

    private ModelContextEnvelope BuildPathContext(HostRequest request, string body,
        IReadOnlyList<ConversationHistorySelection> history, ModelProviderIdentity provider, DateTimeOffset now,
        ScopedInstructionUseBroker.InstructionContextReview? instruction, bool preview, bool isRetry, bool hostedTools = false,
        ModelToolMode localMode = ModelToolMode.InteractiveConversation)
    {
        if (provider != ModelProviderIdentity.Ollama)
        {
            var hosted = new HostedConversationHistoryContext(request, body, now, now.Add(HostedTurnAuthorization.MaximumDuration),
                hostedTools ? ModelToolMode.InteractiveConversation : ModelToolMode.None,
                // Only retry review previews hosted tools, and a retry always has explicit constraints.
                hostedTools ? ResourceConstraints(provider, includeScript: provider != ModelProviderIdentity.Copilot, isRetry: isRetry) : null);
            var restricted = mcpConfiguration?.RestrictTools(hosted.Context) ?? hosted.Context;
            if (!ReferenceEquals(restricted, hosted.Context))
            { hosted = new(request, body, now, hosted.Context.ExpiresAt, restricted.ToolMode, restricted.Constraints); }
            foreach (var selection in history.Reverse()) { _ = hosted.Include(selection); }
            return hosted.Context;
        }
        var evidence = history.Count == 0 ? [] : ConversationHistoryContext.CreateEvidence(request, history).ToArray();
        ModelContextEvidence? guidance = null;
        if (instruction is not null)
        {
            var context = preview ? instruction.BuildContext(request, now) : instruction.Capture(request, now);
            guidance = context.Evidence.Single();
        }
        var mode = instruction is null ? localMode : ModelToolMode.None;
        var constraints = mode == ModelToolMode.InteractiveConversation ? ResourceConstraints(ModelProviderIdentity.Ollama, isRetry: isRetry) : null;
        var local = preview
            ? new ModelContextEnvelope(request, guidance is null ? LocalConversationPathContext.Policy : LocalConversationPathContext.InstructionPolicy, body,
                guidance is null ? evidence : evidence.Append(guidance), now, now.AddSeconds(15), mode, constraints)
            : LocalConversationPathContext.Create(request, body, history, now, now.AddSeconds(15), mode, constraints, guidance);
        if (guidance is not null) { return local; }
        var policy = ConversationPolicy + " " + local.SystemPolicy;
        if (constraints?.Version == 3) { policy += " " + ResourcePolicy(constraints); }
        return new(request, policy, body, local.Evidence, local.CreatedAt, local.ExpiresAt, mode, constraints);
    }

    private async Task<ConversationSubmissionReceipt> SubmitActivePathAsync(SessionWorkspaceEntry target, string body,
        Func<bool> admitted, Func<CancellationToken, Task>? validate, IEnumerable<System.Diagnostics.ActivityLink>? links,
        RequestOrigin origin, PendingConversation? pending, ConversationPathSnapshot path, CancellationToken token,
        ModelToolMode localMode = ModelToolMode.InteractiveConversation, LocalRequestProfileReview? localRequestProfile = null)
    {
        var native = pending?.NativeRetry;
        const ModelProviderIdentity provider = ModelProviderIdentity.Ollama;
        var instruction = native?.Instruction ?? (sessionInstructionScopes is null ? null
            : await sessionInstructionScopes.PrepareRequestAsync(target, body, origin, token).ConfigureAwait(false));
        instruction?.Consume();
        if (pending is not null)
        { pending.BareOrdinaryText = localMode == ModelToolMode.None && validate is null && instruction is null && native is null; }
        ImmutableArray<ConversationHistorySelection> history = native?.History ?? [];
        ConversationHistoryUsage? usage = null;
        async Task Revalidate(CancellationToken cancellation)
        {
            if (validate is not null) { await validate(cancellation).ConfigureAwait(false); }
            if (instruction is not null) { await instruction.ValidateSourceAsync(cancellation).ConfigureAwait(false); }
            foreach (var source in history.Select(item => item.Message).DistinctBy(item => item.Request.RequestId))
            {
                if (await conversations.ReadConversationMessageAsync(target.Authority.SessionId, source.Request.RequestId, cancellation).ConfigureAwait(false) != source)
                { throw new InvalidOperationException("The exact active history source changed."); }
            }
        }
        async Task<ModelContextEnvelope> Prepare(HostRequest request, Func<bool> live, CancellationToken cancellation)
        {
            var omitted = native?.Omitted ?? 0;
            var ineligible = native?.Ineligible ?? 0;
            if (native is null)
            {
                var actual = await ReadActivePathAsync(target, live, cancellation).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("Active history is unavailable.");
                var original = await conversations.ReadConversationMessageAsync(request.SessionId, request.RequestId, cancellation).ConfigureAwait(false);
                var selection = await SelectActiveHistoryAsync(actual, original.Sequence, provider, body, request, instruction,
                    false, cancellation, localMode, isRetry: pending?.IsRetry == true).ConfigureAwait(false);
                history = selection.History;
                omitted = selection.Omitted;
                ineligible = selection.Ineligible;
            }
            await Revalidate(cancellation).ConfigureAwait(false);
            var context = BuildPathContext(request, body, history, provider, time.GetUtcNow(), instruction,
                preview: false, isRetry: pending?.IsRetry == true, localMode: localMode);
            usage = new(history.Length, omitted, ineligible);
            return target.Metadata?.NameSource == SessionNameSource.FirstPrompt ? ConversationTitleProposal.Request(context) : context;
        }
        try
        {
            var receipt = await SubmitCoreAsync(target, body, admitted, Revalidate, links, origin,
                (request, now) => new(request, LocalConversationPathContext.Policy, body, [], now, now.AddSeconds(15), ModelToolMode.None),
                ModelTurnChoice.Local, token,
                onAdmitted: instruction is null ? null : instruction.BeginExecution, prepareContext: Prepare, pending: pending,
                joinCancelledResources: localRequestProfile is not null, localRequestProfile: localRequestProfile,
                retainAgentObservations: localMode == ModelToolMode.InteractiveConversation && instruction is null).ConfigureAwait(false);
            return receipt with { HistoryUsage = usage };
        }
        finally { instruction?.Retire(); }
    }
}
