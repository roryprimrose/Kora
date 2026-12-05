using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.Configuration;

public sealed partial class SessionProviderProfileConfigurationService
{
    /// <summary>
    /// Plans a composer pick without substitution: an explicit option must be advertised, the current same-service
    /// option is kept only when the new model advertises the same exact ID, and a single advertised option is exact.
    /// Anything else needs an explicit choice in the detail view.
    /// </summary>
    public SessionModelPickPlan PlanPick(SessionProviderDraft draft, SessionModelPick pick)
    {
        var now = time.GetUtcNow();
        if (draft.OnDeviceOnly && IsHosted(pick.Service)) { return new(null, ProviderSelectionAvailability.OnDeviceOnly); }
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
        if (!ModeAllows(session, desired))
        {
            Discard(draft);
            throw new InvalidOperationException("This chat uses on-device models only, so an online service wasn't chosen.");
        }
        return await Confirm(Issue(draft, desired, null), RequestOrigin.LocalUi, () => eligible() && ModeAllows(session, desired), token)
            .ConfigureAwait(false);
    }

    /// <summary>Issues a reviewed proposal for a planned pick; it still needs separate confirmation.</summary>
    public SessionProviderProposal ReviewPick(SessionProviderDraft draft, SessionProviderOverrides desired) => Issue(draft, desired, null);

    private static (ProviderProfileOption? Option, bool Rejected) Choose(IReadOnlyList<ProviderProfileOption> options,
        ProviderChoiceId? chosen, ProviderChoiceId? retained)
    {
        if (chosen is not null)
        {
            var exact = options.SingleOrDefault(option => option.Id == chosen);
            return (exact, exact is null);
        }
        return (options.SingleOrDefault(option => option.Id == retained) ?? (options.Count == 1 ? options[0] : null), false);
    }
}
