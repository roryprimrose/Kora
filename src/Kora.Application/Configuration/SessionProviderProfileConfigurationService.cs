using Kora.Application.Hosting;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging;

namespace Kora.Application.Configuration;

/// <summary>One exact-session original-user review workflow; never app, account, generation or egress authority.</summary>
public sealed partial class SessionProviderProfileConfigurationService(
    SessionWorkspaceService workspace, ISessionProviderProfileStore store, IProviderProfilePreferences preferences,
    IProviderCapabilityCatalogue catalogue, TimeProvider time, ILogger<SessionProviderProfileConfigurationService> logger,
    ProviderProfileConfigurationService appConfiguration, ISessionProviderModeSource? modes = null)
{
    private readonly Lock gate = new();
    private readonly HashSet<SessionProviderDraft> drafts = [];
    private readonly HashSet<SessionProviderProposal> proposals = [];
    private bool applying;
    private SessionProviderProposal? applyingProposal;
    public ProviderCatalogueRefreshService? CatalogueRefresh => catalogue as ProviderCatalogueRefreshService;
    public ProviderProfilePreferences? CachedAppDefaults
    {
        get
        {
            var current = appConfiguration.Get();
            return current.ConfigurationAvailable ? current.Desired : null;
        }
    }

    public async Task<SessionProviderDraft> Inspect(HostId<SessionIdentity> session, RequestOrigin origin,
        Func<bool> eligible, CancellationToken token)
    {
        var result = await workspace.InspectProviderProfile(session, origin, eligible,
            (originalOrigin, admitted) => new ValueTask<SessionProviderDraft>(ReadDraftAsync(session, originalOrigin,
                () => admitted() && eligible(), token)), token).ConfigureAwait(false);
        lock (gate)
        {
            if (drafts.Count + proposals.Count >= 64) { throw new InvalidOperationException("Provider preview capacity reached. Close the native review or explicitly discard previews."); }
            drafts.Add(result);
        }
        return result;
    }

    /// <summary>Reads one exact session's saved policy, app defaults and catalogue as an unissued draft.</summary>
    private async Task<SessionProviderDraft> ReadDraftAsync(HostId<SessionIdentity> session, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token)
    {
        var saved = await store.ReadProviderProfile(session, token).ConfigureAwait(false);
        if (saved.Session.SessionId != session) { throw new InvalidDataException("Provider policy observation belongs to another exact session."); }
        var current = await catalogue.ObserveAsync(token).ConfigureAwait(false);
        var app = saved.Baseline?.Read() ?? ReadLegacyDefaults(current);
        if (!admitted() || token.IsCancellationRequested) { throw new InvalidOperationException("Provider inspection lost private session/input admission."); }
        var now = time.GetUtcNow();
        var mode = modes?.Observe(session, saved.HostedProcessing) ?? ModelProviderMode.HostedPreferred;
        var onDeviceOnly = mode is not (ModelProviderMode.LocalFirst or ModelProviderMode.HostedPreferred);
        var availability = saved.Desired.Explain(app, current, now);
        // A hosted effective service can't be used in an on-device-only chat whatever its own state; nothing is substituted.
        if (onDeviceOnly && IsHosted(saved.Desired.EffectiveService(app))) { availability = ProviderSelectionAvailability.OnDeviceOnly; }
        var effective = !saved.Held && availability == ProviderSelectionAvailability.Available ? saved.Desired.ResolveDesired(app) : null;
        return new SessionProviderDraft(saved, app, current, effective, origin, admitted, appConfiguration.Get().Revision,
            availability, now, onDeviceOnly, mode, modes?.CanAuthorizeHostedProcessing(session) == true);
    }

    /// <summary>
    /// True when the chat's next turn is restricted to on-device models: its provider mode is LocalOnly or can't be
    /// confirmed. A host without a mode source has no provider-mode policy to present.
    /// </summary>
    public bool OnDeviceOnly(HostId<SessionIdentity> session) =>
        modes is not null && modes.Observe(session) is not (ModelProviderMode.LocalFirst or ModelProviderMode.HostedPreferred);

    internal ModelProviderMode ObserveMode(SessionProviderProfile profile) =>
        modes?.Observe(profile.Session.SessionId, profile.HostedProcessing) ?? ModelProviderMode.HostedPreferred;

    internal bool CanAuthorizeHostedProcessing(HostId<SessionIdentity> session) =>
        modes?.CanAuthorizeHostedProcessing(session) == true;

    /// <summary>
    /// The commit fence for picks and spoken changes: a change that names an online service applies only while the chat
    /// still allows online models. Clearing overrides is never blocked, so recovery stays possible; these routes always
    /// name the service of a model they bind.
    /// </summary>
    internal bool ModeAllows(HostId<SessionIdentity> session, SessionProviderOverrides desired,
        SessionHostedProcessingAuthorization processing = SessionHostedProcessingAuthorization.ExistingSessionMode) =>
        !IsHosted(desired.Service) || modes is null
        || modes.Observe(session, processing) is ModelProviderMode.LocalFirst or ModelProviderMode.HostedPreferred;

    internal static bool IsHosted(ProviderService? service) => service is ProviderService.Copilot or ProviderService.Claude or ProviderService.Codex;

    internal TimeProvider Time => time;

    public void Discard(SessionProviderDraft draft)
    {
        lock (gate)
        {
            drafts.Remove(draft);
            foreach (var copy in proposals.Where(proposal => ReferenceEquals(proposal.Draft, draft) || ReferenceEquals(proposal.Source, draft)).ToArray())
            {
                if (copy.Source is { } source) { drafts.Remove(source); }
            }
            proposals.RemoveWhere(proposal => ReferenceEquals(proposal.Draft, draft) || ReferenceEquals(proposal.Source, draft));
        }
    }

    public void Retire(SessionProviderProposal proposal)
    {
        lock (gate)
        {
            proposals.Remove(proposal);
            if (ReferenceEquals(applyingProposal, proposal)) { applyingProposal = null; }
            if (proposal.Source is { } source) { Discard(source); }
        }
    }

    /// <summary>Reviews exact sparse configuration data, never the source's effective tuple or authority.</summary>
    public async Task<SessionProviderProposal> ReviewCopy(HostId<SessionIdentity> source, HostId<SessionIdentity> destination,
        RequestOrigin origin, Func<bool> eligible, CancellationToken token)
    {
        if (source == destination) { throw new InvalidOperationException("Choose distinct exact source and destination sessions."); }
        SessionProviderDraft? from = null;
        SessionProviderDraft? to = null;
        var admission = workspace.CaptureProviderCopyAdmission(eligible);
        try
        {
            from = await Inspect(source, origin, admission, token).ConfigureAwait(false);
            to = await Inspect(destination, origin, admission, token).ConfigureAwait(false);
            if (from.Saved.Held || from.Saved.Desired.Service == ProviderService.Codex
                || from.Origin != to.Origin
                || (from.Saved.Baseline is null || to.Saved.Baseline is null) && from.AppRevision != to.AppRevision
                || !SameObservation(from.Observation, to.Observation)
                || from.Saved.Desired.Binding is not null && ResolveEffective(from.Saved.Desired, to.App, to.Observation) is null)
            { throw new InvalidOperationException("Source binding, app, account or catalogue is unavailable or changed. Nothing was rebound or substituted."); }
            return Issue(to, from.Saved.Desired, null, from);
        }
        catch
        {
            if (from is not null) { Discard(from); }
            if (to is not null) { Discard(to); }
            throw;
        }
    }

    public SessionProviderProposal SelectService(SessionProviderDraft draft, ProviderService service)
    {
        if (!ProviderProfileRules.ServiceChoices.Contains(service))
        { throw new InvalidOperationException("Choose a supported service for this session."); }
        return Issue(draft, new(service, draft.Saved.Desired.Model, draft.Saved.Desired.Reasoning, draft.Saved.Desired.Context, draft.Saved.Desired.Binding), SessionProviderField.Service);
    }

    public SessionProviderProposal Reset(SessionProviderDraft draft, SessionProviderField? field = null) =>
        field is { } selected ? Issue(draft, draft.Saved.Desired.Reset(selected), field)
            : Issue(draft, SessionProviderOverrides.Inherit, null, resetBaseline: SessionProviderBaseline.Capture(preferences.Load()));

    private ProviderProfilePreferences ReadLegacyDefaults(ProviderCatalogueObservation current) =>
        preferences.Load() ?? new(ProviderProfileRules.InitialService(current.Installation), []);

    public SessionProviderProposal SelectField(SessionProviderDraft draft, SessionProviderField field, ProviderChoiceId id)
    {
        var profileField = field switch
        {
            SessionProviderField.Model => ProviderProfileField.Model,
            SessionProviderField.Reasoning => ProviderProfileField.Reasoning,
            SessionProviderField.Context => ProviderProfileField.Context,
            _ => throw new InvalidDataException("Select a model, reasoning or context field; service has its own review."),
        };
        var current = draft.Catalogue;
        var effective = draft.Effective;
        var now = time.GetUtcNow();
        if (current is null || ProviderProfileRules.Capture(effective, current, now) is not { } snapshot)
        { throw new InvalidOperationException("No complete current effective session tuple. Reset unavailable overrides or review the complete profile; no choice was fabricated."); }
        var candidate = ProviderProfileRules.ReplaceField(snapshot, profileField, id);
        var model = ProviderProfileRules.Resolve(candidate, current, now)
            ?? throw new InvalidOperationException("The exact field choice is unavailable or incompatible with retained reasoning/context. Review the complete profile; no dependent choice was cleared.");
        return Select(draft, field, model, model.Reasoning.Single(option => option.Id == candidate.Reasoning),
            model.Context.Single(option => option.Id == candidate.Context));
    }

    public SessionProviderProposal Select(SessionProviderDraft draft, SessionProviderField? field,
        ProviderCatalogueModel model, ProviderProfileOption reasoning, ProviderProfileOption context)
    {
        var current = draft.Catalogue;
        var now = time.GetUtcNow();
        if (current is null || !current.IsCurrent(now)
            || !current.Models.Any(item => ReferenceEquals(item, model))
            || !model.Reasoning.Any(item => ReferenceEquals(item, reasoning))
            || !model.Context.Any(item => ReferenceEquals(item, context))
            || current.Service == ProviderService.Local && draft.Observation.Installation != LocalProviderInstallation.Installed)
        { throw new InvalidOperationException("Choose exact options from the current effective service/account/model catalogue."); }
        // The exact current model and options resolve at the same instant, so the explicit choice binds its model.
        var binding = ProviderProfileRules.Bind(
            new(current.Service, current.Account!, current.Revision, model.Id, reasoning.Id, context.Id), current, now)!;
        var desired = draft.Saved.Desired.Select(binding, field);
        // Preserved or inherited fields keep their own bindings, so the result must name the reviewed choice and still resolve.
        if (desired.ResolveDesired(draft.App) is not { } resulting || !ProviderProfileRules.SameChoice(resulting, binding)
            || ProviderProfileRules.Resolve(resulting, current, now) is null)
        { throw new InvalidOperationException("The sparse result does not resolve to the reviewed tuple. Reset dependent overrides or review the complete profile; inherited fields were not frozen."); }
        return Issue(draft, desired, field);
    }

    private SessionProviderProposal Issue(SessionProviderDraft draft, SessionProviderOverrides desired, SessionProviderField? field,
        SessionProviderDraft? source = null, SessionHostedProcessingAuthorization? hostedProcessing = null,
        ProviderProfileChangeKind kind = ProviderProfileChangeKind.UserSelection, SessionProviderBaseline? resetBaseline = null)
    {
        lock (gate)
        {
            if (applying || !drafts.Contains(draft) || source is not null && !drafts.Contains(source)
                || !draft.RemainsAdmitted() || source is not null && !source.RemainsAdmitted()
                || !drafts.Contains(draft) || source is not null && !drafts.Contains(source)
                || draft.Saved.Held || !draft.Saved.Session.IsActive || drafts.Count + proposals.Count >= 64)
            { throw new InvalidOperationException("Inspect an exact active session under current original-user admission before reviewing changes."); }
            var now = time.GetUtcNow();
            var expiresAt = new[]
            {
                now.AddMinutes(5), draft.Observation.Catalogues.Min(item => item.ValidUntil),
                source?.Observation.Catalogues.Min(item => item.ValidUntil) ?? DateTimeOffset.MaxValue,
            }.Min();
            if (expiresAt <= now) { throw new InvalidOperationException("The provider observation expired. Refresh before reviewing changes."); }
            var app = resetBaseline?.Read() ?? draft.App;
            var proposal = new SessionProviderProposal(draft, desired, field, ResolveEffective(desired, app, draft.Observation),
                expiresAt, source, hostedProcessing, kind, resetBaseline);
            proposals.Add(proposal);
            return proposal;
        }
    }

    private ProviderProfileTuple? ResolveEffective(SessionProviderOverrides policy, ProviderProfilePreferences app, ProviderCatalogueObservation observation) =>
        policy.Explain(app, observation, time.GetUtcNow()) == ProviderSelectionAvailability.Available ? policy.ResolveDesired(app) : null;

    public async Task<SessionProviderProfile> Confirm(SessionProviderProposal proposal, RequestOrigin origin,
        Func<bool> eligible, CancellationToken token)
    {
        lock (gate)
        {
            var issued = proposals.Remove(proposal);
            if (applying || !issued || proposal.Draft.Origin != origin || !ProposalLive(proposal))
            {
                if (issued)
                {
                    Discard(proposal.Draft);
                    if (proposal.Source is { } source) { Discard(source); }
                }
                throw new InvalidOperationException("Provider confirmation is stale, foreign or from another input origin.");
            }
            applying = true;
            applyingProposal = proposal;
        }
        try
        {
            return await workspace.ProviderProfileControl(proposal.Draft.Saved.Session.SessionId, origin, eligible, async (request, admitted) =>
            {
                using var activity = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Policy);
                try
                {
                    var current = await catalogue.ObserveAsync(token).ConfigureAwait(false);
                    var destination = await store.ReadProviderProfile(request.SessionId, token).ConfigureAwait(false);
                    if (!SameProfile(proposal.Draft.Saved, destination))
                    { throw new InvalidOperationException("The exact destination policy or lifecycle changed; review again."); }
                    if (proposal.Source is { } source)
                    {
                        var latest = await store.ReadProviderProfile(source.Saved.Session.SessionId, token).ConfigureAwait(false);
                        if (!SameProfile(source.Saved, latest))
                        { throw new InvalidOperationException("The exact source policy or lifecycle changed; nothing was copied."); }
                    }
                    var app = proposal.ResetBaseline?.Read() ?? destination.Baseline?.Read() ?? ReadLegacyDefaults(current);
                    bool DefaultsCurrent() => proposal.ResetBaseline is { } reset
                        ? SessionProviderBaseline.Capture(preferences.Load()) == reset
                        : destination.Baseline is not null && (proposal.Source is null || proposal.Source.Saved.Baseline is not null)
                            || appConfiguration.Get().Revision == proposal.Draft.AppRevision
                                && string.Equals(ReadLegacyDefaults(current).Serialize(), proposal.Draft.App.Serialize(), StringComparison.Ordinal);
                    bool CatalogueCurrent()
                    {
                        var latest = CatalogueRefresh?.Get().Observation ?? current;
                        var tuple = proposal.Desired.ResolveDesired(app);
                        return tuple is null ? SameObservation(proposal.Draft.Observation, latest)
                            : ProviderProfileRules.Resolve(tuple, latest.For(tuple.Service), time.GetUtcNow()) is not null
                                && (tuple.Service != ProviderService.Local || latest.Installation == LocalProviderInstallation.Installed);
                    }
                    bool Live() => admitted() && eligible()
                        && DefaultsCurrent()
                        && CatalogueCurrent()
                        && (proposal.Kind == ProviderProfileChangeKind.UserSelection
                            || PlanLegacyThinking(proposal.Draft, CatalogueRefresh?.Get().Observation ?? current) is { } upgraded
                                && string.Equals(upgraded.Serialize(), proposal.Desired.Serialize(), StringComparison.Ordinal))
                        && (proposal.Desired.Binding is null || ProviderProfileRules.Resolve(proposal.Desired.Binding,
                            current.For(proposal.Desired.Binding.Service), time.GetUtcNow()) is not null)
                        // Preference/admission callbacks may synchronously retire the review.
                        && ProposalLive(proposal) && IsApplying(proposal) && !token.IsCancellationRequested
                        && (!proposal.AuthorizesHostedProcessing || modes?.CanAuthorizeHostedProcessing(request.SessionId) == true);
                    if (!Live()) { throw new InvalidOperationException("App, account, catalogue, installation or original session review changed; no choice was substituted."); }
                    var result = await store.CommitProviderProfile(request, proposal.Draft.Saved,
                        new SessionProviderProfileUpdate(proposal.Desired, proposal.HostedProcessing, proposal.ResetBaseline), Live,
                        proposal.Source?.Saved, proposal.Kind, token).ConfigureAwait(false);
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
            lock (gate)
            {
                applying = false;
                applyingProposal = null;
                Discard(proposal.Draft);
                if (proposal.Source is { } source) { Discard(source); }
            }
        }
    }

    private bool IsApplying(SessionProviderProposal proposal)
    {
        lock (gate) { return ReferenceEquals(applyingProposal, proposal); }
    }

    private bool ProposalLive(SessionProviderProposal proposal)
    {
        if (time.GetUtcNow() >= proposal.ExpiresAt || !proposal.Draft.RemainsAdmitted()
            || proposal.Source is { } source && !source.RemainsAdmitted()) { return false; }
        lock (gate)
        {
            return drafts.Contains(proposal.Draft) && (proposal.Source is null || drafts.Contains(proposal.Source));
        }
    }

    internal static bool SameProfile(SessionProviderProfile expected, SessionProviderProfile current) =>
        !expected.Held && !current.Held && expected.Session == current.Session && expected.Revision == current.Revision
        && expected.HostedProcessing == current.HostedProcessing
        && expected.Baseline == current.Baseline
        && string.Equals(expected.Desired.Serialize(), current.Desired.Serialize(), StringComparison.Ordinal);

    private static bool SameObservation(ProviderCatalogueObservation before, ProviderCatalogueObservation after) =>
        before.Installation == after.Installation && before.Catalogues.All(previous =>
        {
            var current = after.For(previous.Service);
            return previous.Service == current.Service
            && previous.Account == current.Account && previous.Revision == current.Revision
            && previous.Status == current.Status
            && (previous.Status != ProviderCatalogueStatus.Current
                || previous.ObservedAt == current.ObservedAt && previous.ValidUntil == current.ValidUntil)
            && previous.Models.Count == current.Models.Count && previous.Models.Zip(current.Models).All(pair =>
                pair.First.Id == pair.Second.Id && pair.First.Selection == pair.Second.Selection
                && string.Equals(pair.First.Label, pair.Second.Label, StringComparison.Ordinal)
                && pair.First.Reasoning.SequenceEqual(pair.Second.Reasoning) && pair.First.Context.SequenceEqual(pair.Second.Context));
        });
}