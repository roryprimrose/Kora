namespace Kora.Core.Automations;

/// <summary>Shared, reviewed original-user automation operations.</summary>
public interface IAutomationService
{
    event EventHandler? Changed;
    Task<IReadOnlyList<AutomationEntry>> ListAsync(CancellationToken cancellationToken);
    Task<AutomationResult> ApplyAsync(AutomationChange change, CancellationToken cancellationToken);
}
