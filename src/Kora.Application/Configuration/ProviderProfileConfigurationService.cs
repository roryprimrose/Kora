using Kora.Application.Communication;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Tools.Providers;

namespace Kora.Application.Configuration;

/// <summary>Explicit app-default configuration only. Selection never supplies authentication, egress or execution authority.</summary>
public sealed class ProviderProfileConfigurationService(
    IProviderProfilePreferences preferences, IProviderCapabilityCatalogue catalogue,
    AudioControlAdmission admission, ISecurityAuditLog auditLog, TimeProvider time,
    Func<ProviderProfileTuple, ProviderCapabilityCatalogue, ProviderProfileTuple?>? upgradeLegacy = null)
{
    private const int MaximumIssuedChoices = 64;
    private readonly Lock gate = new();
    private readonly Guid owner = Guid.NewGuid();
    private ProviderProfilePreferences? saved;
    private ProviderProfilePreferences? desired;
    private ProviderCatalogueObservation? observation;
    private IReadOnlyList<ProviderProfileChoice> choices = [];
    private readonly HashSet<ProviderProfileChoice> issued = [];
    private WorkSessionAuthorization? session;
    private RequestOrigin origin;
    private Func<bool>? remainsAdmitted;
    private long revision;
    private bool held = true;
    private bool applying;
    private string? recovery = "I check your AI services when you open Models or a session's model picker, because checking reads Ollama on this PC and your signed-in AI accounts. To check them again, "
        + Presentation.SettingsText.RefreshFromActionsMenu + ".";
    private ProviderSettingsSuggestion? suggestion;
    private ProviderProfilePreferences? displayPreferences;
    private bool displayHeld = true;

    public event EventHandler? Changed;
    public ProviderCatalogueRefreshService? CatalogueRefresh => catalogue as ProviderCatalogueRefreshService;
    internal bool ObserveCachedDisplay()
    {
        long expected;
        lock (gate)
        {
            if (applying) { return false; }
            expected = revision;
        }
        ProviderProfilePreferences? current;
        try { current = Read(); }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            lock (gate) { if (applying || revision != expected) { return false; } }
            throw;
        }
        lock (gate)
        {
            if (applying || revision != expected) { return false; }
            displayPreferences = current;
            displayHeld = false;
            return true;
        }
    }
    public ProviderSelectionSnapshot? CachedDisplay
    {
        get
        {
            lock (gate)
            {
                if (displayHeld || held && revision != 0 || CatalogueRefresh is not { } cache) { return null; }
                var current = cache.Get().Observation;
                return new(desired ?? displayPreferences ?? new ProviderProfilePreferences(Initial(current.Installation), []),
                    current, time.GetUtcNow());
            }
        }
    }
    internal ProviderSelectionSnapshot? Display
    {
        get
        {
            lock (gate)
            {
                return !held && desired is not null
                    ? new(desired, CurrentObservation, time.GetUtcNow()) : CachedDisplay;
            }
        }
    }
    private ProviderCatalogueObservation CurrentObservation => CatalogueRefresh?.Get().Observation ?? observation!;
    public event EventHandler? SuggestionChanged;
    internal TimeProvider Time => time;
    public ProviderProfilePreferences? Suggested
    {
        get { lock (gate) { return suggestion is { } current && time.GetUtcNow() < current.ExpiresAt ? current.Proposed : null; } }
    }

    public void DiscardSuggestion()
    {
        lock (gate) { suggestion = null; }
        SuggestionChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void WithdrawSuggestion(HostRequest source)
    {
        lock (gate)
        {
            if (suggestion is null || !ReferenceEquals(suggestion.Source, source)) { return; }
            suggestion = null;
        }
        SuggestionChanged?.Invoke(this, EventArgs.Empty);
    }

    public ProviderProfileChoice CreateSuggestionChoice()
    {
        lock (gate)
        {
            RequireDraft();
            var current = suggestion;
            if (current is null || time.GetUtcNow() >= current.ExpiresAt || !Same(current.Base, saved)
                || current.Input.Tuple is { } tuple
                    && (ProviderProfileRules.Resolve(tuple, observation!.For(tuple.Service), time.GetUtcNow()) is null
                        || tuple.Service == ProviderService.Local && observation.Installation != LocalProviderInstallation.Installed))
            { throw new InvalidOperationException("The provider suggestion expired or its saved/account/catalogue state changed. Request and review a new suggestion."); }
            // A model proposal is an inert snapshot tuple; confirming it is an explicit save of the bound model.
            var value = current.Input.Tuple is { } proposed
                ? current.Proposed.Select(BindReviewed(proposed, observation!.For(proposed.Service))) : current.Proposed;
            var choice = new ProviderProfileChoice(value, revision, owner, session!, origin, remainsAdmitted!,
                current.Input.Tuple, baseTuple: saved?.For(current.Input.Service), requiresConfirmation: true);
            Issue(choice);
            suggestion = null;
            SuggestionChanged?.Invoke(this, EventArgs.Empty);
            return choice;
        }
    }
    public IReadOnlyList<ProviderProfileChoice> Choices { get { lock (gate) { return choices; } } }

    /// <summary>Explains the saved app choice for an issued service choice, or null when that choice is no longer confirmed.</summary>
    public ProviderSelectionAvailability? ExplainSaved(ProviderProfileChoice choice)
    {
        lock (gate)
        {
            return CatalogueFor(choice) is null ? null
                : ProviderProfileRules.Explain(choice.Service, desired!.For(choice.Service),
                    CurrentObservation, time.GetUtcNow());
        }
    }

    /// <summary>True when the saved app choice still resolves but its model's notice or cost changed since it was chosen.</summary>
    public bool SavedChoiceChanged(ProviderProfileChoice choice)
    {
        lock (gate)
        {
            return CatalogueFor(choice) is { } current
                && ProviderProfileRules.PresentationChanged(desired!.For(choice.Service), current, time.GetUtcNow());
        }
    }

    public IReadOnlyList<ProviderCatalogueModel> Models
    {
        get
        {
            lock (gate)
            {
                var current = !held && desired is { Service: not ProviderService.Unset } ? CurrentObservation : null;
                return current is not null && (desired!.Service != ProviderService.Local || current.Installation == LocalProviderInstallation.Installed)
                    && current.For(desired!.Service).IsCurrent(time.GetUtcNow()) ? current.For(desired!.Service).Models : [];
            }
        }
    }

    public ProviderCapabilityCatalogue? CatalogueFor(ProviderProfileChoice choice)
    {
        lock (gate)
        {
            var service = choice.Tuple?.Service ?? choice.Service;
            return !held && issued.Contains(choice) && choice.Revision == revision && choice.RemainsAdmitted()
                && service != ProviderService.Unset ? CurrentObservation.For(service) : null;
        }
    }

    public IReadOnlyList<ProviderCatalogueModel> ModelsFor(ProviderProfileChoice choice)
    {
        lock (gate)
        {
            var current = CatalogueFor(choice);
            return current is not null && current.IsCurrent(time.GetUtcNow())
                && (current.Service != ProviderService.Local || CurrentObservation.Installation == LocalProviderInstallation.Installed)
                ? current.Models : [];
        }
    }

    public ProviderProfileConfigurationState Get()
    {
        lock (gate)
        {
            var current = CatalogueRefresh?.Get().Observation ?? observation;
            var tuple = desired is null ? null : desired.For(desired.Service);
            var effective = !held && desired is { Service: not ProviderService.Unset } && current is not null
                && (desired.Service != ProviderService.Local || current.Installation == LocalProviderInstallation.Installed)
                && ProviderProfileRules.Resolve(tuple, current.For(desired.Service), time.GetUtcNow()) is not null ? tuple : null;
            var status = held ? "AI service settings or their saved outcome could not be confirmed. Check your saved selections and refresh this setting; no replacement was selected."
                : desired!.Service == ProviderService.Unset ? "No default AI service is selected. Choose one in Settings, Models."
                : effective is not null ? "The selected account, model and options match the current model list. This does not by itself make the runtime ready or approve sending data."
                : current!.For(desired.Service).Status == ProviderCatalogueStatus.AuthenticationRequired
                    ? "Sign in to the selected service under Settings, Models. Sign-in does not approve a request or bypass its other checks."
                    : "Your provider and model choices are kept, but Kora doesn't have the current model list for that account. In Settings > Models, choose Refresh selected service from the For new chats actions menu.";
            return new(revision, saved, desired, effective, status, recovery,
                current?.Installation ?? LocalProviderInstallation.Unknown, !held);
        }
    }

    internal static bool Same(ProviderProfilePreferences? left, ProviderProfilePreferences? right) => string.Equals(left?.Serialize(), right?.Serialize(), StringComparison.Ordinal);
    private ProviderProfilePreferences? Read(bool readBack = false) => readBack ? preferences.ReadBack() : preferences.Load();
    private static ProviderService Initial(LocalProviderInstallation installation) =>
        ProviderProfileRules.InitialService(installation);

    /// <summary>Observes cached catalogues, or explicitly refreshes one service, and returns the confirmed observation.</summary>
    public async Task<ProviderSelectionSnapshot> RefreshAsync(RequestOrigin requestOrigin, Func<bool> eligible, CancellationToken token,
        ProviderService? refreshService = null)
    {
        if (refreshService is { } target && !ProviderProfileRules.ServiceChoices.Contains(target))
        { throw new InvalidOperationException("This service is no longer supported. Choose an available model in Settings > Models."); }
        Enter();
        var expected = 0L;
        try
        {
            await admission.RunObservedAsync(requestOrigin, eligible,
                cancellation => ObserveCatalogueAsync(refreshService, eligible, cancellation), (request, authority, current) =>
            {
                lock (gate)
                {
                    saved = Read();
                    desired = saved ?? new ProviderProfilePreferences(Initial(current.Installation), []);
                    observation = current;
                    revision = checked(revision + 1);
                    expected = revision;
                    session = authority;
                    origin = request.Origin;
                    remainsAdmitted = eligible;
                    choices = Array.AsReadOnly(ProviderProfileRules.ServiceChoices.Select(service =>
                        new ProviderProfileChoice(desired.Select(service), revision, owner, authority, request.Origin, eligible)).ToArray());
                    issued.Clear();
                    issued.UnionWith(choices);
                    return true;
                }

            }, token).ConfigureAwait(false);
            lock (gate)
            {
                if (expected != revision || !eligible() || token.IsCancellationRequested || !Same(Read(), saved))
                { throw new InvalidOperationException("Provider discovery or saved state changed before its completed receipt."); }
                held = false;
                recovery = null;
                Changed?.Invoke(this, EventArgs.Empty);
                return new ProviderSelectionSnapshot(desired!, observation!, time.GetUtcNow());
            }
        }
        catch
        {
            if (refreshService is not { } failedService || CatalogueRefresh?.Get() is not { } cached
                || cached.For(failedService).Phase != ProviderCatalogueRefreshPhase.Failed
                || !cached.Observation.For(failedService).IsCurrent(time.GetUtcNow()))
            { HoldUnavailable(); }
            throw;
        }
        finally { Exit(); }
    }

    private Task<ProviderCatalogueObservation> ObserveCatalogueAsync(ProviderService? refreshService,
        Func<bool> eligible, CancellationToken token) =>
        refreshService is null or ProviderService.Unset ? catalogue.ObserveAsync(token)
            : new ProviderRefresh().ExecuteAsync(catalogue, refreshService.Value, eligible, token);

    internal async Task<CapabilityReply> InvokeToolAsync(string id, string input, Func<bool> eligible, CancellationToken token)
    {
        var descriptor = ProviderSettingsTools.FindExact(id);
        if (descriptor is null) { return new(CapabilityOutcome.Denied, "unknown-provider-settings-tool"); }
        var parsed = CapabilityInputPolicy.Read(descriptor, input);
        if (parsed.DenialReason is { } denial) { return new(CapabilityOutcome.Denied, denial); }
        var issuer = HostActivity.RequireCurrent();
        if (issuer.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || issuer.Request.InvocationId is not null || !eligible())
        { return new(CapabilityOutcome.Denied, "original-private-provider-settings-input-required"); }
        Enter();
        try
        {
            var before = Read();
            bool Current() => eligible() && !token.IsCancellationRequested && !issuer.Activity!.IsStopped
                && issuer.Outcome == HostOperationOutcome.Unknown && Same(before, Read());
            var observed = await ObserveCatalogueAsync(id is ProviderSettingsTools.Refresh ? parsed.ProviderSettings!.Service : null,
                Current, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!Current()) { return new(CapabilityOutcome.Denied, "provider-settings-admission-changed"); }
            var now = time.GetUtcNow();
            var snapshot = new ProviderSettingsGet().Execute(before, observed, now);
            var request = parsed.ProviderSettings;
            var result = id switch
            {
                ProviderSettingsTools.Get => new ProviderSettingsResult(Settings: snapshot),
                ProviderSettingsTools.Models => new(Models: new ProviderModelsList().Execute(observed, request!, now)),
                ProviderSettingsTools.Model => new(Model: new ProviderModelGet().Execute(observed, request!, now)),
                ProviderSettingsTools.Refresh => new(Service: snapshot.Services.Single(item => item.Service == request!.Service)),
                _ => new(Proposal: new ProviderSettingsPropose().Execute(snapshot.Desired, observed, request!, now)),
            };
            if (!Current()) { return new(CapabilityOutcome.Denied, "provider-settings-admission-changed"); }
            var reply = new CapabilityReply(CapabilityOutcome.Succeeded, ProviderSettingsTools.ResultReason, ProviderSettings: result);
            if (!CapabilityReplyWire.IsWithinLimit(reply)) { return new(CapabilityOutcome.Failed, "provider-settings-output-limit-exceeded"); }
            if (result.Proposal is { } proposed)
            {
                var pending = new ProviderSettingsSuggestion(proposed, before, request!, now.AddMinutes(5), issuer.Request);
                lock (gate)
                {
                    if (!Current()) { return new(CapabilityOutcome.Denied, "provider-settings-admission-changed"); }
                    suggestion = pending;
                }
                SuggestionChanged?.Invoke(this, EventArgs.Empty);
                if (!Current())
                {
                    lock (gate) { if (ReferenceEquals(suggestion, pending)) { suggestion = null; } }
                    SuggestionChanged?.Invoke(this, EventArgs.Empty);
                    return new(CapabilityOutcome.Denied, "provider-settings-admission-changed");
                }
            }
            return reply;
        }
        finally { Exit(); }
    }

    public ProviderProfileChoice CreateTupleChoice(ProviderCatalogueModel model, ProviderProfileOption reasoning, ProviderProfileOption context,
        ProviderProfileChoice? serviceChoice = null)
    {
        lock (gate)
        {
            RequireDraft();
            var selected = serviceChoice ?? choices.Single(item => item.Service == desired!.Service);
            if (!ModelsFor(selected).Any(item => ReferenceEquals(item, model))
                || !model.Reasoning.Any(item => ReferenceEquals(item, reasoning)) || !model.Context.Any(item => ReferenceEquals(item, context)))
            { throw new InvalidOperationException("Choose exact model, reasoning and context IDs from the current service catalogue."); }
            var current = CatalogueFor(selected)!;
            var tuple = new ProviderProfileTuple(selected.Service, current.Account!, current.Revision, model.Id, reasoning.Id, context.Id);
            // The reviewed snapshot fences confirmation; the explicit save binds the chosen model.
            var choice = new ProviderProfileChoice(selected.Value.Select(BindReviewed(tuple, current)), revision, owner, session!, origin,
                remainsAdmitted!, tuple);
            Issue(choice);
            return choice;
        }
    }

    private ProviderProfileTuple BindReviewed(ProviderProfileTuple reviewed, ProviderCapabilityCatalogue current) =>
        ProviderProfileRules.Bind(reviewed, current, time.GetUtcNow())
            ?? throw new InvalidOperationException("The reviewed model is no longer current. Inspect and explicitly choose again.");

    internal ProviderProfileChoice CreateDefaultChoice(ProviderSelectionSnapshot displayed, ProviderService service,
        ProviderCatalogueModel model, ProviderProfileOption reasoning, ProviderProfileOption context)
    {
        lock (gate)
        {
            RequireDraft();
            var current = CurrentObservation;
            var previous = displayed.Observation.For(service);
            var offered = current.For(service);
            if (!Same(displayed.App, desired) || !Same(Read(), saved)
                || !previous.IsCurrent(time.GetUtcNow()) || previous.Account != offered.Account
                || !previous.Models.Any(item => ReferenceEquals(item, model))
                || !model.Reasoning.Any(item => ReferenceEquals(item, reasoning))
                || !model.Context.Any(item => ReferenceEquals(item, context))
                || service == ProviderService.Local && current.Installation != LocalProviderInstallation.Installed)
            { throw new InvalidOperationException("The displayed app choice, account or model changed. Choose a current model again."); }
            var tuple = new ProviderProfileTuple(service, previous.Account!, previous.Revision, model.Id, reasoning.Id, context.Id);
            var bound = BindReviewed(tuple, previous);
            if (ProviderProfileRules.Resolve(bound, offered, time.GetUtcNow()) is null)
            { throw new InvalidOperationException("The model or its options are no longer available for that account. Choose a current model again."); }
            var choice = new ProviderProfileChoice(desired!.Select(service).Select(bound), revision, owner, session!, origin,
                remainsAdmitted!, bound);
            Issue(choice);
            return choice;
        }
    }

    public ProviderProfileChoice CreateResetChoice(bool tupleOnly, ProviderProfileChoice? serviceChoice = null)
    {
        lock (gate)
        {
            RequireDraft();
            if (serviceChoice is not null && !issued.Contains(serviceChoice))
            { throw new InvalidOperationException("Selected service reset preview is stale or foreign."); }
            var value = tupleOnly ? desired!.Reset(serviceChoice?.Service ?? desired.Service) : desired!.Select(Initial(observation!.Installation));
            var choice = new ProviderProfileChoice(value, revision, owner, session!, origin, remainsAdmitted!,
                resetInstallation: tupleOnly ? null : observation!.Installation);
            Issue(choice);
            return choice;
        }
    }

    public ProviderCatalogueModel? SavedModelFor(ProviderProfileChoice choice)
    {
        lock (gate)
        {
            var current = CatalogueFor(choice);
            return current is null || current.Service == ProviderService.Local && CurrentObservation.Installation != LocalProviderInstallation.Installed
                ? null : ProviderProfileRules.Resolve(saved?.For(choice.Service), current, time.GetUtcNow());
        }
    }

    public ProviderProfileChoice CreateFieldChoice(ProviderProfileField field, ProviderChoiceId id,
        ProviderProfileChoice? serviceChoice = null)
    {
        lock (gate)
        {
            RequireDraft();
            var selected = serviceChoice ?? choices.Single(item => item.Service == desired!.Service);
            if (SavedModelFor(selected) is null || !Same(Read(), saved))
            { throw new InvalidOperationException("An exact current saved complete tuple is required. Use the complete settings.providers.profile draft/save to choose all dependent fields."); }
            var current = CatalogueFor(selected)!;
            var baseTuple = saved!.For(selected.Service)!;
            // SavedModelFor resolved the saved tuple, so its current snapshot exists.
            var tuple = ProviderProfileRules.ReplaceField(ProviderProfileRules.Capture(baseTuple, current, time.GetUtcNow())!, field, id);
            if (ProviderProfileRules.Resolve(tuple, current, time.GetUtcNow()) is null)
            { throw new InvalidOperationException("The proposed field and retained reasoning/context IDs are not a supported complete tuple. Use the complete settings.providers.profile draft/save; no defaults or substitutes were selected."); }
            // Editing another service's tuple must not change the desired default service.
            var choice = new ProviderProfileChoice(desired!.Select(BindReviewed(tuple, current)), revision, owner, session!, origin, remainsAdmitted!,
                tuple, field: field, baseTuple: baseTuple);
            Issue(choice);
            return choice;
        }
    }

    private void RequireDraft()
    {
        // Only completed discovery/confirmation clears held after atomically populating the complete draft.
        if (held || applying || !remainsAdmitted!())
        { throw new InvalidOperationException("Inspect provider profiles again under current original-user admission."); }
    }
    private void Issue(ProviderProfileChoice choice)
    {
        if (issued.Count >= MaximumIssuedChoices)
        { throw new InvalidOperationException("Provider draft capacity is reached. Explicitly refresh; no preview is silently evicted."); }
        issued.Add(choice);
    }

    public Task<bool> SelectAsync(ProviderProfileChoice choice, long callRevision, RequestOrigin requestOrigin,
        SecurityAuditInitiator initiator, CallCommunicationPolicy policy, Func<bool> eligible, CancellationToken token)
    {
        if (initiator is not (SecurityAuditInitiator.LocalUser or SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || initiator == SecurityAuditInitiator.VoiceCommand && requestOrigin != RequestOrigin.ActivatedVoice
            || choice.Kind != ProviderProfileChangeKind.UserSelection)
        { throw new InvalidOperationException("Provider profile writes require original user initiation and explicit app scope."); }
        return SelectCoreAsync(choice, callRevision, requestOrigin, initiator, policy, eligible, token);
    }

    /// <summary>Upgrades one proven legacy choice during admitted visible native preparation, not a simulated click.</summary>
    public async Task<bool> UpgradeLegacyThinkingAsync(long callRevision, CallCommunicationPolicy policy,
        Func<bool> visibleNativeHost, CancellationToken token)
    {
        var issuer = HostActivity.RequireCurrent();
        var sourceActivity = issuer.Activity!;
        if (sourceActivity.IsStopped || issuer.Request.Origin != RequestOrigin.LocalUi || issuer.Request.InvocationId is not null
            || issuer.Outcome != HostOperationOutcome.Unknown || !visibleNativeHost())
        { throw new InvalidOperationException("Thinking migration requires the current private visible native host."); }
        bool CurrentNativeHost() => !sourceActivity.IsStopped && issuer.Outcome == HostOperationOutcome.Unknown
            && visibleNativeHost() && !token.IsCancellationRequested;
        lock (gate)
        {
            if (applying || held && revision != 0)
            { throw new InvalidOperationException("Provider state is unconfirmed; inspect its outcome before another thinking upgrade."); }
        }
        var current = await catalogue.ObserveAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!CurrentNativeHost()) { throw new InvalidOperationException("The original native migration source retired during observation."); }
        var before = Read();
        if (before?.For(ProviderService.Local) is not { } previous
            || PlanLegacyThinking(previous, current) is null) { return false; }
        await RefreshAsync(RequestOrigin.LocalUi, CurrentNativeHost, token).ConfigureAwait(false);
        ProviderProfileChoice choice;
        lock (gate)
        {
            RequireDraft();
            if (!Same(before, saved) || PlanLegacyThinking(previous, CurrentObservation) is not { } upgraded)
            { throw new InvalidOperationException("The legacy model or saved choice changed before migration issuance."); }
            choice = new(desired!.Select(upgraded), revision, owner, session!, RequestOrigin.LocalUi, CurrentNativeHost,
                ProviderProfileRules.Capture(upgraded, CurrentObservation.For(ProviderService.Local), time.GetUtcNow()),
                baseTuple: previous, kind: ProviderProfileChangeKind.LegacyOllamaThinkingDefaultV1);
            Issue(choice);
        }
        if (!await SelectCoreAsync(choice, callRevision, RequestOrigin.LocalUi, SecurityAuditInitiator.System,
            policy, CurrentNativeHost, token).ConfigureAwait(false))
        { throw new InvalidOperationException("The verified thinking upgrade was not saved under the current call and private host policy."); }
        return true;
    }

    internal ProviderProfileTuple? PlanLegacyThinking(ProviderProfileTuple previous, ProviderCatalogueObservation current)
    {
        if (current.Installation != LocalProviderInstallation.Installed || previous.Service != ProviderService.Local
            || previous.ModelBinding is null || previous.Reasoning.Value is not "off")
        { return null; }
        var local = current.For(ProviderService.Local);
        if (!local.IsCurrent(time.GetUtcNow()) || upgradeLegacy?.Invoke(previous, local) is not { } upgraded
            || upgraded.Service != previous.Service || upgraded.Account != previous.Account || upgraded.Model != previous.Model
            || upgraded.Context != previous.Context || upgraded.Reasoning.Value is not "default"
            || ProviderProfileRules.Resolve(upgraded, local, time.GetUtcNow()) is null)
        { return null; }
        return upgraded;
    }

    private bool MigrationCurrent(ProviderProfileChoice choice, ProviderCatalogueObservation current) =>
        choice.Kind == ProviderProfileChangeKind.UserSelection
        || choice.BaseTuple is { } previous && PlanLegacyThinking(previous, current) is { } upgraded
            && ProviderProfileRules.SameChoice(upgraded, choice.Tuple)
            && upgraded.ModelBinding == choice.Value.For(ProviderService.Local)!.ModelBinding;

    private async Task<bool> SelectCoreAsync(ProviderProfileChoice choice, long callRevision, RequestOrigin requestOrigin,
        SecurityAuditInitiator initiator, CallCommunicationPolicy policy, Func<bool> eligible, CancellationToken token)
    {
        Enter();
        var expected = 0L;
        try
        {
            var accepted = await admission.RunObservedAsync(requestOrigin, eligible, catalogue.ObserveAsync, (request, authority, current) =>
            {
                lock (gate)
                {
                    if (held || !issued.Contains(choice) || choice.Owner != owner || choice.Session != authority || choice.Revision != revision
                        || choice.Origin != request.Origin || !choice.RemainsAdmitted() || !Same(Read(), saved) || !MigrationCurrent(choice, current)
                        || choice.Tuple is { } tuple && ProviderProfileRules.Resolve(tuple, current.For(tuple.Service), time.GetUtcNow()) is null)
                    { throw new InvalidOperationException("Provider preview, account, catalogue, saved state or session/generation changed. Inspect and explicitly choose again."); }
                    if (choice.Tuple?.Service == ProviderService.Local && current.Installation != LocalProviderInstallation.Installed)
                    { throw new InvalidOperationException("Local installation is missing or unknown; retain desired selections without activating a tuple."); }
                    if (choice.ResetInstallation is { } reset && reset != current.Installation)
                    { throw new InvalidOperationException("Installation observation changed since the app-default reset preview."); }
                    var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ConfigurationWrite,
                        choice.Field switch
                        {
                            ProviderProfileField.Model => "configuration.provider-profile.model",
                            ProviderProfileField.Reasoning => "configuration.provider-profile.reasoning",
                            ProviderProfileField.Context => "configuration.provider-profile.context",
                            _ => "configuration.provider-profile",
                        }, SecurityAuditOutcome.Requested,
                        request.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : initiator, "preferences.device-local",
                        reasonCode: ProviderProfileChanges.Reason(choice.Kind));
                    auditLog.Write(audit);
                    var denied = policy.CommitVoiceSetting(request.Origin, callRevision,
                        () => ReferenceEquals(HostActivity.RequireCurrent().Request, request) && eligible() && !token.IsCancellationRequested
                            && choice.Revision == revision && choice.RemainsAdmitted() && Same(Read(), saved)
                            && MigrationCurrent(choice, CatalogueRefresh?.Get().Observation ?? current)
                            && (choice.Tuple is null || ProviderProfileRules.Resolve(choice.Tuple, current.For(choice.Tuple.Service), time.GetUtcNow()) is not null),
                        () =>
                        {
                            held = true;
                            try
                            {
                                preferences.BeginWrite();
                                preferences.Save(choice.Value);
                                if (!Same(Read(readBack: true), choice.Value)) { throw new InvalidDataException("Provider profile readback does not match the exact preview."); }
                            }
                            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
                            {
                                auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Failed,
                                    exception is UnauthorizedAccessException ? "access-denied" : "invalid-or-io"));
                                throw;
                            }
                            auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Succeeded, ProviderProfileChanges.Reason(choice.Kind)));
                            if (revision != choice.Revision) { throw new InvalidOperationException("Provider profile changed during terminal audit."); }
                            saved = desired = choice.Value;
                            observation = current;
                            revision = checked(revision + 1);
                            expected = revision;
                            choices = [];
                            issued.Clear();
                        });
                    if (denied is { } reason)
                    { auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Denied, reason.ToString().ToLowerInvariant())); return false; }
                    return true;
                }
            }, token).ConfigureAwait(false);
            if (!accepted) { return false; }
            if (!eligible() || token.IsCancellationRequested) { throw new InvalidOperationException("Provider profile completion admission changed."); }
            var completed = await catalogue.ObserveAsync(token).ConfigureAwait(false);
            lock (gate)
            {
                if (expected != revision || !eligible() || token.IsCancellationRequested || !Same(Read(readBack: true), choice.Value)
                    || choice.ResetInstallation is { } reset && reset != completed.Installation
                    || choice.Tuple?.Service == ProviderService.Local && completed.Installation != LocalProviderInstallation.Installed
                    || choice.Tuple is { } tuple && ProviderProfileRules.Resolve(tuple, completed.For(tuple.Service), time.GetUtcNow()) is null
                    || !MigrationCurrent(choice, completed))
                { throw new InvalidOperationException("Provider profile/account/catalogue changed before confirmation."); }
                preferences.ConfirmWrite(() =>
                {
                    if (!Same(Read(), choice.Value) || expected != revision || !eligible() || token.IsCancellationRequested
                        || !MigrationCurrent(choice, CatalogueRefresh?.Get().Observation ?? completed))
                    { throw new InvalidDataException("Provider profile confirmation is no longer exact/current."); }
                });
                observation = completed;
                displayPreferences = choice.Value;
                displayHeld = false;
                held = false;
                recovery = null;
                Changed?.Invoke(this, EventArgs.Empty);
            }
            return true;
        }
        catch { HoldUnavailable(); throw; }
        finally { Exit(); }
    }

    // The turn consumer observes again; settings snapshots are never dispatch or account authority.
    internal async Task<ProviderProfileTuple> CaptureRetryAsync(ProviderService service, ConversationRetryModel original,
        CancellationToken token)
    {
        var current = (await catalogue.ObserveAsync(token).ConfigureAwait(false)).For(service);
        token.ThrowIfCancellationRequested();
        return current.Account is { } account
            && ProviderProfileRules.Capture(new(service, account, current.Revision, original.Model, original.Reasoning,
                original.Context, original.Binding), current, time.GetUtcNow()) is { } captured
            ? captured : throw new InvalidOperationException("The original account, model or options are unavailable.");
    }

    internal Task<(ProviderProfileTuple? Tuple, ModelProviderSelection? Selection, Func<bool> Current, ProviderModelBinding? Binding)> ResolveTurnAsync(
        Func<bool> eligible, SessionProviderProfile profile, CancellationToken token,
        ProviderService? reviewedService = null, ProviderProfileTuple? localRequest = null,
        Hosting.ScheduledConversation? scheduled = null) =>
        ResolveTurnAsync(eligible, profile.Desired, token, reviewedService, localRequest, profile.Baseline, scheduled);

    internal async Task<(ProviderProfileTuple? Tuple, ModelProviderSelection? Selection, Func<bool> Current, ProviderModelBinding? Binding)> ResolveTurnAsync(
        Func<bool> eligible, SessionProviderOverrides overrides, CancellationToken token,
        ProviderService? reviewedService = null, ProviderProfileTuple? localRequest = null, SessionProviderBaseline? baseline = null,
        Hosting.ScheduledConversation? scheduled = null)
    {
        if (!eligible()) { throw new InvalidOperationException("Provider profile host admission is closed."); }
        var current = scheduled?.PrivateMetadata?.Observation ?? await catalogue.ObserveAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (baseline is null && applying || !eligible() || token.IsCancellationRequested)
            { throw new InvalidOperationException("Provider profile admission changed during observation."); }
            var value = baseline is null ? Read() : null;
            var resolved = baseline?.Read() ?? value ?? new ProviderProfilePreferences(Initial(current.Installation), []);
            if (localRequest is not null && localRequest.Service is not (ProviderService.Local or ProviderService.Copilot or ProviderService.Claude))
            { throw new InvalidOperationException("Request-only selection requires an existing Local, Copilot or Claude route."); }
            var service = localRequest?.Service ?? reviewedService ?? overrides.EffectiveService(resolved);
            var tuple = localRequest ?? (reviewedService is null || overrides.EffectiveService(resolved) == service
                ? overrides.ResolveDesired(resolved) : resolved.For(service));
            var model = service == ProviderService.Unset
                || service == ProviderService.Local && current.Installation != LocalProviderInstallation.Installed
                ? null : ProviderProfileRules.Resolve(tuple, current.For(service), time.GetUtcNow());
            var expected = revision;
            bool Current() => eligible() && (baseline is not null || !applying && revision == expected && Same(Read(), value))
                && model is not null && current.For(service).IsCurrent(time.GetUtcNow());
            // Turns carry the exact snapshot they were admitted against, never a saved model binding.
            return (model is null ? null : ProviderProfileRules.Capture(tuple, current.For(service), time.GetUtcNow()), model?.Selection, Current, model?.Binding);
        }
    }

    private void Enter()
    {
        lock (gate)
        {
            if (applying) { throw new InvalidOperationException("Provider profile operation is already committing."); }
            applying = true;
        }
    }
    internal async Task<bool> ValidateTurnAsync(ProviderProfileTuple tuple, CancellationToken token,
        ProviderModelBinding? capturedBinding = null, Hosting.ScheduledConversation? scheduled = null)
    {
        if (scheduled is not null && !scheduled.ModelCurrent()) { return false; }
        var current = scheduled?.PrivateMetadata?.Observation ?? await catalogue.ObserveAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        // Only an already admitted turn supplies this immutable model binding; saved legacy tuples still require their catalogue revision.
        return (tuple.Service != ProviderService.Local || current.Installation == LocalProviderInstallation.Installed)
            && ProviderProfileRules.Resolve(capturedBinding is null ? tuple
                : tuple with { CatalogueRevision = default, ModelBinding = capturedBinding },
                current.For(tuple.Service), time.GetUtcNow()) is not null;
    }
    private void Exit() { lock (gate) { applying = false; } }
    public void HoldUnavailable()
    {
        lock (gate)
        {
            held = true;
            recovery = "Provider profile state/evidence is unconfirmed. Inspect saved selections and audit/control receipts before explicit repair and refresh; no fallback or retry.";
            choices = [];
            issued.Clear();
            revision = checked(revision + 1);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
