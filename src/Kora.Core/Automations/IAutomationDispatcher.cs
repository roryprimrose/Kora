using Kora.Core.Hosting;

namespace Kora.Core.Automations;

/// <summary>Executes only an already-claimed occurrence; the result includes physical quiescence.</summary>
public interface IAutomationDispatcher
{
    /// <summary>Bind the fresh session before submission. A continuing block reuses the first issue instead.</summary>
    Task<AutomationDispatchResult> DispatchAsync(AutomationDispatch request,
        Func<HostId<SessionIdentity>, CancellationToken, Task> bindSessionAsync, CancellationToken cancellationToken);
}
