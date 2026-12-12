namespace Kora.Core.Storage;

/// <summary>Original-user processing choice for one chat, not runtime or tool authority.</summary>
public enum SessionHostedProcessingAuthorization
{
    ExistingSessionMode = 0,
    AllowEligibleHistory = 1,
}
