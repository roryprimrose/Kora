using Kora.Core.Providers;

namespace Kora.Application.Presentation;

/// <summary>
/// One picker row: a service's app default when Model and PinnedId are null, one exact advertised model, or a pinned
/// ID that the current catalogue doesn't offer (shown unavailable, never substituted). Unavailable gives the reason a
/// listed row is disabled for this chat.
/// </summary>
public sealed record ChatModelRow(ProviderService Service, ProviderCatalogueModel? Model, string Label, string? Notice,
    string Badges, bool IsCurrent, bool Enabled, bool IsPinned = false, ProviderChoiceId? PinnedId = null, bool CanPin = false,
    string? Unavailable = null)
{
    /// <summary>The exact model ID a pin toggle changes; null for an app-default row.</summary>
    public ProviderChoiceId? PinTarget => Model?.Id ?? PinnedId;
    public string PinLabel => (IsPinned ? "Unpin " : "Pin ") + Label;

    /// <summary>
    /// The row's accessible name: everything the row shows (label, badges such as cost, Current or Unavailable, and the
    /// provider notice) plus why it can't be chosen, so screen readers hear what sighted users see.
    /// </summary>
    public string AccessibleName => string.Join(", ", new[] { Label, Badges.Replace(" · ", ", ", StringComparison.Ordinal), Notice, Unavailable }
        .Where(part => !string.IsNullOrEmpty(part)));

    /// <summary>The detail view is offered only for a listed model this chat can choose.</summary>
    public bool CanShowDetails => Model is not null && Enabled;
}
