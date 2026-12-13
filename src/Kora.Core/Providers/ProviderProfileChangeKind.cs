namespace Kora.Core.Providers;

/// <summary>Audit classification only; it never supplies profile, source or mutation authority.</summary>
public enum ProviderProfileChangeKind
{
    UserSelection,
    LegacyOllamaThinkingDefaultV1,
}
