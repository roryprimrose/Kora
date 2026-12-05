namespace Kora.Windows.Credentials;

/// <summary>
/// The only owner of persisted provider sign-in secrets. Implementations use OS-protected per-user storage, never
/// SQLite, preferences, logs or audit content.
/// </summary>
public interface IProviderCredentialStore
{
    /// <summary>Returns <see langword="null"/> when nothing is saved; throws <see cref="InvalidDataException"/> for malformed saved data.</summary>
    ProviderCredentialRecord? Read(ProviderCredentialSlot slot);

    /// <summary>Atomically replaces the slot's saved sign-in.</summary>
    void Write(ProviderCredentialSlot slot, ProviderCredentialRecord record);

    /// <summary>Deletes the slot's saved sign-in; returns <see langword="false"/> when nothing was saved.</summary>
    bool Delete(ProviderCredentialSlot slot);
}
