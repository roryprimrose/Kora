namespace Kora.Core.Storage;

/// <summary>Host-projected naming provenance, never caller authority.</summary>
public enum SessionNameSource
{
    Protected,
    AutomaticPlaceholder,
    FirstPrompt,
    Model,
}
