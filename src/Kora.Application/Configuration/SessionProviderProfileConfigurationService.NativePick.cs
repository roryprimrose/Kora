using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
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
        var proposal = desired.Service is null && desired.Binding is null ? Reset(draft) : Issue(draft, desired, null);
        return await Confirm(proposal, RequestOrigin.LocalUi,
            () => eligible() && ModeAllows(session, desired, draft.Saved.HostedProcessing), token)
            .ConfigureAwait(false);
    }

    /// <summary>True when this draft holds an ambiguous legacy choice that only a fresh native pick can supersede.</summary>
    public static bool RequiresFreshPick(SessionProviderDraft draft) => draft.Saved is { Held: true, RequiresFreshPick: true };

    /// <summary>
    /// Supersedes an ambiguous legacy choice with an explicit, complete native composer pick. The unconfirmed choice
    /// grants nothing: like any online pick, an online pick in a chat that doesn't already allow online models records
    /// a fresh history decision made by this pick alone, judged from the chat's own mode. Every other pick keeps the
    /// chat's existing processing mode. Nothing is reset, retried or substituted.
    /// </summary>
    public async Task<SessionProviderProfile> RecoverNativeAsync(SessionProviderDraft draft, SessionProviderOverrides desired,
        Func<bool> eligible, CancellationToken token)
    {
        var session = draft.Saved.Session.SessionId;
        var fresh = RecoveryAllowsHistory(draft, desired);
        var processing = fresh ? SessionHostedProcessingAuthorization.AllowEligibleHistory
            : SessionHostedProcessingAuthorization.ExistingSessionMode;
        lock (gate)
        {
            if (draft.Origin != RequestOrigin.LocalUi || !RequiresFreshPick(draft) || applying || !drafts.Contains(draft)
                || !draft.RemainsAdmitted() || !draft.Saved.Session.IsActive || !IsCompleteChoice(desired)
                // A complete choice names an active service, so a fresh history decision is always for Copilot or Claude.
                // Without a mode source this service's drafts are HostedPreferred, so a fresh decision implies one.
                || fresh && !modes!.CanAuthorizeHostedProcessing(session)
                || !ModeAllows(session, desired, processing)
                || desired.Service == ProviderService.Local && draft.Observation.Installation != LocalProviderInstallation.Installed
                || ProviderProfileRules.Resolve(desired.Binding!, draft.Observation.For(desired.Binding!.Service), time.GetUtcNow()) is null)
            {
                drafts.Remove(draft);
                throw new InvalidOperationException("Choose a specific available model from this chat's model picker. Nothing was changed.");
            }
            applying = true;
        }
        try
        {
            return await workspace.ProviderProfileControl(session, RequestOrigin.LocalUi, eligible, async (request, admitted) =>
            {
                using var activity = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Policy);
                try
                {
                    var destination = await store.ReadProviderProfile(request.SessionId, token).ConfigureAwait(false);
                    if (!SameHeldProfile(draft.Saved, destination))
                    { throw new InvalidOperationException("This chat's saved model choice changed; check it again."); }
                    bool Live()
                    {
                        lock (gate)
                        {
                            if (!drafts.Contains(draft)) { return false; }
                        }
                        var latest = CatalogueRefresh?.Get().Observation ?? draft.Observation;
                        return admitted() && eligible() && draft.RemainsAdmitted() && !token.IsCancellationRequested
                            && ModeAllows(session, desired, processing)
                            && ProviderProfileRules.Resolve(desired.Binding!, latest.For(desired.Binding!.Service), time.GetUtcNow()) is not null
                            && (desired.Service != ProviderService.Local || latest.Installation == LocalProviderInstallation.Installed)
                            && (!fresh || modes?.CanAuthorizeHostedProcessing(request.SessionId) == true);
                    }
                    if (!Live()) { throw new InvalidOperationException("The model list, account or chat access changed; nothing was substituted."); }
                    var result = await store.RecoverProviderProfileAsync(request, draft.Saved,
                        new SessionProviderProfileUpdate(desired, processing), Live, token).ConfigureAwait(false);
                    activity.Complete(HostOperationOutcome.Completed);
                    return result;
                }
                catch (OperationCanceledException)
                {
                    activity.Complete(HostOperationOutcome.Cancelled);
                    throw;
                }
                catch (Exception exception)
                {
                    Failure(logger, exception.GetType().Name);
                    activity.Complete(HostOperationOutcome.Unknown);
                    throw;
                }
            }, token).ConfigureAwait(false);
        }
        finally
        {
            lock (gate) { applying = false; }
            Discard(draft);
        }
    }

    /// <summary>
    /// True when an online fresh pick also allows this chat's eligible history. Judged from the chat's own mode, never
    /// from the held profile's unconfirmed processing setting.
    /// </summary>
    public bool RecoveryAllowsHistory(SessionProviderDraft draft, SessionProviderOverrides desired) =>
        IsHosted(desired.Service)
        && (RequiresHostedProcessingReview(draft, desired)
            || modes is not null && modes.Observe(draft.Saved.Session.SessionId) != Kora.Core.Dependencies.ModelProviderMode.HostedPreferred);

    // The overrides constructor already proves each explicit field matches its binding.
    private static bool IsCompleteChoice(SessionProviderOverrides desired) =>
        desired is { Service: { } service, Model: not null, Reasoning: not null, Context: not null, Binding: not null }
        && ProviderProfileRules.ActiveServices.Contains(service);

    // RecoverNativeAsync has already proved the expected draft profile is a held fresh-pick profile.
    private static bool SameHeldProfile(SessionProviderProfile expected, SessionProviderProfile current) =>
        current is { Held: true, RequiresFreshPick: true }
        && expected.Session == current.Session && expected.Revision == current.Revision
        && expected.HostedProcessing == current.HostedProcessing && expected.Baseline == current.Baseline
        && string.Equals(expected.Desired.Serialize(), current.Desired.Serialize(), StringComparison.Ordinal);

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
