using Kora.Application.Communication;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Application.Configuration;

/// <summary>
/// Spoken and typed model changes: resolve names against current catalogues, read back one exact change, and apply it
/// only on a separate same-channel "confirm model change" through the existing audited session or app writers.
/// </summary>
public sealed class ModelChangeWorkflow(SessionProviderProfileConfigurationService? sessions, ProviderProfileConfigurationService? app)
{
    private const string ConfirmPrompt = " Say 'confirm model change' to apply, or 'cancel model change'.";
    private static readonly ProviderService[] Services =
        [ProviderService.Local, ProviderService.Copilot, ProviderService.Claude, ProviderService.Codex];
    private Pending? pending;

    private sealed record Pending(RequestOrigin Origin, SessionProviderProposal? Session, ProviderProfileChoice? App, string Done);

    public async Task<ModelChangeOutcome> ReviewAsync(ModelChangeCommand command, HostId<SessionIdentity>? chat, RequestOrigin origin,
        Func<bool> eligible, CancellationToken token)
    {
        Retire();
        return command.Kind is ModelChangeKind.AppService or ModelChangeKind.AppModel
            ? await ReviewAppAsync(command, origin, eligible, token).ConfigureAwait(false)
            : command.Kind == ModelChangeKind.ReviewSuggestion
            ? await ReviewSuggestionAsync(chat, origin, eligible, token).ConfigureAwait(false)
            : await ReviewSessionAsync(command, chat, origin, eligible, token).ConfigureAwait(false);
    }

    public async Task<ModelChangeOutcome> ConfirmAsync(HostId<SessionIdentity>? chat, RequestOrigin origin, SecurityAuditInitiator initiator,
        long callRevision, CallCommunicationPolicy policy, Func<bool> eligible, CancellationToken token)
    {
        var current = pending;
        pending = null;
        if (current is null) { return new("Nothing to confirm.", "No model change is waiting. Nothing was changed."); }
        if (current.Origin != origin)
        {
            Retire(current);
            return new("Model not changed.", "Confirm a model change the same way you asked for it. Nothing was changed.");
        }
        if (current.Session is { } proposal)
        {
            // "This chat" in the readback means the chat that is still addressed now.
            if (proposal.Draft.Saved.Session.SessionId != chat)
            {
                Retire(current);
                return new("Model not changed.", "The chat changed since the readback. Nothing was changed.");
            }
            await sessions!.Confirm(proposal, origin, eligible, token).ConfigureAwait(false);
            return new("Model changed.", current.Done);
        }
        return await app!.SelectAsync(current.App!, callRevision, origin, initiator, policy, eligible, token).ConfigureAwait(false)
            ? new("Model changed.", current.Done)
            : new("Model not changed.", "The default wasn't saved. Nothing else changed.");
    }

    public ModelChangeOutcome Cancel()
    {
        var had = pending is not null;
        Retire();
        return had ? new("Model change cancelled.", "Nothing was changed.") : new("Nothing to cancel.", "No model change is waiting.");
    }

    public void Retire()
    {
        if (pending is { } current) { Retire(current); }
        pending = null;
    }

    private void Retire(Pending current)
    {
        if (current.Session is { } proposal)
        {
            sessions!.Discard(proposal.Draft);
            sessions.Retire(proposal);
        }
    }

    private async Task<ModelChangeOutcome> ReviewSessionAsync(ModelChangeCommand command, HostId<SessionIdentity>? chat,
        RequestOrigin origin, Func<bool> eligible, CancellationToken token)
    {
        if (sessions is null) { return new("Model change unavailable.", "Session model settings aren't available in this host."); }
        if (chat is not { } session) { return new("Select a chat first.", "Open or select a chat, then ask again. Nothing was changed."); }
        var draft = await sessions.Inspect(session, origin, eligible, token).ConfigureAwait(false);
        try
        {
            var (proposal, refusal) = PlanSession(draft, command);
            if (proposal is null)
            {
                sessions.Discard(draft);
                return new("Model not changed.", refusal!);
            }
            return ReadBack(origin, draft, proposal, command.Kind == ModelChangeKind.SessionReset);
        }
        catch
        {
            sessions.Discard(draft);
            throw;
        }
    }

    /// <summary>
    /// Reviews the addressed chat's inert model-tool suggestion under fresh original-user inspection, then reads it back
    /// exactly like the spoken route. The suggestion is single-use; confirmation stays a separate original-user step.
    /// </summary>
    private async Task<ModelChangeOutcome> ReviewSuggestionAsync(HostId<SessionIdentity>? chat, RequestOrigin origin,
        Func<bool> eligible, CancellationToken token)
    {
        if (sessions is null) { return new("Model change unavailable.", "Session model settings aren't available in this host."); }
        if (chat is not { } session) { return new("Select a chat first.", "Open or select a chat, then ask again. Nothing was changed."); }
        if (sessions.TakeSuggestion(session) is not { } suggestion)
        { return new("Nothing to review.", "No model suggestion is waiting for this chat. Nothing was changed."); }
        var draft = await sessions.Inspect(session, origin, eligible, token).ConfigureAwait(false);
        try
        {
            if (sessions.ReviewSuggestion(draft, suggestion) is not { } proposal)
            {
                sessions.Discard(draft);
                return new("Model not changed.", "The suggestion is out of date because this chat's model, your defaults or the model list "
                    + "changed. Nothing was changed.");
            }
            return ReadBack(origin, draft, proposal, suggestion.Input.Reset);
        }
        catch
        {
            sessions.Discard(draft);
            throw;
        }
    }

    private ModelChangeOutcome ReadBack(RequestOrigin origin, SessionProviderDraft draft, SessionProviderProposal proposal, bool reset)
    {
        var resulting = proposal.ResultingEffective is { } tuple ? Describe(draft.Observation, tuple) : null;
        var question = reset
            ? "Use the app defaults for this chat? " + (resulting is null ? "The app default isn't available right now." : "That is " + resulting + ".")
            : "Use " + resulting + " for this chat?";
        pending = new(origin, proposal, null, resulting is null ? "This chat now uses the app defaults." : "This chat now uses " + resulting + ".");
        return new("Confirm model change", question + ConfirmPrompt, true);
    }

    private (SessionProviderProposal? Proposal, string? Refusal) PlanSession(SessionProviderDraft draft, ModelChangeCommand command)
    {
        switch (command.Kind)
        {
            case ModelChangeKind.SessionReset:
                return (sessions!.Reset(draft), null);
            case ModelChangeKind.SessionService:
                var service = command.Service!.Value;
                var plan = sessions!.PlanPick(draft, new(service));
                return plan.Desired is { } desired ? (sessions.ReviewPick(draft, desired), null)
                    : (null, ModelSelectionText.Unavailable(SettingsText.Service(service) + " for this chat", service, plan.Availability));
            case ModelChangeKind.SessionModel:
                return PlanModel(draft, command);
            default:
                if (draft.Availability != ProviderSelectionAvailability.Available)
                { return (null, ModelSelectionText.Unavailable("This chat's model", draft.EffectiveService, draft.Availability)); }
                // Inspection derives Effective from the same Available verdict.
                var effective = draft.Effective!;
                var model = draft.Observation.For(effective.Service).Models.Single(item => item.Id == effective.Model);
                var context = command.Kind == ModelChangeKind.SessionContext;
                var options = context ? model.Context : model.Reasoning;
                var matches = ProviderSpokenNames.MatchOptions(command.Option!, options);
                return matches.Count == 1
                    ? (sessions!.SelectField(draft, context ? SessionProviderField.Context : SessionProviderField.Reasoning, matches[0].Id), null)
                    : (null, (context ? "Say one of these context sizes: " : "Say one of these effort levels: ")
                        + string.Join(", ", options.Select(option => option.Label)) + ". Nothing was changed.");
        }
    }

    private (SessionProviderProposal? Proposal, string? Refusal) PlanModel(SessionProviderDraft draft, ModelChangeCommand command)
    {
        var candidates = Services.Where(service => ProviderProfileRules.Explain(service, null, draft.Observation, draft.ObservedAt)
            == ProviderSelectionAvailability.NoSavedChoice).SelectMany(service => draft.Observation.For(service).Models
                .Select(model => (Service: service, Model: model))).ToArray();
        var named = ProviderSpokenNames.MatchModels(command.Name!, candidates.Select(candidate => candidate.Model));
        var matches = candidates.Where(candidate => named.Any(model => ReferenceEquals(model, candidate.Model))).ToArray();
        if (matches.Length == 0)
        { return (null, "No available service offers " + command.Name + ". Say 'what AI services can I use' to hear what's available. Nothing was changed."); }
        if (matches.Length > 1)
        {
            return (null, "Several models match " + command.Name + ": " + string.Join(", ", matches.Take(ModelSelectionText.SpokenPageSize)
                .Select(match => match.Model.Label + " on " + SettingsText.Service(match.Service))) + ". Say the full name. Nothing was changed.");
        }
        var (service, model) = matches[0];
        ProviderChoiceId? reasoning = null;
        if (command.Option is { } option)
        {
            var efforts = ProviderSpokenNames.MatchOptions(option, model.Reasoning);
            if (efforts.Count != 1)
            {
                return (null, "Say one of these effort levels for " + model.Label + ": "
                    + string.Join(", ", model.Reasoning.Select(item => item.Label)) + ". Nothing was changed.");
            }
            reasoning = efforts[0].Id;
        }
        var plan = sessions!.PlanPick(draft, new(service, model.Id, reasoning));
        if (plan.Desired is { } desired) { return (sessions.ReviewPick(draft, desired), null); }
        return (null, plan.Detail is not null
            ? model.Label + " needs a choice Kora won't make for you. Say 'use " + model.Label + " with "
                + model.Reasoning[0].Label + " effort for this chat', or use the chat's model picker. Nothing was changed."
            : ModelSelectionText.Unavailable(model.Label, service, plan.Availability));
    }

    private async Task<ModelChangeOutcome> ReviewAppAsync(ModelChangeCommand command, RequestOrigin origin, Func<bool> eligible,
        CancellationToken token)
    {
        if (app is null) { return new("Model change unavailable.", "AI service settings aren't available in this host."); }
        var snapshot = await app.RefreshAsync(origin, eligible, token).ConfigureAwait(false);
        var service = command.Service!.Value;
        var name = SettingsText.Service(service);
        var serviceChoice = app.Choices.Single(choice => choice.Service == service);
        if (command.Kind == ModelChangeKind.AppService)
        {
            var model = snapshot.DefaultModel(service);
            pending = new(origin, null, serviceChoice, "Your default AI service is now " + name + ".");
            return new("Confirm model change", "Make " + name + " your default AI service? "
                + (model is null ? "It has no available default model yet." : "Its default model is " + model.Label + ".") + ConfirmPrompt, true);
        }
        var listable = ProviderProfileRules.Explain(service, null, snapshot.Observation, snapshot.ObservedAt);
        if (listable != ProviderSelectionAvailability.NoSavedChoice)
        { return new("Model not changed.", ModelSelectionText.Unavailable(name + "'s model list", service, listable)); }
        var matches = ProviderSpokenNames.MatchModels(command.Name!, snapshot.Models(service));
        if (matches.Count != 1)
        {
            return new("Model not changed.", (matches.Count == 0 ? name + " doesn't offer " + command.Name : "Several " + name + " models match "
                + command.Name + ": " + string.Join(", ", matches.Take(ModelSelectionText.SpokenPageSize).Select(item => item.Label)))
                + ". Nothing was changed.");
        }
        var chosen = matches[0];
        var saved = snapshot.App.For(service);
        var choice = app.SavedModelFor(serviceChoice) is not null && chosen.Reasoning.Any(option => option.Id == saved!.Reasoning)
            && chosen.Context.Any(option => option.Id == saved!.Context)
                ? app.CreateFieldChoice(ProviderProfileField.Model, chosen.Id, serviceChoice)
            : chosen.Reasoning.Count == 1 && chosen.Context.Count == 1
                ? app.CreateTupleChoice(chosen, chosen.Reasoning[0], chosen.Context[0], serviceChoice)
            : null;
        if (choice is null)
        {
            return new("Model not changed.", "Choose " + chosen.Label + "'s effort level and context size in Settings, Providers. Nothing was changed.");
        }
        var described = Describe(snapshot.Observation, choice.Tuple!);
        pending = new(origin, null, choice, "Your default " + name + " model is now " + described + ".");
        return new("Confirm model change", "Make " + described + " your default " + name + " model? Your default service stays "
            + SettingsText.Service(snapshot.App.Service) + "." + ConfirmPrompt, true);
    }

    private static string Describe(ProviderCatalogueObservation observation, ProviderProfileTuple tuple)
    {
        var model = observation.For(tuple.Service).Models.Single(item => item.Id == tuple.Model);
        return SettingsText.Service(tuple.Service) + " " + model.Label + " with "
            + model.Reasoning.Single(option => option.Id == tuple.Reasoning).Label + " and "
            + model.Context.Single(option => option.Id == tuple.Context).Label;
    }
}
