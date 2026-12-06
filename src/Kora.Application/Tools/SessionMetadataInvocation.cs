using System.Text.Json;

using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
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
    private readonly HashSet<Guid> callerEvents = [];
    private SessionWorkOverviewRow? source;
    private SessionMetadataSnapshot? snapshot;
    private bool confirmed;
    private bool served;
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

    internal sealed record CallerLedger(HostRequest Request, HostRevision Generation,
        ICommittedAuthorityAuditReader Audit, Func<HostActivity> Inspect);

    internal async Task AdmitCallerCommitAsync(ConversationSubmissionReceipt receipt, CancellationToken token)
    {
        if (callerLedger is null || expectedAuthorityHead is null) { return; }
        RequireCurrent(token);
        var revision = callerRevision + 1;
        if (!confirmed || revision is not (2 or 3) || receipt.Message.Request != callerLedger.Request
            || receipt.Task.Request != callerLedger.Request || receipt.Message.Generation != callerLedger.Generation
            || receipt.Message.Revision != revision || receipt.Task.Revision.Value != revision)
        { throw new InvalidDataException("The metadata caller commit is not the exact next original request transition."); }
        var nextHead = checked(expectedAuthorityHead.Value + 1);
        var actual = await workspace.ReadSessionMetadataAsync(subject, token).ConfigureAwait(false);
        if (actual.Work?.AuthorityRevision != nextHead)
        { throw new InvalidOperationException("An unrelated authority change retired the reviewed metadata."); }
        EvidenceReadBatch batch;
        using (var inspection = callerLedger.Inspect())
        {
            batch = await callerLedger.Audit.ReadAsync(new()
            {
                Source = EvidenceSource.AuthorityAudit, Limit = 1,
                FromAuditSequence = nextHead, UntilAuditSequence = nextHead,
                RequestId = callerLedger.Request.RequestId,
            }, null, inspection.Request, actual.Work.ObservedAt, token).ConfigureAwait(false);
            inspection.Complete(HostOperationOutcome.Completed);
        }
        var action = revision == 2 ? "conversation.execution" : "conversation.answer";
        if (batch.HasMore || batch.ScanLimitReached || batch.Status is not null
            || batch.Candidates.Count != 1)
        { throw new InvalidOperationException("The exact metadata caller audit is unavailable or incomplete."); }
        var record = batch.Candidates[0].Record;
        if (record.Reference.Source != EvidenceSource.AuthorityAudit || record.Host != callerLedger.Request
            || record.Audit is not { } committed || !string.Equals(committed.ActionId, action, StringComparison.Ordinal)
            || record.AuditSequence != nextHead || record.CorrelationId is not { } eventId
            || record.Reference.Id.Value != eventId || committed.CorrelationId != eventId || callerEvents.Contains(eventId)
            || record.AuthorityProvenance is not { } provenance || provenance.Sequence != nextHead
            || !string.Equals(provenance.Table, "security_audit_events", StringComparison.Ordinal)
            || provenance.IntentRevision.Value != callerRevision
            || provenance.SessionGeneration != callerLedger.Generation || provenance.Changes.Count != 2
            || !provenance.Changes.Any(change => string.Equals(change.Kind, "conversation-message", StringComparison.Ordinal)
                && string.Equals(change.Id, callerLedger.Request.RequestId.Value.ToString("D"), StringComparison.Ordinal) && change.Revision == revision)
            || !provenance.Changes.Any(change => string.Equals(change.Kind, "task", StringComparison.Ordinal)
                && string.Equals(change.Id, callerLedger.Request.TaskId.Value.ToString("D"), StringComparison.Ordinal) && change.Revision == revision))
        { throw new InvalidOperationException("The ledger entry is not this metadata invocation's exact caller commit."); }
        RequireCurrent(token);
        expectedAuthorityHead = nextHead;
        if (!await ValidateAsync(token).ConfigureAwait(false))
        { throw new InvalidOperationException("The frozen metadata changed at the caller commit boundary."); }
        callerEvents.Add(eventId);
        callerRevision = revision;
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
    }
}
