using Kora.Windows.Credentials;

namespace Kora.Windows.IntegrationTests.Credentials;

/// <summary>Keeps composed desktop tests away from the developer's real Windows Credential Manager entries.</summary>
internal sealed class IsolatedCredentialStore : IProviderCredentialStore
{
    private readonly Dictionary<ProviderCredentialSlot, ProviderCredentialRecord> saved = [];

    public ProviderCredentialRecord? Read(ProviderCredentialSlot slot) => saved.GetValueOrDefault(slot);

    public void Write(ProviderCredentialSlot slot, ProviderCredentialRecord record) => saved[slot] = record;

    public bool Delete(ProviderCredentialSlot slot) => saved.Remove(slot);
}
