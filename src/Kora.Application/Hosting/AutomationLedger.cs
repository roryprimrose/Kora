using System.Diagnostics;

using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Automations;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

/// <summary>Runs under the scheduler's gate. The control session records decisions, never supplies run authority.</summary>
internal sealed class AutomationLedger(IAutomationStore store, ISessionWorkspaceStore workspace,
    ISessionPermissionStore permissions, HostTaskCoordinator tasks, ISecurityAuditLog audit)
{
    private WorkSessionAuthorization? control;

    public Task<IReadOnlyList<AutomationRecord>> ReadAsync(CancellationToken token) => store.ReadAutomationsAsync(token);

    public Task<AutomationRunStatus> RecoverAsync(AutomationRun run, CancellationToken token) =>
        run.SessionId is { } session ? store.RecoverAutomationRunAsync(session, token)
            : Task.FromResult(AutomationRunStatus.NotSubmitted);

    public async Task CommitAsync(AutomationWrite write, AutomationChange? change, Func<bool> eligible, CancellationToken token)
    {
        write.Validate();
        var origin = change?.Origin ?? RequestOrigin.HostSystem;
        if (!eligible() || (origin == RequestOrigin.HostSystem) != AutomationWrite.IsSystemAction(write.Action))
        { throw new InvalidOperationException("The automation decision is no longer current."); }
        var id = change?.OriginSessionId ?? (await ControlAsync(origin, eligible, token).ConfigureAwait(false)).SessionId;
        var request = new HostRequest(new(Guid.NewGuid()), id, new(Guid.NewGuid()), origin);
        using var activity = Begin(request);
        var policy = await permissions.ReadSessionPermissionAsync(id, token).ConfigureAwait(false);
        var intent = await workspace.RecordControlIntentAsync(request, token).ConfigureAwait(false);
        var requested = new SecurityAuditEvent(request.RequestId.Value, SecurityAuditCategory.SecurityApproval,
            write.Action, SecurityAuditOutcome.Requested, origin switch
            {
                RequestOrigin.LocalUi => SecurityAuditInitiator.TypedCommand,
                RequestOrigin.ActivatedVoice => SecurityAuditInitiator.VoiceCommand,
                _ => SecurityAuditInitiator.System,
            }, write.Id.ToString("D"));
        var recorded = false;
        try
        {
            audit.Write(requested);
            recorded = true;
            await store.CommitAutomationAsync(request, policy, write, eligible, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            await tasks.RecordOutcomeAsync(intent, HostTaskState.Cancelled, CancellationToken.None).ConfigureAwait(false);
            if (recorded) { audit.Write(requested.WithOutcome(SecurityAuditOutcome.Cancelled)); }
            throw;
        }
        catch
        {
            activity.Complete(HostOperationOutcome.Unknown);
            await tasks.RecordOutcomeAsync(intent, HostTaskState.Unknown, CancellationToken.None).ConfigureAwait(false);
            if (recorded) { audit.Write(requested.WithOutcome(SecurityAuditOutcome.Unknown)); }
            throw;
        }
        await tasks.RecordOutcomeAsync(intent, HostTaskState.Succeeded, CancellationToken.None).ConfigureAwait(false);
        audit.Write(requested.WithOutcome(SecurityAuditOutcome.Succeeded));
        activity.Complete(HostOperationOutcome.Completed);
    }

    private async ValueTask<WorkSessionAuthorization> ControlAsync(RequestOrigin origin, Func<bool> eligible, CancellationToken token)
    {
        if (control is null && workspace is IControlSessionLookup lookup)
        {
            control = await lookup.FindControlSessionAsync(AutomationWrite.ControlSessionAction, token).ConfigureAwait(false);
        }
        if (control is not null) { return control; }
        var request = HostRequest.Create(origin);
        using var activity = Begin(request);
        var intent = await workspace.RecordControlIntentAsync(request, token).ConfigureAwait(false);
        WorkSessionAuthorization session;
        try { session = await store.CreateAutomationControlAsync(request, eligible, token).ConfigureAwait(false); }
        catch
        {
            activity.Complete(HostOperationOutcome.Unknown);
            await tasks.RecordOutcomeAsync(intent, HostTaskState.Unknown, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        await tasks.RecordOutcomeAsync(intent, HostTaskState.Succeeded, CancellationToken.None).ConfigureAwait(false);
        activity.Complete(HostOperationOutcome.Completed);
        control = session;
        return control;
    }

    private static HostActivity Begin(HostRequest request) => HostActivity.BeginRoot(request,
        HostActivityLayer.Application, HostOperation.Request,
        HostActivity.Current?.Activity is { } activity ? [new ActivityLink(activity.Context)] : []);
}
