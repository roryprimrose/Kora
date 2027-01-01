using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Core.Storage;

/// <summary>Private consolidated exact-session provider policy authority.</summary>
public interface ISessionProviderProfileStore
{
    /// <summary>Reads validated desired state without admitting a turn or renewing activity.</summary>
    ValueTask<SessionProviderProfile> ReadProviderProfile(HostId<SessionIdentity> session, CancellationToken token);

    /// <summary>Supersedes an ambiguous legacy save with a fresh native choice and independent processing decision.</summary>
    ValueTask<SessionProviderProfile> RecoverProviderProfileAsync(HostRequest request, SessionProviderProfile expected,
        SessionProviderProfileUpdate update, Func<bool> admitted, CancellationToken token) =>
        throw new NotSupportedException("This store cannot supersede an unconfirmed model choice.");

    /// <summary>Commits an exact original-user proposal with requested/terminal audit and control receipt.
    /// A copy additionally requires the exact source observation at every destination commit boundary; it grants no source authority.</summary>
    ValueTask<SessionProviderProfile> CommitProviderProfile(HostRequest request, SessionProviderProfile expected,
        SessionProviderOverrides desired, Func<bool> admitted, CancellationToken token, SessionProviderProfile? source = null) =>
        CommitProviderProfile(request, expected, new SessionProviderProfileUpdate(desired, expected.HostedProcessing),
            admitted, source, token);

    /// <summary>Commits model and processing choices together; a sparse copy preserves destination processing.</summary>
    ValueTask<SessionProviderProfile> CommitProviderProfile(HostRequest request, SessionProviderProfile expected,
        SessionProviderProfileUpdate update, Func<bool> admitted, SessionProviderProfile? source, CancellationToken token);

    /// <summary>Records the host-issued operation kind without changing any authority or commit fence.</summary>
    ValueTask<SessionProviderProfile> CommitProviderProfile(HostRequest request, SessionProviderProfile expected,
        SessionProviderProfileUpdate update, Func<bool> admitted, SessionProviderProfile? source,
        ProviderProfileChangeKind kind, CancellationToken token)
    {
        _ = ProviderProfileChanges.Reason(kind);
        return kind == ProviderProfileChangeKind.UserSelection
            ? CommitProviderProfile(request, expected, update, admitted, source, token)
            : throw new NotSupportedException("This profile writer does not implement classified migration audit.");
    }
}
