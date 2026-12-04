using Kora.Core.Providers;

namespace Kora.Application.Configuration;

/// <summary>Ready to apply (Desired), needs explicit options (Detail), or refused with Availability.</summary>
public sealed record SessionModelPickPlan(SessionProviderOverrides? Desired, ProviderSelectionAvailability Availability,
    ProviderCatalogueModel? Detail = null);
