using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Hosting;

namespace Kora.Core.Automations;

/// <summary>Private definitions and claims; all writes require committed host intent and typed audit.</summary>
public interface IAutomationStore
{
    ValueTask<WorkSessionAuthorization> CreateAutomationControlAsync(HostRequest request, Func<bool> admitted,
        CancellationToken token);
    Task<IReadOnlyList<AutomationRecord>> ReadAutomationsAsync(CancellationToken token);
    Task<AutomationRunStatus> RecoverAutomationRunAsync(HostId<SessionIdentity> session, CancellationToken token);
    ValueTask CommitAutomationAsync(HostRequest request, SessionPermissionPolicy expected, AutomationWrite write,
        Func<bool> admitted, CancellationToken token);
}
