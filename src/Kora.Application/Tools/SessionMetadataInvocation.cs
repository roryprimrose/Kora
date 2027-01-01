using System.Text.Json;

using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Tools.Sessions;

namespace Kora.Application.Tools;

internal sealed class SessionMetadataInvocation : IDisposable
{
    private readonly SessionWorkspaceService workspace;
    private readonly Func<bool> live;
    private readonly HostId<SessionIdentity> subject;
    private readonly Func<CancellationToken, ValueTask<bool>>? authorityCurrent;
    private readonly CallerLedger? callerLedger;
    private long? expectedAuthorityHead;
    private int callerRevision = 1;
    private SessionWorkOverviewRow? source;
    private SessionMetadataSnapshot? snapshot;
    private bool confirmed;
    private bool served;
    private bool deliveryAdmitted;
    private ConversationMessage? terminalMessage;
    private volatile bool retired;
    internal bool Served => served;

    internal SessionMetadataInvocation(SessionWorkspaceService workspace, HostId<SessionIdentity> subject, Func<bool> live,
        Func<CancellationToken, ValueTask<bool>>? authorityCurrent = null, CallerLedger? callerLedger = null)
    {
        this.workspace = workspace;
        this.subject = subject;
        this.live = live;
        this.authorityCurrent = authorityCurrent;
        this.callerLedger = callerLedger;
        workspace.SessionMetadataChanging += Invalidate;
        workspace.SessionLifecycleChanged += Invalidate;
        workspace.SessionRetired += Invalidate;
        workspace.WorkOverviewInvalidated += Invalidate;
    }

    private void Invalidate(HostId<SessionIdentity> changed)
    {
        if (changed == subject) { retired = true; }
    }

    internal async Task<SessionMetadataReview> PrepareAsync(string question, CancellationToken token)
    {
        RequireCurrent(token);
        if (source is not null) { throw new InvalidOperationException("Metadata preparation is single-use."); }
        source = await workspace.ReadSessionMetadataAsync(subject, token).ConfigureAwait(false);
        RequireCurrent(token);
        snapshot = SessionMetadataSnapshot.From(source);
        expectedAuthorityHead = source.Work?.AuthorityRevision;
        return new(question, snapshot);
    }

    internal async Task<bool> ConfirmAsync(CancellationToken token)
    {
        if (confirmed || !await ValidateAsync(token).ConfigureAwait(false)) { return false; }
        confirmed = true;
        return true;
    }

    internal async ValueTask<bool> ValidateAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Current || source is null
            || authorityCurrent is not null && !await authorityCurrent(token).ConfigureAwait(false)) { return false; }
        var actual = await workspace.ReadSessionMetadataAsync(subject, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!Current || actual.Session != source.Session || actual.Availability != source.Availability
            || (actual.Work is null) != (source.Work is null)) { return false; }
        // The legacy route matches the exact head, advanced only by validated own caller commits.
        var matches = actual.Work is null || string.Equals(JsonSerializer.Serialize(actual.Work with
        {
            ObservedAt = source.Work!.ObservedAt,
            AuthorityRevision = authorityCurrent is null ? actual.Work.AuthorityRevision : source.Work.AuthorityRevision,
        }), JsonSerializer.Serialize(source.Work! with { AuthorityRevision = expectedAuthorityHead!.Value }), StringComparison.Ordinal);
        return matches && (authorityCurrent is null || await authorityCurrent(token).ConfigureAwait(false));
    }

    /// <summary>The exact caller request and the store that issued its operational commits. Audit is never consulted.</summary>
    internal sealed record CallerLedger(HostRequest Request, HostRevision Generation, IConversationAuthorityCommitIssuer Issuer);

    // Only the caller's own next transition may advance the frozen head, proved by the store's single-use
    // post-commit receipt. The head is a drift counter only: it must equal that commit's sequence now.
    internal async Task AdmitCallerCommitAsync(ConversationSubmissionReceipt receipt, CancellationToken token)
    {
        if (callerLedger is null || expectedAuthorityHead is null) { return; }
        RequireCurrent(token);
        var revision = callerRevision + 1;
        if (!confirmed || revision is not (2 or 3) || receipt.Message.Request != callerLedger.Request
            || receipt.Task.Request != callerLedger.Request || receipt.Message.Generation != callerLedger.Generation
            || receipt.Message.Revision != revision || receipt.Task.Revision.Value != revision)
        { throw new InvalidDataException("The metadata caller commit is not the exact next original request transition."); }
        var commit = callerLedger.Issuer.TakeAuthorityCommit(receipt)
            ?? throw new InvalidOperationException("The metadata caller commit is unconfirmed.");
        if (commit.Request != callerLedger.Request || commit.Generation != callerLedger.Generation
            || commit.Revision != revision || commit.Sequence != expectedAuthorityHead.Value + 1 || !ExactChanges(commit, revision))
        { throw new InvalidOperationException("The commit is not this metadata invocation's exact caller transition."); }
        await AdvanceAsync(commit, token).ConfigureAwait(false);
        callerRevision = revision;
        if (revision == 3) { terminalMessage = receipt.Message; }
    }

    // After the admitted terminal, the caller's own reply-delivery record may advance the head once, only when the
    // store that issued the caller commits proves it committed the request's first presentation state and nothing else.
    // Any proof is consumed even after a failed write, so it can never be picked up later; with no advance, a write that
    // did commit still fails the final strict readback.
    internal async Task AdmitDeliveryCommitAsync(object writer, ConversationMessage message, bool written,
        CancellationToken token)
    {
        if (callerLedger is null || expectedAuthorityHead is null) { return; }
        var commit = callerLedger.Issuer.TakeDeliveryCommit(message);
        if (!written) { return; }
        RequireCurrent(token);
        if (deliveryAdmitted || terminalMessage is null || !ReferenceEquals(message, terminalMessage)
            || !ReferenceEquals(writer, callerLedger.Issuer))
        { throw new InvalidDataException("A reply delivery follows only this invocation's exact terminal, once."); }
        deliveryAdmitted = true;
        if (commit is null) { throw new InvalidOperationException("The metadata reply delivery record is unconfirmed."); }
        if (commit.Request != callerLedger.Request || commit.Generation != callerLedger.Generation
            || commit.Revision != 1 || commit.Sequence != expectedAuthorityHead.Value + 1 || commit.Changes.IsDefault
            || !commit.Changes.SequenceEqual([new(ConversationCommitChangeKind.Presentation, callerLedger.Request.RequestId.Value, 1)]))
        { throw new InvalidOperationException("The commit is not this metadata invocation's exact reply delivery."); }
        await AdvanceAsync(commit, token).ConfigureAwait(false);
    }

    private async Task AdvanceAsync(ConversationAuthorityCommit commit, CancellationToken token)
    {
        var actual = await workspace.ReadSessionMetadataAsync(subject, token).ConfigureAwait(false);
        if (actual.Work?.AuthorityRevision != commit.Sequence)
        { throw new InvalidOperationException("An unrelated authority change retired the reviewed metadata."); }
        RequireCurrent(token);
        expectedAuthorityHead = commit.Sequence;
        if (!await ValidateAsync(token).ConfigureAwait(false))
        { throw new InvalidOperationException("The frozen metadata changed at the caller commit boundary."); }
    }

    private bool ExactChanges(ConversationAuthorityCommit commit, int revision)
    {
        if (commit.Changes.IsDefault) { return false; }
        ConversationCommitChange[] own =
        [
            new(ConversationCommitChangeKind.Message, callerLedger!.Request.RequestId.Value, revision),
            new(ConversationCommitChangeKind.Task, callerLedger.Request.TaskId.Value, revision),
        ];
        // A settled terminal also records its own attempt settlement; nothing else may share the transaction.
        return commit.Changes.SequenceEqual(own) || revision == 3 && commit.Changes.SequenceEqual(
            [.. own, new(ConversationCommitChangeKind.AttemptSettlement, callerLedger.Request.RequestId.Value, 1)]);
    }

    internal async ValueTask<CapabilityReply> InvokeAsync(string id, string input, CancellationToken token)
    {
        if (!confirmed || served || !string.Equals(id, SessionMetadataTool.Id, StringComparison.Ordinal)
            || !await ValidateAsync(token).ConfigureAwait(false))
        { return new(CapabilityOutcome.Denied, "reviewed-exact-metadata-not-current"); }
        var result = new SessionsGet().Execute(snapshot!, input);
        if (result.Outcome == CapabilityOutcome.Succeeded) { served = true; }
        return result;
    }

    private bool Current => !retired && live();
    private void RequireCurrent(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Current) { throw new InvalidOperationException("The original private metadata request has retired."); }
    }

    public void Dispose()
    {
        retired = true;
        workspace.SessionMetadataChanging -= Invalidate;
        workspace.SessionLifecycleChanged -= Invalidate;
        workspace.SessionRetired -= Invalidate;
        workspace.WorkOverviewInvalidated -= Invalidate;
        source = null;
        snapshot = null;
        terminalMessage = null;
    }
}
