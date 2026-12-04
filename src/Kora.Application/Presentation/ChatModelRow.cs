using Kora.Core.Providers;

namespace Kora.Application.Presentation;

/// <summary>One picker row: a service's app default when Model is null, otherwise one exact advertised model.</summary>
internal sealed record ChatModelRow(ProviderService Service, ProviderCatalogueModel? Model, string Label, string? Notice,
    string Badges, bool IsCurrent, bool Enabled);
