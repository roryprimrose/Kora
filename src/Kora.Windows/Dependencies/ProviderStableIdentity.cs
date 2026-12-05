using System.Security.Cryptography;
using System.Text;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Windows.Dependencies;

/// <summary>
/// Deterministic opaque identities for persisted sign-in: the same account keeps the same account ID, an unchanged
/// catalogue keeps the same snapshot revision and an unchanged model keeps the same selection across restart and
/// refresh. Saved choices bind the model (see <see cref="ProviderModelBinding"/>), so only an account change or a
/// change to the chosen model makes them unavailable; schema-1 choices keep the whole-revision rule.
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

    /// <summary>A model selection identity derived from its per-model binding, stable across unrelated catalogue changes.</summary>
    internal static HostId<ModelIdentity> Model(ProviderModelBinding binding)
    {
        var bytes = Hash("model-binding", binding.Digest);
        var value = new Guid(bytes.AsSpan(0, 16));
        return new(value == Guid.Empty ? new Guid(bytes.AsSpan(16, 16)) : value);
    }

    private static byte[] Hash(params string[] parts) =>
        SHA256.HashData(Encoding.UTF8.GetBytes("kora.provider-identity.v1\n" + string.Join('\n', parts.Select(part =>
            part.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + part))));
}