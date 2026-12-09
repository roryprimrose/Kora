using Kora.Application.Hosting;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;

namespace Kora.Application.Interaction;

public sealed class ExactGrantControlAdmission(ISessionWorkspaceStore workspace, IExactGrantStore store,
    HostTaskCoordinator tasks, HostAuthorizationService authorization) : HostControlAdmission(workspace, tasks)
{
    protected override ValueTask<WorkSessionAuthorization> CreateSessionAsync(
        HostRequest request, Func<bool> eligible, CancellationToken token) =>
        store.CreateExactGrantControlSessionAsync(request, eligible, token);

    protected override string ControlSessionAction => "session.create.exact-grant-control";

    public Task<ExactGrantBatchDecision> RevokeBatchAsync(ExactGrantBatch preview, Func<bool> eligible, CancellationToken token,
        Func<CancellationToken, Task>? authorizeAutomatic = null)
    {
        preview.Validate();
        if (HostActivity.Current is not null)
        {
            throw new InvalidOperationException("Start a fresh native exact-batch confirmation, not an ambient request.");
        }
        return RevokeBatchCoreAsync(preview, RequestOrigin.LocalUi, eligible, authorizeAutomatic, token);
    }

    public Task<ExactGrantBatchDecision> RevokeBatchAnswerAsync(ExactGrantBatch preview, DecisionAnswer answer,
        Func<bool> eligible, CancellationToken token, Func<CancellationToken, Task>? authorizeAutomatic = null)
    {
        preview.Validate();
        var input = HostActivity.RequireCurrent();
        if (input.Request.Origin != answer.AnswerChannel || input.Request.InvocationId is not null
            || input.Activity!.IsStopped || input.Outcome != HostOperationOutcome.Unknown
            || !answer.Accepted || answer.SessionScope is not null || answer.DecisionId != preview.PreviewId)
        { throw new InvalidOperationException("Batch control requires the current original user's exact host decision answer."); }
        return RevokeBatchCoreAsync(preview, answer.AnswerChannel,
            () => !input.Activity.IsStopped && input.Outcome == HostOperationOutcome.Unknown && eligible(), authorizeAutomatic, token);
    }

    private Task<ExactGrantBatchDecision> RevokeBatchCoreAsync(ExactGrantBatch preview, RequestOrigin origin,
        Func<bool> eligible, Func<CancellationToken, Task>? authorizeAutomatic, CancellationToken token) =>
        RunCommittedAsync(origin, eligible, async (request, session, currentEligible, admittedToken) =>
        {
            try
            {
                if (authorizeAutomatic is not null) { await authorizeAutomatic(admittedToken).ConfigureAwait(false); }
                var result = await authorization.RevokeExactBatchAsync(request, session.Generation, preview,
                    currentEligible, admittedToken).ConfigureAwait(false);
                try
                {
                    if (!currentEligible()) { throw new IOException("No late batch receipt is admitted."); }
                    if (result.Outcome == HostInteractionOutcome.Revoked)
                    {
                        if (result.RevokedGrants.Length != preview.Records.Length)
                        {
                            throw new IOException("The batch receipt is incomplete.");
                        }
                        for (var index = 0; index < preview.Records.Length; index++)
                        {
                            var expected = preview.Records[index].Grant.Revoke("explicit-user-revocation");
                            var current = await store.InspectExactGrantAsync(expected.Id, admittedToken).ConfigureAwait(false);
                            if (result.RevokedGrants[index] != expected || current?.Grant != expected || !currentEligible())
                            {
                                throw new IOException("Exact batch readback changed or is unavailable.");
                            }
                        }
                    }
                    else if (result.Outcome != HostInteractionOutcome.Conflict || !result.RevokedGrants.IsEmpty)
                    {
                        throw new IOException("The batch receipt does not certify all-or-nothing revocation.");
                    }
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    throw new IOException("Batch transaction completed but receipt certainty was lost. Inspect current authority; no rollback or partial success is claimed.", exception);
                }
                return result;
            }
            catch (IOException) { HoldEvidenceUnavailable(); throw; }
            catch (InvalidDataException) { HoldEvidenceUnavailable(); throw; }
        }, result => result.Outcome == HostInteractionOutcome.Revoked ? HostTaskState.Succeeded : HostTaskState.Failed, token);
    public Task<HostInteractionDecision> RevokeAsync(ExactGrantInspection preview,
        Func<bool> eligible, CancellationToken token, Func<CancellationToken, Task>? authorizeAutomatic = null)
    {
        // This surface accepts a new native click only. Stored/ambient request lineage cannot be adopted.
        if (HostActivity.Current is not null)
        {
            throw new InvalidOperationException("Start a fresh native exact-grant confirmation, not an ambient request.");
        }
        return RevokeCoreAsync(preview, RequestOrigin.LocalUi, eligible, authorizeAutomatic, token);
    }

    public Task<HostInteractionDecision> RevokeVoiceAsync(ExactGrantInspection preview,
        Func<bool> eligible, CancellationToken token)
    {
        var input = HostActivity.RequireCurrent();
        if (input.Request.Origin != RequestOrigin.ActivatedVoice || input.Request.InvocationId is not null
            || input.Outcome != HostOperationOutcome.Unknown)
        { throw new InvalidOperationException("Single-grant voice control requires fresh original activated voice input."); }
        return RevokeCoreAsync(preview, RequestOrigin.ActivatedVoice,
            () => !input.Activity!.IsStopped && input.Outcome == HostOperationOutcome.Unknown && eligible(), null, token);
    }

    private Task<HostInteractionDecision> RevokeCoreAsync(ExactGrantInspection preview, RequestOrigin origin,
        Func<bool> eligible, Func<CancellationToken, Task>? authorizeAutomatic, CancellationToken token) =>
        RunCommittedAsync(origin, eligible, async (request, session, currentEligible, admittedToken) =>
        {
            try
            {
                if (authorizeAutomatic is not null) { await authorizeAutomatic(admittedToken).ConfigureAwait(false); }
                var result = await authorization.RevokeExactAsync(request, session.Generation, preview,
                    currentEligible, admittedToken).ConfigureAwait(false);
                try
                {
                    if (!currentEligible()) { throw new IOException("Revocation committed outcome requires explicit current inspection; no late receipt is presented."); }
                    var current = await store.InspectExactGrantAsync(preview.Grant.Id, admittedToken).ConfigureAwait(false);
                    if (result.Grant is { } revoked && (current?.Grant != revoked || !currentEligible()))
                    {
                        throw new IOException("Revocation readback is unavailable or changed; inspect current authority before retrying.");
                    }
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    throw new IOException("Revocation transaction completed but readback or receipt certainty was lost. Inspect authority; no rollback or late success is claimed.", exception);
                }
                return result;
            }
            catch (IOException) { HoldEvidenceUnavailable(); throw; }
            catch (InvalidDataException) { HoldEvidenceUnavailable(); throw; }
        }, result => result.Outcome == HostInteractionOutcome.Revoked ? HostTaskState.Succeeded : HostTaskState.Failed, token);
}