using Kora.Core.Providers;

namespace Kora.Core.Tools;

/// <summary>The turn's own chat: saved sparse fields, the effective tuple and why it does or does not resolve.</summary>
public sealed record SessionModelObservation(SessionProviderOverrides Saved, ProviderService EffectiveService,
    ProviderProfileTuple? Effective, SessionModelLabels? Labels, ProviderProfileTuple? AppTuple,
    ProviderSelectionAvailability Availability)
{
    public bool ServiceInherited => Saved.Service is null;
    public bool ModelInherited => Saved.Model is null;
    public bool ReasoningInherited => Saved.Reasoning is null;
    public bool ContextInherited => Saved.Context is null;
}
