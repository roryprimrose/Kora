namespace Kora.Core.Providers;

public static class ProviderProfileChanges
{
    public static string? Reason(ProviderProfileChangeKind kind) => kind switch
    {
        ProviderProfileChangeKind.UserSelection => null,
        ProviderProfileChangeKind.LegacyOllamaThinkingDefaultV1 => "legacy-ollama-thinking-default-v1",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
