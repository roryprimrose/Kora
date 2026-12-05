using Kora.Core.Dependencies;

namespace Kora.Core.Providers;

public sealed class ProviderCatalogueModel
{
    public ProviderCatalogueModel(ProviderChoiceId id, string label, ModelProviderSelection selection,
        IReadOnlyList<ProviderProfileOption> reasoning, IReadOnlyList<ProviderProfileOption> context,
        string? notice = null, decimal? costMultiplier = null)
    {
        Id = id;
        Label = label;
        Selection = selection;
        Reasoning = Array.AsReadOnly(reasoning.ToArray());
        Context = Array.AsReadOnly(context.ToArray());
        Notice = notice;
        CostMultiplier = costMultiplier;
    }

    public ProviderChoiceId Id { get; }
    public string Label { get; }
    public ModelProviderSelection Selection { get; }
    public IReadOnlyList<ProviderProfileOption> Reasoning { get; }
    public IReadOnlyList<ProviderProfileOption> Context { get; }

    /// <summary>Inert provider-published advisory, such as an upcoming retirement; display-only and never selection authority.</summary>
    public string? Notice { get; }

    /// <summary>Provider-reported billing multiplier relative to its base rate; display-only.</summary>
    public decimal? CostMultiplier { get; }
}
