using Kora.Core.Dependencies;

namespace Kora.Core.Providers;

public sealed class ProviderCatalogueModel
{
    public ProviderCatalogueModel(ProviderChoiceId id, string label, ModelProviderSelection selection,
        IReadOnlyList<ProviderProfileOption> reasoning, IReadOnlyList<ProviderProfileOption> context,
        ProviderModelBinding binding, string? notice = null, decimal? costMultiplier = null)
    {
        Id = id;
        Label = label;
        Selection = selection;
        Reasoning = Array.AsReadOnly(reasoning.ToArray());
        Context = Array.AsReadOnly(context.ToArray());
        Binding = binding;
        Notice = notice;
        CostMultiplier = costMultiplier;
    }

    public ProviderChoiceId Id { get; }
    public string Label { get; }
    public ModelProviderSelection Selection { get; }
    public IReadOnlyList<ProviderProfileOption> Reasoning { get; }
    public IReadOnlyList<ProviderProfileOption> Context { get; }

    /// <summary>The adapter's per-model binding; saved choices for this model stay valid while it is unchanged.</summary>
    public ProviderModelBinding Binding { get; }

    /// <summary>Inert provider-published advisory, such as an upcoming retirement; display-only and never selection authority.</summary>
    public string? Notice { get; }

    /// <summary>Provider-reported billing multiplier relative to its base rate; display-only.</summary>
    public decimal? CostMultiplier { get; }

    /// <summary>Provider-published release time, when known. Used only to order model choices.</summary>
    public DateTimeOffset? ReleasedAt { get; init; }

    /// <summary>Listed after active models, but still selectable.</summary>
    public bool IsDeprecated { get; init; }

    /// <summary>Assistive technology reads the selected item's text, so it must be the visible label.</summary>
    public override string ToString() => Label;
}
