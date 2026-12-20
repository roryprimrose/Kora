using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Tools.Providers;

namespace Kora.Application.Configuration;

public sealed partial class SessionProviderProfileConfigurationService
{
    private static readonly TimeSpan SuggestionLifetime = TimeSpan.FromMinutes(5);
    private readonly Dictionary<HostId<SessionIdentity>, SessionModelSuggestion> suggestions = [];

    /// <summary>Raised when a chat's inert model suggestion is recorded, consumed, withdrawn or discarded.</summary>
    public event EventHandler? SuggestionChanged;

    public bool HasSuggestion(HostId<SessionIdentity> session)
    {
        lock (gate) { return suggestions.TryGetValue(session, out var current) && time.GetUtcNow() < current.Proposal.ExpiresAt; }
    }

    public void DiscardSuggestion(HostId<SessionIdentity> session)
    {
        bool removed;
        lock (gate) { removed = suggestions.Remove(session); }
        if (removed) { SuggestionChanged?.Invoke(this, EventArgs.Empty); }
    }

    /// <summary>A failed or cancelled proposing turn withdraws only the suggestion it recorded.</summary>
    internal void WithdrawSuggestion(HostRequest source)
    {
        lock (gate)
        {
            var owned = suggestions.FirstOrDefault(item => ReferenceEquals(item.Value.Source, source));
            if (owned.Value is null) { return; }
            suggestions.Remove(owned.Key);
        }
        SuggestionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Takes the chat's current suggestion for review; it is single-use whether or not the review succeeds.</summary>
    internal SessionModelSuggestion? TakeSuggestion(HostId<SessionIdentity> session)
    {
        SessionModelSuggestion? current;
        lock (gate)
        {
            if (!suggestions.Remove(session, out current)) { return null; }
        }
        SuggestionChanged?.Invoke(this, EventArgs.Empty);
        return time.GetUtcNow() < current.Proposal.ExpiresAt ? current : null;
    }

    /// <summary>
    /// Re-plans a suggestion against a fresh original-user inspection and issues the same review as the spoken route,
    /// or returns null when the chat's policy, app defaults or catalogue no longer produce the suggested change.
    /// </summary>
    internal SessionProviderProposal? ReviewSuggestion(SessionProviderDraft draft, SessionModelSuggestion suggestion)
    {
        if (!SameProfile(suggestion.Base, draft.Saved)) { return null; }
        var reset = suggestion.Input.Reset ? SessionProviderBaseline.Capture(preferences.Load()) : null;
        if (!string.Equals(suggestion.App, reset?.Payload ?? draft.App.Serialize(), StringComparison.Ordinal))
        { return null; }
        var planned = Plan(draft, suggestion.Input).Desired;
        if (planned is null || !string.Equals(planned.Serialize(), suggestion.Proposal.Policy.Serialize(), StringComparison.Ordinal))
        { return null; }
        return reset is not null ? Issue(draft, planned, null, resetBaseline: reset) : ReviewPick(draft, planned);
    }

    /// <summary>
    /// Model tools for the turn's own chat. The chat is the host request's session, never model input; a proposal is
    /// recorded only as an inert suggestion that the original user must review and separately confirm.
    /// </summary>
    internal async Task<CapabilityReply> InvokeToolAsync(string id, string input, Func<bool> eligible, CancellationToken token)
    {
        var descriptor = ProviderSettingsTools.IsSession(id) ? ProviderSettingsTools.FindExact(id) : null;
        if (descriptor is null) { return new(CapabilityOutcome.Denied, "unknown-session-model-tool"); }
        var parsed = CapabilityInputPolicy.Read(descriptor, input);
        if (parsed.DenialReason is { } denial) { return new(CapabilityOutcome.Denied, denial); }
        var issuer = HostActivity.RequireCurrent();
        if (issuer.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || issuer.Request.InvocationId is not null || !eligible())
        { return new(CapabilityOutcome.Denied, "original-private-session-model-input-required"); }
        var session = issuer.Request.SessionId;
        bool Current() => eligible() && !token.IsCancellationRequested && !issuer.Activity!.IsStopped
            && issuer.Outcome == HostOperationOutcome.Unknown;
        SessionProviderDraft draft;
        try { draft = await ReadDraftAsync(session, issuer.Request.Origin, Current, token).ConfigureAwait(false); }
        catch (InvalidOperationException) { return new(CapabilityOutcome.Denied, "session-model-admission-changed"); }
        if (draft.Saved.Held || !draft.Saved.Session.IsActive)
        {
            SuggestionRefused(logger, "policy-held-or-inactive");
            return new(CapabilityOutcome.Unavailable, "session-model-policy-unavailable");
        }
        SessionModelSuggestion? pending = null;
        ProviderSettingsResult result;
        if (parsed.SessionModel is not { } request)
        {
            result = new(Session: new ProviderSessionGet().Execute(draft.Saved.Desired, draft.App, draft.Observation,
                draft.Availability, draft.Effective));
        }
        else
        {
            var plan = Plan(draft, request);
            if (plan.Desired is not { } planned)
            {
                var reason = plan.Detail is not null ? "option-choice-required" : Reason(plan.Availability);
                SuggestionRefused(logger, reason);
                return new(CapabilityOutcome.Unavailable, "session-model-" + reason);
            }
            var expiresAt = new[] { draft.ObservedAt.Add(SuggestionLifetime), draft.Observation.Catalogues.Min(item => item.ValidUntil) }.Min();
            var app = request.Reset ? SessionProviderBaseline.Capture(preferences.Load()).Read() : draft.App;
            SessionModelProposal proposal;
            try
            {
                proposal = new ProviderSessionPropose().Execute(request, planned, app, draft.Observation, draft.ObservedAt,
                    Guid.NewGuid(), expiresAt);
            }
            catch (InvalidOperationException)
            {
                SuggestionRefused(logger, "binding-changed");
                return new(CapabilityOutcome.Unavailable, "session-model-binding-changed");
            }
            pending = new(proposal, request, draft.Saved, app.Serialize(), issuer.Request);
            result = new(SessionProposal: proposal);
        }
        var reply = new CapabilityReply(CapabilityOutcome.Succeeded, ProviderSettingsTools.ResultReason, ProviderSettings: result);
        if (!CapabilityReplyWire.IsWithinLimit(reply)) { return new(CapabilityOutcome.Failed, "provider-settings-output-limit-exceeded"); }
        if (!Current()) { return new(CapabilityOutcome.Denied, "session-model-admission-changed"); }
        if (pending is not null)
        {
            lock (gate)
            {
                if (!Current()) { return new(CapabilityOutcome.Denied, "session-model-admission-changed"); }
                // One outstanding suggestion per chat; a newer proposal replaces the older one.
                suggestions[session] = pending;
            }
            SuggestionChanged?.Invoke(this, EventArgs.Empty);
            if (!Current())
            {
                WithdrawSuggestion(issuer.Request);
                return new(CapabilityOutcome.Denied, "session-model-admission-changed");
            }
            SuggestionRecorded(logger);
        }
        return reply;
    }

    private SessionModelPickPlan Plan(SessionProviderDraft draft, SessionModelProposalInput input) =>
        input.Reset ? new(SessionProviderOverrides.Inherit, ProviderSelectionAvailability.Available)
            : PlanPick(draft, new(input.Service!.Value, input.Model, input.Reasoning, input.Context));

    private static string Reason(ProviderSelectionAvailability availability) =>
        string.Concat(availability.ToString().Select((character, index) => index > 0 && char.IsUpper(character)
            ? "-" + char.ToLowerInvariant(character) : char.ToLowerInvariant(character).ToString()));
}
