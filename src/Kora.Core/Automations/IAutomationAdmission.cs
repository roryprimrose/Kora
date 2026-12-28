namespace Kora.Core.Automations;

/// <summary>Live desktop ownership and session state. This gate cannot authorize any effect of a prompt.</summary>
public interface IAutomationAdmission
{
    /// <summary>Changes with desktop ownership, not lock state or microphone privacy.</summary>
    long OwnerRevision => 0;
    bool CanDispatch { get; }
    bool CanManage { get; }
    Task<bool> WaitForManagementAsync(CancellationToken token) => Task.FromResult(CanManage);
}
