using Kora.Core.Hosting;
using Kora.Core.Configuration;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.Configuration;

public sealed partial class SessionProviderProfileConfigurationService
{
    private SessionProviderOverrides? PlanLegacyThinking(SessionProviderDraft draft, ProviderCatalogueObservation current)
    {
        if (draft.Saved.Held || draft.Saved.Desired.Binding is not { } previous
            || appConfiguration.PlanLegacyThinking(previous, current) is not { } upgraded)
        { return null; }
        var desired = draft.Saved.Desired;
        var changed = new SessionProviderOverrides(desired.Service, desired.Model,
            desired.Reasoning is null ? null : upgraded.Reasoning, desired.Context, upgraded);
        var effective = changed.ResolveDesired(draft.App);
        return effective is not null && ProviderProfileRules.Resolve(effective, current.For(effective.Service), time.GetUtcNow()) is not null
            ? changed : null;
    }

    /// <summary>Upgrades only an issued visible native draft whose exact legacy binding is still proven.</summary>
    public Task<SessionProviderProfile?> UpgradeLegacyThinkingAsync(SessionProviderDraft draft, Func<bool> visibleNativeHost,
        CancellationToken token)
    {
        if (draft.Origin != RequestOrigin.LocalUi || !visibleNativeHost() || !draft.RemainsAdmitted())
        { throw new InvalidOperationException("Session thinking migration requires the current visible private native host."); }
        var desired = PlanLegacyThinking(draft, CatalogueRefresh?.Get().Observation ?? draft.Observation);
        return desired is null ? Task.FromResult<SessionProviderProfile?>(null) : UpgradeAsync();

        async Task<SessionProviderProfile?> UpgradeAsync() =>
            await Confirm(Issue(draft, desired, null, kind: ProviderProfileChangeKind.LegacyOllamaThinkingDefaultV1),
                RequestOrigin.LocalUi, visibleNativeHost, token).ConfigureAwait(false);
    }

    /// <summary>Plans a session-only initial choice; an existing model or session override is never replaced.</summary>
    public SessionProviderOverrides? PlanInitialPick(SessionProviderDraft draft, ModelExecutionSettings execution)
    {
        ArgumentNullException.ThrowIfNull(execution);
        if (draft.Saved.Held || draft.Saved.Desired is not { Service: null, Binding: null }
            || draft.Availability is not (ProviderSelectionAvailability.ServiceUnset or ProviderSelectionAvailability.NoSavedChoice))
        { return null; }
        ProviderService[] services = draft.EffectiveService == ProviderService.Unset
            ? [ProviderService.Local, ProviderService.Copilot, ProviderService.Claude, ProviderService.Codex]
            : [draft.EffectiveService];
        bool HasSavedChoice(ProviderService service) => draft.App.For(service) is not null;
        foreach (var service in services.OrderByDescending(HasSavedChoice))
        {
            if (service == ProviderService.Local ? !execution.LocalModelsEnabled : !execution.HostedModelsEnabled || draft.OnDeviceOnly)
            { continue; }
            if (draft.App.For(service) is not null)
            {
                if (PlanPick(draft, new(service)).Desired is { } saved) { return saved; }
                continue;
            }
            var current = draft.Observation.For(service);
            if (!current.IsCurrent(time.GetUtcNow())) { continue; }
            foreach (var model in current.Models.OrderBy(model => model.Id.Value, StringComparer.Ordinal))
            {
                var reasoning = ProviderProfileRules.Prefill(model.Reasoning, null)
                    ?? model.Reasoning.OrderBy(option => option.Id.Value, StringComparer.Ordinal).First();
                var context = ProviderProfileRules.Prefill(model.Context, null)
                    ?? model.Context.OrderBy(option => option.Id.Value, StringComparer.Ordinal).First();
                if (PlanPick(draft, new(service, model.Id, reasoning.Id, context.Id)).Desired is { } desired) { return desired; }
            }
        }
        return null;
    }

    /// <summary>
    /// Plans a composer pick without substitution: an explicit option must be advertised, the current same-service
    /// option is kept only when the new model advertises the same exact ID, and otherwise the only option or the
    /// service's provider default is filled in. A control with neither needs an explicit choice in the detail view.
    /// </summary>
    public SessionModelPickPlan PlanPick(SessionProviderDraft draft, SessionModelPick pick)
        => PlanPick(draft, pick, false);

    /// <summary>Plans an explicit original-user pick; expanded processing still requires a separately issued review.</summary>
    public SessionModelPickPlan PlanManualPick(SessionProviderDraft draft, SessionModelPick pick)
        => PlanPick(draft, pick, draft.CanAuthorizeHostedProcessing);

    private SessionModelPickPlan PlanPick(SessionProviderDraft draft, SessionModelPick pick, bool mayReviewHosted)
    {
        var now = time.GetUtcNow();
        if (draft.OnDeviceOnly && IsHosted(pick.Service) && !mayReviewHosted) { return new(null, ProviderSelectionAvailability.OnDeviceOnly); }
        if (pick.Model is not { } modelId)
        {
            var serviceOnly = new SessionProviderOverrides(pick.Service);
            var availability = serviceOnly.Explain(draft.App, draft.Observation, now);
            return new(availability == ProviderSelectionAvailability.Available ? serviceOnly : null, availability);
        }
        var listable = ProviderProfileRules.Explain(pick.Service, null, draft.Observation, now);
        if (listable != ProviderSelectionAvailability.NoSavedChoice) { return new(null, listable); }
        var current = draft.Observation.For(pick.Service);
        if (current.Models.SingleOrDefault(item => item.Id == modelId) is not { } model)
        { return new(null, ProviderSelectionAvailability.ModelNotOffered); }
        var retained = draft.Effective is { } effective && effective.Service == pick.Service ? effective : null;
        var reasoning = Choose(model.Reasoning, pick.Reasoning, retained?.Reasoning);
        var context = Choose(model.Context, pick.Context, retained?.Context);
        if (reasoning.Rejected || context.Rejected) { return new(null, ProviderSelectionAvailability.OptionNotOffered); }
        if (reasoning.Option is null || context.Option is null) { return new(null, ProviderSelectionAvailability.Available, model); }
        // A listable catalogue is current and account-bound, so this exact choice resolves and binds its model.
        var binding = ProviderProfileRules.Bind(
            new(pick.Service, current.Account!, current.Revision, model.Id, reasoning.Option.Id, context.Option.Id), current, now)!;
        return new(new(pick.Service, model.Id, reasoning.Option.Id, context.Option.Id, binding), ProviderSelectionAvailability.Available);
    }

    /// <summary>
    /// Applies an original native composer pick immediately through the audited session writer. Voice, typed and
    /// model-proposed changes keep their review and separate confirmation.
    /// </summary>
    public async Task<SessionProviderProfile> ApplyNativeAsync(SessionProviderDraft draft, SessionProviderOverrides desired,
        Func<bool> eligible, CancellationToken token)
    {
        if (draft.Origin != RequestOrigin.LocalUi)
        { throw new InvalidOperationException("Only a native composer pick applies directly; voice and typed changes are reviewed and confirmed."); }
        var session = draft.Saved.Session.SessionId;
        if (RequiresHostedProcessingReview(draft, desired) || !ModeAllows(session, desired, draft.Saved.HostedProcessing))
        {
            Discard(draft);
            throw new InvalidOperationException("This session uses on-device models only, so an online service wasn't chosen.");
        }
        return await Confirm(Issue(draft, desired, null), RequestOrigin.LocalUi,
            () => eligible() && ModeAllows(session, desired, draft.Saved.HostedProcessing), token)
            .ConfigureAwait(false);
    }

    /// <summary>Issues a reviewed proposal for a planned pick; it still needs separate confirmation.</summary>
    public SessionProviderProposal ReviewPick(SessionProviderDraft draft, SessionProviderOverrides desired)
    {
        if (!RequiresHostedProcessingReview(draft, desired)) { return Issue(draft, desired, null); }
        if (!draft.CanAuthorizeHostedProcessing || modes?.CanAuthorizeHostedProcessing(draft.Saved.Session.SessionId) != true
            || desired.ResolveDesired(draft.App) is not { } tuple
            || ProviderProfileRules.Resolve(tuple, draft.Observation.For(tuple.Service), time.GetUtcNow()) is null)
        { throw new InvalidOperationException("The exact online model or chat processing review is no longer available."); }
        return Issue(draft, desired, null, hostedProcessing: SessionHostedProcessingAuthorization.AllowEligibleHistory);
    }

    public static bool RequiresHostedProcessingReview(SessionProviderDraft draft, SessionProviderOverrides desired) =>
        IsHosted(desired.Service)
        && draft.Mode is Kora.Core.Dependencies.ModelProviderMode.LocalOnly or Kora.Core.Dependencies.ModelProviderMode.LocalFirst;

    private static (ProviderProfileOption? Option, bool Rejected) Choose(IReadOnlyList<ProviderProfileOption> options,
        ProviderChoiceId? chosen, ProviderChoiceId? retained)
    {
        if (chosen is not null)
        {
            var exact = options.SingleOrDefault(option => option.Id == chosen);
            return (exact, exact is null);
        }
        return (ProviderProfileRules.Prefill(options, retained), false);
    }
}
