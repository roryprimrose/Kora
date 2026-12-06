using System.Security.Principal;

namespace Kora.Windows.Artifacts;

// Files in the user's profile may be owned by the user, or by Administrators or SYSTEM when an elevated
// app (for example VS Code run as administrator) rewrote them. Those principals already control the profile,
// so trusting them adds no new authority; files owned by any other account are refused.
internal static class ProfileFileOwner
{
    internal static bool IsTrusted(SecurityIdentifier? owner, SecurityIdentifier? user) =>
        owner is not null && user is not null && (user.Equals(owner)
            || owner.IsWellKnown(WellKnownSidType.LocalSystemSid)
            || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid));
}
