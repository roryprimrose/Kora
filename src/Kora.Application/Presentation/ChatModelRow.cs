using Kora.Core.Providers;
using Kora.Application.Configuration;

namespace Kora.Application.Presentation;

/// <summary>
/// One picker row: a provider's starting model for this chat when Model and PinnedId are null, one exact advertised model, or a pinned
/// ID that the current catalogue doesn't offer (shown unavailable, never substituted). Unavailable gives the reason a
/// listed row is disabled for this chat.
/// </summary>
public sealed record ChatModelRow(ProviderService Service, ProviderCatalogueModel? Model, string Label, string? Notice,
    string Badges, bool IsCurrent, bool Enabled, bool IsPinned = false, ProviderChoiceId? PinnedId = null, bool CanPin = false,
    string? Unavailable = null)
{
    /// <summary>Settings display provenance only; activation revalidates it through the app configuration owner.</summary>
    public ProviderSelectionSnapshot? SettingsSnapshot { get; init; }

    /// <summary>The exact model ID a pin toggle changes; null for a starting-model row.</summary>
    public ProviderChoiceId? PinTarget => Model?.Id ?? PinnedId;
    public bool SameIdentity(ChatModelRow other) => Service == other.Service && PinTarget == other.PinTarget
        && Model?.Binding == other.Model?.Binding
        && SettingsSnapshot?.Observation.For(Service).Account == other.SettingsSnapshot?.Observation.For(other.Service).Account;
    public string PinLabel => (IsPinned ? "Unpin " : "Pin ") + Label
        + (SettingsSnapshot is null ? string.Empty : " on " + SettingsText.Service(Service));

    /// <summary>
    /// The row's accessible name: everything the row shows (label, badges such as cost, Current or Unavailable, and the
    /// provider notice) plus why it can't be chosen, so screen readers hear what sighted users see.
    /// </summary>
    public string AccessibleName => string.Join(", ", new[] { Label, Badges.Replace(" · ", ", ", StringComparison.Ordinal), Notice, Unavailable }
        .Where(part => !string.IsNullOrEmpty(part)));

    /// <summary>The detail view is offered only for a listed model this chat can choose.</summary>
    public bool CanShowDetails => Model is not null && Enabled;
}
