using Kora.Core.Providers;

namespace Kora.Application.Presentation;

/// <summary>
/// One picker row: a service's app default when Model and PinnedId are null, one exact advertised model, or a pinned
/// ID that the current catalogue doesn't offer (shown unavailable, never substituted).
/// </summary>
public sealed record ChatModelRow(ProviderService Service, ProviderCatalogueModel? Model, string Label, string? Notice,
    string Badges, bool IsCurrent, bool Enabled, bool IsPinned = false, ProviderChoiceId? PinnedId = null, bool CanPin = false)
{
    /// <summary>The exact model ID a pin toggle changes; null for an app-default row.</summary>
    public ProviderChoiceId? PinTarget => Model?.Id ?? PinnedId;
    public string PinLabel => (IsPinned ? "Unpin " : "Pin ") + Label;
}
