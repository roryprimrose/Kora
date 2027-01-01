using Kora.Core.Hosting;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.Configuration;

public sealed class SessionProviderDraft
{
    internal SessionProviderDraft(SessionProviderProfile saved, ProviderProfilePreferences app, ProviderCatalogueObservation observation,
        ProviderProfileTuple? effective, RequestOrigin origin, Func<bool> remainsAdmitted, long appRevision,
        ProviderSelectionAvailability availability, DateTimeOffset observedAt, bool onDeviceOnly = false,
        ModelProviderMode mode = ModelProviderMode.HostedPreferred, bool canAuthorizeHostedProcessing = false)
    {
        Saved = saved;
        App = app;
        Observation = observation;
        Effective = effective;
        Origin = origin;
        RemainsAdmitted = remainsAdmitted;
        AppRevision = appRevision;
        Availability = availability;
        ObservedAt = observedAt;
        OnDeviceOnly = onDeviceOnly;
        Mode = mode;
        CanAuthorizeHostedProcessing = canAuthorizeHostedProcessing;
    }
    public SessionProviderProfile Saved { get; }
    public ProviderProfilePreferences App { get; }
    public ProviderCatalogueObservation Observation { get; }
    public ProviderProfileTuple? Effective { get; }

    /// <summary>Why the effective choice resolves or not at inspection; a held policy outcome takes precedence.</summary>
    public ProviderSelectionAvailability Availability { get; }

    /// <summary>The single instant at which this draft's availability was evaluated.</summary>
    public DateTimeOffset ObservedAt { get; }

    /// <summary>True when current processing is on-device only; a separately admitted review may lift a seeded default.</summary>
    public bool OnDeviceOnly { get; }
    public ModelProviderMode Mode { get; }
    public bool CanAuthorizeHostedProcessing { get; }
    public ProviderService EffectiveService => Saved.Desired.EffectiveService(App);
    public ProviderCapabilityCatalogue? Catalogue => ProviderProfileRules.ActiveServices.Contains(EffectiveService) ? Observation.For(EffectiveService) : null;
    public string Status => Saved is { Held: true, RequiresFreshPick: true }
        ? "Unavailable: an earlier model change couldn't be confirmed. The saved choice is kept as data only; choose a model in the picker. No automatic retry or reset."
        : Saved.Held ? "Unavailable: policy outcome held. Inspect durable audit/control receipts; no automatic retry or reset."
        : Effective is null ? "Unavailable: desired sparse choices retained; no complete current account-bound tuple. Authentication and providers are not composed."
        : "Exact catalogue tuple resolved only; qualification, authentication, egress and context envelopes remain independent closed gates.";
    internal RequestOrigin Origin { get; }
    internal Func<bool> RemainsAdmitted { get; }
    internal long AppRevision { get; }
}
