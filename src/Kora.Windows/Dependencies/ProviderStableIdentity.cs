using System.Security.Cryptography;
using System.Text;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Windows.Dependencies;

/// <summary>
/// Deterministic opaque identities for persisted sign-in: the same account and unchanged catalogue keep the same
/// account ID, catalogue revision and model selections across restart and refresh, so saved choices keep resolving.
/// Any real account or catalogue change produces different identities and saved tuples become unavailable.
/// </summary>
internal static class ProviderStableIdentity
{
    internal static ProviderAccountId Account(ProviderService service, string subject) =>
        new(service.ToString().ToLowerInvariant() + "." + Convert.ToHexStringLower(Hash("account", service.ToString(), subject))[..32]);

    internal static HostRevision Revision(ProviderAccountId account, string canonicalCatalogue)
    {
        var value = BitConverter.ToInt64(Hash("revision", account.Value, canonicalCatalogue), 0) & long.MaxValue;
        return new(value == 0 ? 1 : value);
    }

    internal static HostId<ModelIdentity> Model(HostRevision revision, string model)
    {
        var bytes = Hash("model", revision.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), model);
        var value = new Guid(bytes.AsSpan(0, 16));
        return new(value == Guid.Empty ? new Guid(bytes.AsSpan(16, 16)) : value);
    }

    private static byte[] Hash(params string[] parts) =>
        SHA256.HashData(Encoding.UTF8.GetBytes("kora.provider-identity.v1\n" + string.Join('\n', parts.Select(part =>
            part.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + part))));
}
