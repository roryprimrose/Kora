using Kora.Core.Providers;
using Kora.Core.Tools;

namespace Kora.Tools.Providers;

/// <summary>
/// Turns a host-planned sparse chat policy into one inert proposal. The plan must reproduce the exact proposed
/// service, model, options, account and binding; a stale or substituted plan is refused, never rebound.
/// </summary>
public sealed class ProviderSessionPropose
{
    internal SessionModelProposal Execute(SessionModelProposalInput input, SessionProviderOverrides planned,
        ProviderProfilePreferences app, ProviderCatalogueObservation observation, DateTimeOffset now, Guid id, DateTimeOffset expiresAt)
    {
        var availability = planned.Explain(app, observation, now);
        var effective = availability == ProviderSelectionAvailability.Available ? planned.ResolveDesired(app) : null;
        var proposal = new SessionModelProposal(id, planned, effective, ProviderSessionGet.Labels(observation, effective),
            availability, expiresAt);
        if (!ProviderSettingsTools.MatchesSessionProposal(proposal, input))
        { throw new InvalidOperationException("The proposed chat model is not the exact current choice. Nothing was suggested or substituted."); }
        return proposal;
    }
}
