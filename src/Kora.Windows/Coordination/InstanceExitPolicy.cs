using Kora.Core.Coordination;

namespace Kora.Windows.Coordination;

internal static class InstanceExitPolicy
{
    internal static void RequireRequest(InstanceMessage request, InstanceProcessIdentity owner, InstanceProcessIdentity caller)
    {
        if (request.Version != InstanceProtocol.Version || request.Kind is not "Exit"
            || request.Epoch != Guid.Empty || request.Transaction != Guid.Empty
            || request.Ticket.Length != 0 || request.Detail.Length != 0)
        {
            throw new InvalidDataException("Exit accepts no launch, task or ownership-transfer payload.");
        }
        if (!string.Equals(owner.UserSid, caller.UserSid, StringComparison.Ordinal)
            || owner.SessionId != caller.SessionId)
        {
            throw new InvalidOperationException("Exit requires the same interactive user session.");
        }
        if (!IsSamePinnedDeployment(owner.Build, caller.Build))
        {
            throw new InstanceExitRefusedException(InstanceExitRefusal.DifferentDeployment);
        }
    }

    // The owner keeps every file of its startup closure open without write/delete sharing, so the same
    // canonical executable and folder still run that exact closure. The whole-folder digest also counts
    // unreferenced files added later, such as a build attempted while Kora runs; those must not block Exit.
    private static bool IsSamePinnedDeployment(InstanceBuildIdentity owner, InstanceBuildIdentity caller) =>
        owner.HasValidContentDigest && caller.HasValidContentDigest && owner.IsDebug == caller.IsDebug
        && string.Equals(owner.Version, caller.Version, StringComparison.Ordinal)
        && string.Equals(owner.BuildId, caller.BuildId, StringComparison.Ordinal)
        && string.Equals(owner.ExecutablePath, caller.ExecutablePath, StringComparison.OrdinalIgnoreCase)
        && string.Equals(owner.DeploymentIdentity, caller.DeploymentIdentity, StringComparison.OrdinalIgnoreCase);
}
