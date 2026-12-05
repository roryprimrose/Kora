using Kora.Core.Providers;
using Kora.Core.Tools;

namespace Kora.Tools.Providers;

/// <summary>Projects the turn's own chat model state; the caller supplies the host's single availability verdict.</summary>
public sealed class ProviderSessionGet
{
    internal SessionModelObservation Execute(SessionProviderOverrides saved, ProviderProfilePreferences app,
        ProviderCatalogueObservation observation, ProviderSelectionAvailability availability, ProviderProfileTuple? effective)
    {
        if ((availability == ProviderSelectionAvailability.Available) != (effective is not null))
        { throw new InvalidOperationException("The effective chat model and its availability disagree. Nothing was disclosed."); }
        var service = saved.EffectiveService(app);
        return new(saved, service, effective, Labels(observation, effective),
            service == ProviderService.Unset ? null : app.For(service), availability);
    }

    internal static SessionModelLabels? Labels(ProviderCatalogueObservation observation, ProviderProfileTuple? tuple)
    {
        if (tuple is null) { return null; }
        var model = observation.For(tuple.Service).Models.Single(item => item.Id == tuple.Model);
        return new(model.Label, model.Reasoning.Single(option => option.Id == tuple.Reasoning).Label,
            model.Context.Single(option => option.Id == tuple.Context).Label);
    }
}
