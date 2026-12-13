using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    private readonly HashSet<HostId<SessionIdentity>> titleCommits = [];
    private readonly List<Task> titleWorkers = [];

    public event Action<SessionWorkspaceEntry, SessionWorkspaceEntry, long>? AutomaticSessionNameChanged;

    public Task<SessionWorkspaceEntry> NameFromPromptAsync(SessionWorkspaceEntry target, string prompt,
        RequestOrigin origin, Func<bool> admitted, CancellationToken token)
    {
        RequireOriginalSource(origin);
        if (target.Metadata?.NameSource != SessionNameSource.AutomaticPlaceholder) { return Task.FromResult(target); }
        ConversationText.Validate(prompt, submission: true);
        var name = SessionName.Derive(prompt) ?? throw new InvalidDataException("The original prompt has no presentable title.");
        return StartNameAsync(target, name, SessionNameSource.FirstPrompt, prompt, null, origin, admitted, token);
    }

    public async Task<bool> ApplyRetainedTitleAsync(SessionWorkspaceEntry target, ConversationMessage answer,
        RequestOrigin origin, Func<bool> admitted, CancellationToken token)
    {
        RequireOriginalSource(origin);
        if (target.Metadata?.NameSource != SessionNameSource.FirstPrompt
            || answer.AssistantResponse?.ProposedSessionTitle is not { } name) { return false; }
        await StartNameAsync(target, name, SessionNameSource.Model, null, answer, origin, admitted, token).ConfigureAwait(false);
        return true;
    }

    private Task<SessionWorkspaceEntry> StartNameAsync(SessionWorkspaceEntry target, SessionName name,
        SessionNameSource source, string? prompt, ConversationMessage? answer, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token)
    {
        lock (cancellationGate)
        {
            ObjectDisposedException.ThrowIf(pendingClosed, this);
            titleWorkers.RemoveAll(worker => worker.IsCompletedSuccessfully);
            var joined = NewSignal();
            titleWorkers.Add(joined.Task);
            return RunAndJoinNameAsync(target, name, source, prompt, answer, origin, admitted, joined, token);
        }
    }

    private async Task<SessionWorkspaceEntry> RunAndJoinNameAsync(SessionWorkspaceEntry target, SessionName name,
        SessionNameSource source, string? prompt, ConversationMessage? answer, RequestOrigin origin,
        Func<bool> admitted, TaskCompletionSource joined, CancellationToken token)
    {
        try { return await CommitNameAsync(target, name, source, prompt, answer, origin, admitted, token).ConfigureAwait(false); }
        finally { joined.TrySetResult(); }
    }

    private async Task<SessionWorkspaceEntry> CommitNameAsync(SessionWorkspaceEntry target, SessionName name,
        SessionNameSource source, string? prompt, ConversationMessage? answer, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, pendingLifetime.Token);
        var control = access.ControlRevision;
        var nameControl = workspace.ObserveNameControl(target.Authority.SessionId);
        ConversationLane lane;
        lock (cancellationGate) { lane = GetConversationLane(target); }
        if (!await lane.Admission.WaitAsync(0, linked.Token).ConfigureAwait(false))
        { throw new InvalidOperationException("A submitted request owns this session's admission; its title is deferred."); }
        var held = false;
        bool Current()
        {
            lock (cancellationGate)
            {
                return held && !pendingClosed && !linked.IsCancellationRequested && admitted()
                    && access.CanInspect && access.CanControl && access.ControlRevision == control
                    && !nameControl.Pending && workspace.ObserveNameControl(target.Authority.SessionId) == nameControl
                    && !lifecycleHeld && !lifecycleUnconfirmed && !stopAndDeleteHolds.Contains(target.Authority.SessionId)
                    && !lane.PendingClearHeld && lane.Entries.Count == 0
                    && !runningConversations.ContainsKey(target.Authority.SessionId)
                    && !lifecycleSubmissions.Any(item => item.Target.Authority.SessionId == target.Authority.SessionId);
            }
        }
        try
        {
            lock (cancellationGate)
            {
                held = titleCommits.Add(target.Authority.SessionId);
                if (!Current()) { throw new InvalidOperationException("The exact session is not idle or no longer admits automatic naming."); }
            }
            using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId,
                new(Guid.NewGuid()), origin), HostActivityLayer.Application, HostOperation.Request);
            try
            {
                Task<SessionWorkspaceEntry> Change(Func<bool> scope) => workspace.SetAutomaticNameAsync(target, name,
                    source, prompt, answer, origin, () => Current() && scope(), linked.Token);
                var changed = sessionInstructionScopes is null
                    ? await Change(static () => true).ConfigureAwait(false)
                    : await sessionInstructionScopes.ChangeAutomaticNameAsync(target, Change, Current, linked.Token).ConfigureAwait(false);
                var actual = await store.ReadMetadataAsync(target.Authority.SessionId, linked.Token).ConfigureAwait(false);
                if (actual != changed || !Current()) { throw new IOException("The automatic title commit readback is unconfirmed."); }
                AutomaticSessionNameChanged?.Invoke(target, changed, control);
                activity.Complete(HostOperationOutcome.Completed);
                return changed;
            }
            catch (OperationCanceledException)
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                throw;
            }
            catch
            {
                activity.Complete(HostOperationOutcome.Failed);
                throw;
            }
        }
        finally
        {
            lock (cancellationGate) { if (held) { titleCommits.Remove(target.Authority.SessionId); } }
            lane.Admission.Release();
        }
    }

    private async Task TryPromoteTitleAsync(PendingConversation pending, ConversationSubmissionReceipt receipt,
        RequestOrigin origin, Func<bool> admitted, CancellationToken token)
    {
        var target = pending.Target;
        if (target.Metadata?.NameSource != SessionNameSource.FirstPrompt
            || receipt.Message.AssistantResponse?.ProposedSessionTitle is null) { return; }
        try
        {
            // A synchronously completing answer still runs inside its own submission-admission call.
            await pending.AdmissionReleased.Task.WaitAsync(token).ConfigureAwait(false);
            await ApplyRetainedTitleAsync(target, receipt.Message, origin, admitted, token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or OperationCanceledException)
        {
            // The genuine answer is already committed and presented; the retained proposal can be reconsidered explicitly.
            Failure(logger, exception.GetType().Name);
        }
    }
}
