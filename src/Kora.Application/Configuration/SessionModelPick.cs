using Kora.Core.Providers;

namespace Kora.Application.Configuration;

/// <summary>A native composer pick: a service's app default when Model is null, or one exact advertised model.</summary>
public sealed record SessionModelPick(ProviderService Service, ProviderChoiceId? Model = null,
    ProviderChoiceId? Reasoning = null, ProviderChoiceId? Context = null);
