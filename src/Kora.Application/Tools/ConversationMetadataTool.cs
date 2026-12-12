using System.Diagnostics;
using System.Text;
using System.Text.Json;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.Core.Tools;

namespace Kora.Application.Tools;

/// <summary>Composes fresh metadata permission with a separately owned snapshot for each ordinary turn.</summary>
public sealed class ConversationMetadataTool(
    SessionWorkspaceService workspace, ISessionWorkspaceStore sessions, IHostInteractionStore store, TimeProvider time)
{
    private readonly SessionWorkspaceService workspace = workspace;
    private readonly ISessionWorkspaceStore sessions = sessions;
    private readonly IHostInteractionStore store = store;
    private readonly TimeProvider time = time;
    private Func<ConversationMetadataReview, HostRevision, Func<bool>, CancellationToken,
        Task<ConversationQuestionPresentation>>? presenter;

    public void BindPresenter(Func<ConversationMetadataReview, HostRevision, Func<bool>, CancellationToken,
        Task<ConversationQuestionPresentation>> value) =>
        Volatile.Write(ref presenter, value ?? throw new ArgumentNullException(nameof(value)));

    internal bool IsAvailable => Volatile.Read(ref presenter) is not null;

    internal Invocation Bind(ModelTurn turn, Func<bool> current) =>
        new(this, turn, current, Volatile.Read(ref presenter)
            ?? throw new InvalidOperationException("The native metadata permission presenter is unavailable."));

    internal sealed class Invocation(ConversationMetadataTool owner, ModelTurn turn, Func<bool> current,
        Func<ConversationMetadataReview, HostRevision, Func<bool>, CancellationToken,
            Task<ConversationQuestionPresentation>> present) : IDisposable, IConversationAttemptBinding
    {
        private readonly HostAuthorizationService authorization = new(owner.store, owner.time);
        private SessionMetadataInvocation? snapshot;
        private ConversationMetadataReview? review;
        private SessionPermissionAdmission? permission;
        private SessionMetadataSubject? selector;
        private int invoked;
        private bool joined;
        private bool retired;

        private bool Current => !retired && current() && turn.ContextCurrent(owner.time);

        internal async ValueTask<CapabilityReply> InvokeAsync(string input, CancellationToken token)
        {
            var parsed = CapabilityInputPolicy.Read(SessionMetadataTool.ConversationDescriptor, input);
            if (parsed.DenialReason is { } reason) { return new(CapabilityOutcome.Denied, reason); }
            if (joined || !Current || Interlocked.Exchange(ref invoked, 1) != 0)
            { return new(CapabilityOutcome.Denied, "fresh-metadata-invocation-retired"); }
            selector = parsed.SessionSubject!;
            var subject = await ResolveAsync(selector, token).ConfigureAwait(false);
            if (!Current || subject is null)
            { return new(CapabilityOutcome.Denied, "original-user-exact-metadata-subject-required"); }
            review = new(turn.Provenance, turn.Profile, subject);
            var host = HostActivity.RequireCurrent();
            using var activity = HostActivity.BeginRoot(review.Proposal.Request, HostActivityLayer.Application,
                HostOperation.Policy, [new ActivityLink(host.Activity!.Context)]);
            try
            {
                ConversationQuestionPresentation presentation;
                using (turn.BeginHostWait())
                {
                    presentation = await present(review, turn.SessionGeneration, () => Current, token).ConfigureAwait(false);
                }
                var decision = presentation.Completed;
                if (!Current || await ResolveAsync(selector, token).ConfigureAwait(false) != subject)
                { return new(CapabilityOutcome.Denied, "exact-metadata-subject-changed-before-read"); }
                if (presentation.Presented is null && decision is
                    { Outcome: HostInteractionOutcome.Approved, Grant: null, Admission: { } automatic }
                    && automatic.Basis is SessionPermissionBasis.ApproveAll or SessionPermissionBasis.ModelSafe
                    && automatic.Proposal == review.Proposal && automatic.Policy.Generation == turn.SessionGeneration)
                {
                    decision = await authorization.ValidateAdmissionAsync(review.Proposal.Request, automatic, token).ConfigureAwait(false);
                }
                else
                {
                    decision = await ExternalOperationGrantUse.ConsumeAsync(authorization, review.Proposal,
                        turn.SessionGeneration, presentation.Presented, decision, false, token).ConfigureAwait(false);
                }
                if (!Current || decision.Admission is not { } admitted
                    || decision.Outcome is not (HostInteractionOutcome.Approved or HostInteractionOutcome.Consumed))
                { return new(CapabilityOutcome.Denied, "exact-metadata-permission-required"); }
                var dispatch = await authorization.DispatchAsync(review.Proposal.Request, admitted, token).ConfigureAwait(false);
                if (!Current || dispatch is not { Outcome: HostInteractionOutcome.Consumed, Admission: { } receipt })
                { return new(CapabilityOutcome.Denied, "exact-metadata-dispatch-not-admitted"); }
                permission = receipt;
                if (!await ValidateAsync(token).ConfigureAwait(false))
                { return new(CapabilityOutcome.Denied, "exact-metadata-authority-changed-before-read"); }
                snapshot = new(owner.workspace, subject.Authority.SessionId, () => Current, ValidatePermissionAsync);
                await snapshot.PrepareAsync(turn.Context.UserRequest, token).ConfigureAwait(false);
                if (!await snapshot.ConfirmAsync(token).ConfigureAwait(false)
                    || !await ValidateAsync(token).ConfigureAwait(false))
                { return new(CapabilityOutcome.Denied, "fresh-metadata-snapshot-retired"); }
                var result = await snapshot.InvokeAsync(SessionMetadataTool.Id,
                    JsonSerializer.Serialize(new { id = subject.Authority.SessionId.Value.ToString("D") }), token).ConfigureAwait(false);
                if (result.Outcome != CapabilityOutcome.Succeeded || !await ValidateAsync(token).ConfigureAwait(false))
                { return new(CapabilityOutcome.Denied, "fresh-metadata-result-retired"); }
                activity.Complete(HostOperationOutcome.Completed);
                return result with { ResourceUse = ConversationResourceResultUse.Create(turn.Provenance,
                    review.Proposal.Request.InvocationId!.Value, result) };
            }
            catch (OperationCanceledException)
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                throw;
            }
            finally
            {
                if (activity.Outcome == HostOperationOutcome.Unknown) { activity.Complete(HostOperationOutcome.Failed); }
            }
        }

        internal async ValueTask<bool> ValidateAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!Current) { return false; }
            if (permission is null) { return true; }
            return snapshot is null ? await ValidatePermissionAsync(token).ConfigureAwait(false)
                : await snapshot.ValidateAsync(token).ConfigureAwait(false);
        }

        private async ValueTask<bool> ValidatePermissionAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!Current) { return false; }
            var host = HostActivity.RequireCurrent();
            using var activity = HostActivity.BeginRoot(review!.Proposal.Request, HostActivityLayer.Application,
                HostOperation.Policy, [new ActivityLink(host.Activity!.Context)]);
            var decision = await authorization.ValidateAdmissionAsync(review.Proposal.Request, permission!, token).ConfigureAwait(false);
            var valid = Current && decision.Outcome == HostInteractionOutcome.Approved
                && await ResolveAsync(selector!, token).ConfigureAwait(false) == review.Subject;
            activity.Complete(valid ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            return valid;
        }

        private async Task<SessionWorkspaceEntry?> ResolveAsync(SessionMetadataSubject selected, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!Current) { return null; }
            var caller = turn.Provenance.Request.SessionId;
            if (selected.Name is not { } name)
            {
                var id = selected.Id ?? caller;
                if (id != caller && !turn.Context.UserRequest.Contains(id.Value.ToString("D"), StringComparison.OrdinalIgnoreCase))
                { return null; }
                var entry = await owner.sessions.ReadMetadataAsync(id, token).ConfigureAwait(false);
                return Current && entry.Authority.SessionId == id ? entry : null;
            }
            if (!HasCompleteReference(turn.Context.UserRequest.Normalize(NormalizationForm.FormC), name.Value))
            { return null; }
            SessionWorkspaceEntry? match = null;
            Guid? after = null;
            do
            {
                token.ThrowIfCancellationRequested();
                if (!Current) { return null; }
                var page = await owner.workspace.ReadMetadataAsync(after, SessionPage<SessionWorkspaceEntry>.MaximumRecords, token)
                    .ConfigureAwait(false);
                if (page.Records.IsDefault || page.Records.Length > SessionPage<SessionWorkspaceEntry>.MaximumRecords
                    || page.Next is { } next && (page.Records.IsEmpty || next != page.Records[^1].Authority.SessionId.Value))
                { throw new InvalidDataException("Metadata resolution requires a complete bounded session page."); }
                var previous = after?.ToString("D") ?? string.Empty;
                foreach (var entry in page.Records)
                {
                    _ = SessionMetadataSnapshot.From(new(entry, SessionWorkOverviewAvailability.ReadUnavailable, null));
                    var identity = entry.Authority.SessionId.Value.ToString("D");
                    if (string.CompareOrdinal(previous, identity) >= 0)
                    { throw new InvalidDataException("Metadata resolution requires strictly advancing canonical session identities."); }
                    previous = identity;
                    if (entry.Metadata?.Name != name) { continue; }
                    if (match is not null) { return null; }
                    match = entry;
                }
                after = page.Next;
            }
            while (after is not null);
            return Current ? match : null;
        }

        private static bool HasCompleteReference(string text, string name)
        {
            var offset = 0;
            while ((offset = text.IndexOf(name, offset, StringComparison.Ordinal)) >= 0)
            {
                var end = offset + name.Length;
                if ((offset == 0 || !char.IsLetterOrDigit(text[offset - 1]))
                    && (end == text.Length || !char.IsLetterOrDigit(text[end])))
                { return true; }
                offset = end;
            }
            return false;
        }

        public ValueTask JoinAsync()
        {
            joined = true;
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }

        public void Dispose()
        {
            retired = true;
            snapshot?.Dispose();
        }
    }
}
