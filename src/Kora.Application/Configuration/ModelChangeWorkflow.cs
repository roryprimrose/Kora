using System.Globalization;
using Kora.Application.Communication;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Application.Configuration;

/// <summary>
/// Spoken and typed model changes: resolve names against current catalogues, read back one exact change, and apply it
/// only on a separate same-channel "confirm model change" through the existing audited session or app writers. A name
/// matching several models presents a short numbered list; "number N" continues to that readback, bound to the list's
/// channel, chat and exact entries. A name is always resolved afresh.
/// </summary>
public sealed class ModelChangeWorkflow(SessionProviderProfileConfigurationService? sessions, ProviderProfileConfigurationService? app,
    PinnedModelService? pins = null)
{
    private const string ConfirmPrompt = " Say 'confirm model change' to apply, or 'cancel model change'.";
    private const string Unchanged = " Nothing was changed.";
    private const string ListChanged = "That model changed since the list was read. Say the model name again." + Unchanged;
    internal static readonly TimeSpan ListLifetime = TimeSpan.FromMinutes(2);
    private static readonly ProviderService[] Services =
        [ProviderService.Local, ProviderService.Copilot, ProviderService.Claude, ProviderService.Codex];
    private Pending? pending;
    private Listing? listing;

    private sealed record Pending(RequestOrigin Origin, SessionProviderProposal? Session, ProviderProfileChoice? App, string Done);

    private sealed record Candidate(ProviderService Service, ProviderCatalogueModel Model);

    /// <summary>The exact entries one numbered list presented, for one channel and either one chat or one service's app default.</summary>
    private sealed record Listing(RequestOrigin Origin, HostId<SessionIdentity>? Chat, ProviderService? AppService,
        IReadOnlyList<Candidate> Entries, string? Option, DateTimeOffset ExpiresAt);

    /// <summary>
    /// True while an unexpired numbered model list waits for an answer; only then do "number N" phrases mean a listed
    /// model, so a forgotten list never captures later input.
    /// </summary>
    public bool HasList => listing is { } current && Clock(current).GetUtcNow() < current.ExpiresAt;

    public async Task<ModelChangeOutcome> ReviewAsync(ModelChangeCommand command, HostId<SessionIdentity>? chat, RequestOrigin origin,
        Func<bool> eligible, CancellationToken token)
    {
        if (command.Kind == ModelChangeKind.ChooseListed)
        { return await ChooseAsync(command.Number!.Value, chat, origin, eligible, token).ConfigureAwait(false); }
        // A name is always resolved against the whole current catalogue, so an unlisted model is never swapped for a listed one.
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
        listing = null;
        if (current is null) { return new("Nothing to confirm.", "No model change is waiting. Nothing was changed."); }
        if (current.Origin != origin)
        {
            Retire(current);
            return new("Model not changed.", "Confirm a model change the same way you asked for it. Nothing was changed.");
        }
        if (current.Session is { } proposal)
        {
            // "This chat" in the readback means the chat that is still addressed now.
            var session = proposal.Draft.Saved.Session.SessionId;
            if (session != chat)
            {
                Retire(current);
                return new("Model not changed.", "The session changed since the readback. Nothing was changed.");
            }
            // The chat's provider mode may have changed since the readback; an online choice applies only while allowed.
            if (!sessions!.ModeAllows(session, proposal.Desired, proposal.HostedProcessing))
            {
                Retire(current);
                return new("Model not changed.", "This session now uses on-device models only, so an online service can't be chosen for it."
                    + Unchanged);
            }
            bool OriginalAllowed() => eligible()
                && (!proposal.AuthorizesHostedProcessing || policy.CheckMutation(origin, callRevision, eligible) is null);
            if (!OriginalAllowed())
            {
                Retire(current);
                return new("Model not changed.", "Online processing couldn't be confirmed for this input channel. Review the model again when the call policy permits it.");
            }
            await sessions.Confirm(proposal, origin,
                () => OriginalAllowed() && sessions.ModeAllows(session, proposal.Desired, proposal.HostedProcessing), token)
                .ConfigureAwait(false);
            return new("Model changed.", current.Done);
        }
        return await app!.SelectAsync(current.App!, callRevision, origin, initiator, policy, eligible, token).ConfigureAwait(false)
            ? new("Model changed.", current.Done)
            : new("Model not changed.", "The default wasn't saved. Nothing else changed.");
    }

    public ModelChangeOutcome Cancel()
    {
        var had = pending is not null || listing is not null;
        Retire();
        return had ? new("Model change cancelled.", "Nothing was changed.") : new("Nothing to cancel.", "No model change is waiting.");
    }

    public void Retire()
    {
        if (pending is { } current) { Retire(current); }
        pending = null;
        listing = null;
    }

    private void Retire(Pending current)
    {
        if (current.Session is { } proposal)
        {
            sessions!.Discard(proposal.Draft);
            sessions.Retire(proposal);
        }
    }

    /// <summary>
    /// Answers the waiting list by number. The answer must use the list's channel and, for a chat, the chat still
    /// addressed, before the list expires. An out-of-range number keeps the list; every other refusal retires it.
    /// </summary>
    private async Task<ModelChangeOutcome> ChooseAsync(int number, HostId<SessionIdentity>? chat, RequestOrigin origin,
        Func<bool> eligible, CancellationToken token)
    {
        if (listing is not { } current) { return new("Nothing to choose.", "No model list is waiting." + Unchanged); }
        var refusal = current.Origin != origin ? "Answer the model list the same way you asked for it."
            : current.AppService is null && !Nullable.Equals(current.Chat, chat) ? "The session changed since the model list was read."
            : Clock(current).GetUtcNow() >= current.ExpiresAt ? "That model list has expired. Say the model name again."
            : null;
        if (refusal is not null)
        {
            Retire();
            return new("Model not changed.", refusal + Unchanged);
        }
        if (number > current.Entries.Count)
        {
            return new("Model not changed.", "Say a number from 1 to " + current.Entries.Count.ToString(CultureInfo.InvariantCulture)
                + ", or the full name." + Unchanged);
        }
        Retire();
        return await ReviewListedAsync(current, current.Entries[number - 1], current.Option, origin, eligible, token).ConfigureAwait(false);
    }

    private TimeProvider Clock(Listing list) => list.AppService is null ? sessions!.Time : app!.Time;

    /// <summary>Re-reads the catalogue: a listed entry continues only while the same model is still offered with the same binding.</summary>
    private async Task<ModelChangeOutcome> ReviewListedAsync(Listing list, Candidate entry, string? option, RequestOrigin origin,
        Func<bool> eligible, CancellationToken token)
    {
        if (list.AppService is { } service)
        {
            var snapshot = await app!.RefreshAsync(origin, eligible, token).ConfigureAwait(false);
            return Current(entry, snapshot.Observation, snapshot.ObservedAt) is { } chosen
                ? ReviewAppModel(snapshot, service, chosen, origin) : new("Model not changed.", ListChanged);
        }
        return await ReviewSessionAsync(list.Chat!.Value, origin, eligible, false, draft =>
            Current(entry, draft.Observation, draft.ObservedAt) is { } chosen
                ? PlanChosen(draft, entry.Service, chosen, option) : (null, Refuse(ListChanged)), token).ConfigureAwait(false);
    }

    private static ProviderCatalogueModel? Current(Candidate entry, ProviderCatalogueObservation observation, DateTimeOffset now) =>
        ProviderProfileRules.Explain(entry.Service, null, observation, now) == ProviderSelectionAvailability.NoSavedChoice
            ? observation.For(entry.Service).Models.SingleOrDefault(model => model.Id == entry.Model.Id && model.Binding == entry.Model.Binding)
            : null;

    private Task<ModelChangeOutcome> ReviewSessionAsync(ModelChangeCommand command, HostId<SessionIdentity>? chat,
        RequestOrigin origin, Func<bool> eligible, CancellationToken token) =>
        sessions is null ? Task.FromResult(new ModelChangeOutcome("Model change unavailable.", "Session model settings aren't available in this host."))
        : chat is not { } session ? Task.FromResult(SelectChat)
        : ReviewSessionAsync(session, origin, eligible, command.Kind == ModelChangeKind.SessionReset, draft => PlanSession(draft, command), token);

    private static ModelChangeOutcome SelectChat => new("Select a session first.", "Open or select a session, then ask again. Nothing was changed.");

    private async Task<ModelChangeOutcome> ReviewSessionAsync(HostId<SessionIdentity> session, RequestOrigin origin, Func<bool> eligible,
        bool reset, Func<SessionProviderDraft, (SessionProviderProposal? Proposal, ModelChangeOutcome? Outcome)> plan, CancellationToken token)
    {
        var draft = await sessions!.Inspect(session, origin, eligible, token).ConfigureAwait(false);
        try
        {
            var (proposal, outcome) = plan(draft);
            if (proposal is null)
            {
                sessions.Discard(draft);
                return outcome!;
            }
            return ReadBack(origin, draft, proposal, reset);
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
        if (chat is not { } session) { return SelectChat; }
        if (sessions.TakeSuggestion(session) is not { } suggestion)
        { return new("Nothing to review.", "No model suggestion is waiting for this session. Nothing was changed."); }
        return await ReviewSessionAsync(session, origin, eligible, suggestion.Input.Reset, draft =>
            sessions.ReviewSuggestion(draft, suggestion) is { } proposal ? (proposal, null)
                : (null, Refuse("The suggestion is out of date because this session's model, your defaults or the model list "
                    + "changed. Nothing was changed.")), token).ConfigureAwait(false);
    }

    private ModelChangeOutcome ReadBack(RequestOrigin origin, SessionProviderDraft draft, SessionProviderProposal proposal, bool reset)
    {
        var tuple = proposal.ResultingEffective;
        var resulting = tuple is null ? null : Describe(draft.Observation, tuple);
        // Only a reset can leave an online app default in an on-device-only chat; online picks are refused before readback.
        var blocked = !proposal.AuthorizesHostedProcessing && tuple is not null && draft.OnDeviceOnly
            && SessionProviderProfileConfigurationService.IsHosted(tuple.Service);
        var question = reset
            ? "Use the app defaults for this session? " + (resulting is null ? "The app default isn't available right now."
                : blocked ? "The app default, " + resulting + ", isn't available because " + ModelSelectionText.OnDeviceOnlyReason + "."
                : "That is " + resulting + ".")
            : "Use " + resulting + " for this session?";
        pending = new(origin, proposal, null, resulting is null || blocked ? "This session now uses the app defaults." : "This session now uses " + resulting + ".");
        return new("Confirm model change", question
            + (proposal.AuthorizesHostedProcessing ? " " + ModelSelectionText.HostedProcessingDisclosure : string.Empty) + ConfirmPrompt, true);
    }

    private (SessionProviderProposal? Proposal, ModelChangeOutcome? Outcome) PlanSession(SessionProviderDraft draft, ModelChangeCommand command)
    {
        switch (command.Kind)
        {
            case ModelChangeKind.SessionReset:
                return (sessions!.Reset(draft), null);
            case ModelChangeKind.SessionService:
                var service = command.Service!.Value;
                var plan = sessions!.PlanManualPick(draft, new(service));
                return plan.Desired is { } desired ? (sessions.ReviewPick(draft, desired), null)
                    : (null, Refuse(ModelSelectionText.Unavailable(SettingsText.Service(service) + " for this session", service, plan.Availability)));
            case ModelChangeKind.SessionModel:
                return PlanModel(draft, command);
            default:
                if (draft.Availability != ProviderSelectionAvailability.Available)
                { return (null, Refuse(ModelSelectionText.Unavailable("This session's model", draft.EffectiveService, draft.Availability))); }
                // Inspection derives Effective from the same Available verdict.
                var effective = draft.Effective!;
                var model = draft.Observation.For(effective.Service).Models.Single(item => item.Id == effective.Model);
                var context = command.Kind == ModelChangeKind.SessionContext;
                var options = context ? model.Context : model.Reasoning;
                var matches = ProviderSpokenNames.MatchOptions(command.Option!, options);
                return matches.Count == 1
                    ? (sessions!.SelectField(draft, context ? SessionProviderField.Context : SessionProviderField.Reasoning, matches[0].Id), null)
                    : (null, Refuse((context ? "Say one of these context sizes: " : "Say one of these effort levels: ")
                        + string.Join(", ", options.Select(option => option.Label)) + ". Nothing was changed."));
        }
    }

    /// <summary>
    /// Resolves a spoken name across listable services, including online choices needing explicit processing review.
    /// Independent restrictions exclude online matches; several matches present a numbered list instead of guessing.
    /// </summary>
    private (SessionProviderProposal? Proposal, ModelChangeOutcome? Outcome) PlanModel(SessionProviderDraft draft, ModelChangeCommand command)
    {
        var candidates = Services.Where(service => ProviderProfileRules.Explain(service, null, draft.Observation, draft.ObservedAt)
            == ProviderSelectionAvailability.NoSavedChoice).SelectMany(service => draft.Observation.For(service).Models
                .Select(model => new Candidate(service, model))).ToArray();
        var named = ProviderSpokenNames.MatchModels(command.Name!, candidates.Select(candidate => candidate.Model));
        var matches = candidates.Where(candidate => named.Any(model => ReferenceEquals(model, candidate.Model))).ToArray();
        if (matches.Length == 0)
        { return (null, Refuse("No available service offers " + command.Name + ". Say 'what AI services can I use' to hear what's available. Nothing was changed.")); }
        var usable = draft.OnDeviceOnly && !draft.CanAuthorizeHostedProcessing
            ? matches.Where(candidate => candidate.Service == ProviderService.Local).ToArray() : matches;
        if (usable.Length == 0)
        {
            return (null, Refuse(ModelSelectionText.Unavailable(matches.Length == 1 ? matches[0].Model.Label : command.Name!, matches[0].Service,
                ProviderSelectionAvailability.OnDeviceOnly)));
        }
        return usable.Length == 1 ? PlanChosen(draft, usable[0].Service, usable[0].Model, command.Option)
            : (null, List(command.Name!, usable, draft.Origin, draft.Saved.Session.SessionId, null, command.Option, draft.ObservedAt));
    }

    private (SessionProviderProposal? Proposal, ModelChangeOutcome? Outcome) PlanChosen(SessionProviderDraft draft, ProviderService service,
        ProviderCatalogueModel model, string? option)
    {
        ProviderChoiceId? reasoning = null;
        if (option is { } spoken)
        {
            var efforts = ProviderSpokenNames.MatchOptions(spoken, model.Reasoning);
            if (efforts.Count != 1)
            {
                return (null, Refuse("Say one of these effort levels for " + model.Label + ": "
                    + string.Join(", ", model.Reasoning.Select(item => item.Label)) + ". Nothing was changed."));
            }
            reasoning = efforts[0].Id;
        }
        var plan = sessions!.PlanManualPick(draft, new(service, model.Id, reasoning));
        if (plan.Desired is { } desired) { return (sessions.ReviewPick(draft, desired), null); }
        return (null, Refuse(plan.Detail is not null
            ? model.Label + " needs a choice I won't make for you. Say 'use " + model.Label + " with "
                + model.Reasoning[0].Label + " effort for this session', or use the session's model picker. Nothing was changed."
            : ModelSelectionText.Unavailable(model.Label, service, plan.Availability)));
    }

    /// <summary>
    /// Presents at most one spoken page of matches, pinned first, numbered from one. Only these exact entries can be
    /// chosen by number; the rest need their full name.
    /// </summary>
    private ModelChangeOutcome List(string name, IReadOnlyList<Candidate> matches, RequestOrigin origin, HostId<SessionIdentity>? chat,
        ProviderService? appService, string? option, DateTimeOffset observedAt)
    {
        var ordered = ModelSelectionText.PinnedFirst(matches, pins?.Current, candidate => (candidate.Service, candidate.Model.Id)).ToArray();
        var entries = ordered.Take(ModelSelectionText.SpokenPageSize).ToArray();
        listing = new(origin, chat, appService, entries, option, observedAt + ListLifetime);
        var numbered = entries.Select((entry, index) => (index + 1).ToString(CultureInfo.InvariantCulture) + ": " + entry.Model.Label
            + (appService is null ? " on " + SettingsText.Service(entry.Service) : string.Empty) + ".");
        var more = ordered.Length - entries.Length;
        return new("Choose a model", "Several models match " + name + ". " + string.Join(' ', numbered)
            + (more == 0 ? string.Empty : " " + more.ToString(CultureInfo.InvariantCulture) + " more match; say the full name for those.")
            + " Say 'number' and a number, like 'number 1', or say the full name. Nothing was changed yet.", true);
    }

    private static ModelChangeOutcome Refuse(string text) => new("Model not changed.", text);

    private async Task<ModelChangeOutcome> ReviewAppAsync(ModelChangeCommand command, RequestOrigin origin, Func<bool> eligible,
        CancellationToken token)
    {
        if (app is null) { return new("Model change unavailable.", "AI service settings aren't available in this host."); }
        var snapshot = await app.RefreshAsync(origin, eligible, token).ConfigureAwait(false);
        var service = command.Service!.Value;
        var name = SettingsText.Service(service);
        if (command.Kind == ModelChangeKind.AppService)
        {
            var model = snapshot.DefaultModel(service);
            pending = new(origin, null, app.Choices.Single(choice => choice.Service == service), "Your default AI service is now " + name + ".");
            return new("Confirm model change", "Make " + name + " your default AI service? "
                + (model is null ? "It has no available default model yet." : "Its default model is " + model.Label + ".") + ConfirmPrompt, true);
        }
        var listable = ProviderProfileRules.Explain(service, null, snapshot.Observation, snapshot.ObservedAt);
        if (listable != ProviderSelectionAvailability.NoSavedChoice)
        { return Refuse(ModelSelectionText.Unavailable(name + "'s model list", service, listable)); }
        var matches = ProviderSpokenNames.MatchModels(command.Name!, snapshot.Models(service));
        return matches.Count == 0 ? Refuse(name + " doesn't offer " + command.Name + ". Nothing was changed.")
            : matches.Count > 1 ? List(command.Name!, [.. matches.Select(model => new Candidate(service, model))], origin, null, service, null,
                snapshot.ObservedAt)
            : ReviewAppModel(snapshot, service, matches[0], origin);
    }

    private ModelChangeOutcome ReviewAppModel(ProviderSelectionSnapshot snapshot, ProviderService service, ProviderCatalogueModel chosen,
        RequestOrigin origin)
    {
        var name = SettingsText.Service(service);
        var serviceChoice = app!.Choices.Single(choice => choice.Service == service);
        var saved = snapshot.App.For(service);
        var choice = app.SavedModelFor(serviceChoice) is not null && chosen.Reasoning.Any(option => option.Id == saved!.Reasoning)
            && chosen.Context.Any(option => option.Id == saved!.Context)
                ? app.CreateFieldChoice(ProviderProfileField.Model, chosen.Id, serviceChoice)
            : chosen.Reasoning.Count == 1 && chosen.Context.Count == 1
                ? app.CreateTupleChoice(chosen, chosen.Reasoning[0], chosen.Context[0], serviceChoice)
            : null;
        if (choice is null)
        { return Refuse("Choose " + chosen.Label + "'s effort level and context size in Settings, Providers. Nothing was changed."); }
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
