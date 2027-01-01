using System.Globalization;
using Kora.Application.Configuration;
using Kora.Core.Configuration;
using Kora.Core.Providers;
using RecoveryAction = Kora.Application.Presentation.ChatModelGroup.RecoveryAction;

namespace Kora.Application.Presentation;

/// <summary>
/// Builds model picker presentation shared by the composer and Settings. Display only: picks are planned by the
/// session owner or fill the Settings draft, and pins only order rows.
/// </summary>
internal static class ChatModelPicker
{
    internal const string OllamaNotVerified = "Ollama is installed, but Kora couldn't verify the running app and its model list. "
        + "Check Readiness, then choose Refresh Ollama models in the actions menu.";
    internal const string OllamaEmpty = "Ollama reported no available models. Check Readiness, then choose Refresh Ollama models in the actions menu.";
    internal const string OllamaUnknown = "Kora couldn't verify the Ollama installation. Open Readiness to check it.";

    public static string ChipLabel(SessionProviderDraft? draft)
    {
        if (draft is null) { return "Model"; }
        if (draft.Saved.Held)
        { return SessionProviderProfileConfigurationService.RequiresFreshPick(draft) ? "Choose a model again" : "Model change held"; }
        if (draft.Availability is ProviderSelectionAvailability.ServiceUnset or ProviderSelectionAvailability.NoSavedChoice)
        { return "Choose a model"; }
        if (draft.Availability != ProviderSelectionAvailability.Available) { return "Model unavailable"; }
        // Inspection derives Effective from the same Available verdict.
        var tuple = draft.Effective!;
        var model = draft.Observation.For(tuple.Service).Models.Single(item => item.Id == tuple.Model);
        var reasoning = model.Reasoning.Single(option => option.Id == tuple.Reasoning);
        var thinking = tuple.Service == ProviderService.Local ? reasoning.Id.Value switch
        {
            "off" => "Thinking off",
            "default" => "Thinking: model default",
            _ => reasoning.Label,
        } : reasoning.Label;
        return ShortService(tuple.Service) + " · " + model.Label + " · " + thinking
            + (ModelSelectionText.ChangedSinceChosen(draft) ? " · Changed" : string.Empty);
    }

    /// <summary>
    /// Composer groups for one inspected chat draft. Pins are null when the saved list is unreadable.
    /// A seeded on-device default permits explicit processing review; independent restrictions disable online rows.
    /// </summary>
    public static IReadOnlyList<ChatModelGroup> Build(SessionProviderDraft draft, string? search, PinnedModels? pins, ModelPickerSections sections,
        ProviderCatalogueRefreshState? refresh = null, Func<ProviderService, HostedModelAccount>? account = null)
    {
        var query = search?.Trim() ?? string.Empty;
        var groups = new List<ChatModelGroup>();
        foreach (var service in ProviderProfileRules.ActiveServices)
        {
            var title = SettingsText.Service(service) + (service == ProviderService.Local ? string.Empty : " · Online");
            var state = ProviderProfileRules.Explain(service, null, draft.Observation, draft.ObservedAt);
            var listable = state == ProviderSelectionAvailability.NoSavedChoice;
            var blocked = draft.OnDeviceOnly && !draft.CanAuthorizeHostedProcessing && SessionProviderProfileConfigurationService.IsHosted(service)
                ? ModelSelectionText.OnDeviceOnlyReason : null;
            var appTuple = draft.App.For(service);
            var appState = ProviderProfileRules.Explain(service, appTuple, draft.Observation, draft.ObservedAt);
            var appModel = appState == ProviderSelectionAvailability.Available ? appTuple!.Model : null;
            var hosted = service is ProviderService.Copilot or ProviderService.Claude;
            var hasModels = listable && draft.Observation.For(service).Models.Count != 0;
            // Without a live catalogue the absence of a saved starting choice is still known independently.
            var showDefault = !hosted || hasModels || refresh is null && appTuple is null;
            IReadOnlyList<ChatModelRow> defaults = query.Length == 0 && showDefault
                ? [AppDefaultRow(draft, service, appTuple, appState, blocked ?? (SessionProviderProfileConfigurationService.RequiresFreshPick(draft)
                    ? "choose a specific model to replace the unconfirmed choice" : null))] : [];
            var (pinned, other) = Sections(service, listable ? draft.Observation.For(service).Models : [], listable, pins, query, model =>
            {
                var current = draft.Effective is { } effective && effective.Service == service && effective.Model == model.Id;
                return (Marks(("Starting model", model.Id == appModel), ("Current", current)), current);
            }, draft.Observation, blocked);
            if (query.Length != 0 && pinned.Count == 0 && other.Count == 0) { continue; }
            var recovery = RecoveryAction.None;
            string? status;
            if (hosted && !hasModels)
            {
                (status, recovery) = HostedStatus(service, state, refresh?.For(service), account?.Invoke(service) ?? HostedModelAccount.Unknown);
            }
            else if (!listable) { status = ModelSelectionText.Unavailable(SettingsText.Service(service), service, state); }
            else if (hosted && refresh?.For(service).Failure is not null)
            {
                status = "Kora couldn't refresh the model list. You can still use the last checked list while it's valid.";
                recovery = RecoveryAction.CheckAvailability;
            }
            else { status = null; }
            if (blocked is not null)
            {
                status = ModelSelectionText.OnlineServiceInOnDeviceChat(service, state, status);
                recovery = RecoveryAction.None;
            }
            groups.Add(new(service, title, status, defaults, pinned, other, query.Length != 0, sections)
            { Recovery = recovery, Session = draft.Saved.Session });
        }
        return groups;
    }

    private static (string Status, RecoveryAction Recovery) HostedStatus(ProviderService service,
        ProviderSelectionAvailability state, ProviderCatalogueServiceState? refresh, HostedModelAccount account)
    {
        var settings = "Settings > Models > " + SettingsText.Service(service);
        if (account == HostedModelAccount.SettingsUnknown)
        { return ("Kora couldn't confirm whether online models are allowed. Check Settings > Models.", RecoveryAction.None); }
        if (account == HostedModelAccount.OnlineDisabled)
        { return ("Online models are off. Turn on Allow online models in Settings > Models > All chats.", RecoveryAction.None); }
        if (refresh?.Phase == ProviderCatalogueRefreshPhase.WaitingForAdmission)
        { return ("Kora needs private access to check models. Unlock the window that owns this session.", RecoveryAction.None); }
        if (account == HostedModelAccount.Unavailable)
        { return ($"Kora can't access this account. Check {settings}.", RecoveryAction.None); }
        if (account == HostedModelAccount.CliRequired)
        { return ($"Kora needs a verified GitHub Copilot CLI. Check its setup in {settings}.", RecoveryAction.None); }
        if (account == HostedModelAccount.SigningIn)
        { return ($"GitHub sign-in is in progress. Follow the instructions in {settings}.", RecoveryAction.None); }
        if (account == HostedModelAccount.SignInAgain)
        { return ("Kora can't use the saved sign-in.", RecoveryAction.SignInAgain); }
        if (account == HostedModelAccount.SignedOut)
        { return ("You're not signed in.", RecoveryAction.SignIn); }
        if (refresh?.Phase == ProviderCatalogueRefreshPhase.Refreshing)
        { return ("Kora is checking the model list. Models will appear here when the check finishes.", RecoveryAction.None); }
        if (refresh is null)
        {
            return (state == ProviderSelectionAvailability.SignInRequired
                ? $"Sign in under {settings} to see models."
                : $"Kora couldn't load the model list. Check {settings}.", RecoveryAction.None);
        }
        var message = refresh.Phase switch
        {
            ProviderCatalogueRefreshPhase.NotLoaded => "Kora hasn't checked the model list yet.",
            ProviderCatalogueRefreshPhase.Failed => "Kora couldn't refresh the model list.",
            _ when state == ProviderSelectionAvailability.NoSavedChoice => "This service offered no models at the last check.",
            _ when account == HostedModelAccount.SignedIn => "You're signed in, but Kora couldn't load the model list.",
            _ => "Kora couldn't confirm which models are available.",
        };
        return (message, RecoveryAction.CheckAvailability);
    }

    /// <summary>
    /// Settings app-default mode: one service's current models with no default row. The saved default and the
    /// draft's selected model are marked; selection only fills the draft.
    /// </summary>
    public static ChatModelGroup ServiceGroup(ProviderService service, IReadOnlyList<ProviderCatalogueModel> models,
        ProviderChoiceId? savedModel, ProviderChoiceId? selectedModel, string? search, PinnedModels? pins, ModelPickerSections sections)
    {
        var query = search?.Trim() ?? string.Empty;
        var (pinned, other) = Sections(service, models, models.Count != 0, pins, query, model =>
            (Marks(("Saved default", model.Id == savedModel), ("Selected", model.Id == selectedModel && model.Id != savedModel)),
                model.Id == selectedModel));
        return new(service, SettingsText.Service(service), null, [], pinned, other, query.Length != 0, sections);
    }

    public static IReadOnlyList<ChatModelGroup> SettingsGroups(ProviderSelectionSnapshot snapshot, string? search,
        PinnedModels? pins, ModelPickerSections sections, ProviderCatalogueRefreshState? refresh, ModelExecutionSettings? execution,
        ProviderService? onlyService = null)
    {
        var query = search?.Trim() ?? string.Empty;
        var groups = new List<ChatModelGroup>();
        var allPinned = new List<ChatModelRow>();
        foreach (var service in ProviderProfileRules.ActiveServices)
        {
            if (onlyService is not null && onlyService != service) { continue; }
            var status = SettingsServiceStatus(snapshot, service, refresh, execution);
            var models = execution is null || (service == ProviderService.Local ? !execution.LocalModelsEnabled : !execution.HostedModelsEnabled)
                ? [] : snapshot.Models(service);
            var saved = snapshot.DefaultModel(service);
            var (pinned, other) = Sections(service, models, models.Count != 0, pins,
                SettingsText.Service(service).Contains(query, StringComparison.OrdinalIgnoreCase) ? string.Empty : query, model =>
                {
                    var current = snapshot.App.Service == service && saved?.Id == model.Id;
                    return (Marks(("For new chats", current), ("Saved for this provider", !current && saved?.Id == model.Id)), current);
                }, snapshot.Observation);
            ChatModelRow Capture(ChatModelRow row) => row with
            {
                Badges = SettingsText.Service(service) + (row.Badges.Length == 0 ? string.Empty : " · " + row.Badges),
                Unavailable = row.Enabled ? null : status ?? row.Unavailable,
                SettingsSnapshot = snapshot,
            };
            allPinned.AddRange(pinned.Select(Capture));
            if (query.Length == 0 || other.Count != 0)
            {
                groups.Add(new(service, SettingsText.Service(service), status ?? (models.Count == 0
                    ? "No models are offered. Check this service's account or installed models, then use Refresh." : null),
                    [], [], [.. other.Select(Capture)], query.Length != 0, sections, settings: true));
            }
        }
        if (allPinned.Count != 0)
        { groups.Insert(0, new(ProviderService.Unset, "Pinned", null, [], [], allPinned, query.Length != 0, sections, settings: true)); }
        return groups;
    }

    private static string? SettingsServiceStatus(ProviderSelectionSnapshot snapshot, ProviderService service,
        ProviderCatalogueRefreshState? refresh, ModelExecutionSettings? execution)
    {
        if (execution is null) { return "Model settings aren't confirmed. Check AI model access in Settings before choosing a model."; }
        if (service == ProviderService.Local ? !execution.LocalModelsEnabled : !execution.HostedModelsEnabled)
        { return (service == ProviderService.Local ? "On-device models are turned off." : "Online models are turned off.")
            + (service == ProviderService.Local ? " Turn on Allow on-device models under Models > Ollama."
                : " Turn on Allow online models under Models > All chats."); }
        var current = snapshot.Observation.For(service);
        var phase = refresh?.For(service).Phase;
        if (phase is ProviderCatalogueRefreshPhase.NotLoaded or ProviderCatalogueRefreshPhase.Refreshing)
        { return "Checking this service in the background. Your saved default is unchanged."; }
        if (current.IsCurrent(snapshot.ObservedAt)
            && (service != ProviderService.Local || snapshot.Observation.Installation == LocalProviderInstallation.Installed))
        {
            if (refresh?.For(service).Failure is { } lastFailure) { return lastFailure; }
            return service == ProviderService.Local && current.Models.Count == 0 ? OllamaEmpty : null;
        }
        if (current.Status == ProviderCatalogueStatus.AuthenticationRequired)
        { return $"Sign in under Models > {SettingsText.Service(service)} to see this service's models."; }
        if (phase == ProviderCatalogueRefreshPhase.WaitingForAdmission)
        { return "Private access isn't available. Unlock the window that owns Settings to see this service's models."; }
        if (refresh?.For(service).Failure is { } failure) { return failure; }
        if (service == ProviderService.Local && current.Status == ProviderCatalogueStatus.Unavailable)
        {
            if (snapshot.Observation.Installation == LocalProviderInstallation.Installed) { return OllamaNotVerified; }
            if (snapshot.Observation.Installation == LocalProviderInstallation.Unknown) { return OllamaUnknown; }
        }
        return ModelSelectionText.Unavailable(SettingsText.Service(service), service,
            ProviderProfileRules.Explain(service, null, snapshot.Observation, snapshot.ObservedAt));
    }

    internal static IOrderedEnumerable<ProviderCatalogueModel> OrderForDisplay(IEnumerable<ProviderCatalogueModel> models,
        ProviderCatalogueObservation? observation) =>
        models.OrderBy(model => model.IsDeprecated)
            .ThenByDescending(model => model.ReleasedAt ?? observation?.FirstSeen(model) ?? DateTimeOffset.MinValue)
            .ThenBy(model => model.Label, StringComparer.OrdinalIgnoreCase)
            .ThenBy(model => model.Id.Value, StringComparer.Ordinal);

    private static (IReadOnlyList<ChatModelRow> Pinned, IReadOnlyList<ChatModelRow> Other) Sections(ProviderService service,
        IReadOnlyList<ProviderCatalogueModel> models, bool listable, PinnedModels? pins, string query,
        Func<ProviderCatalogueModel, (string[] Marks, bool Current)> describe, ProviderCatalogueObservation? observation = null,
        string? blocked = null)
    {
        bool Matches(string label, ProviderChoiceId id) => query.Length == 0 || label.Contains(query, StringComparison.OrdinalIgnoreCase)
            || id.Value.Contains(query, StringComparison.OrdinalIgnoreCase);
        ChatModelRow Row(ProviderCatalogueModel model)
        {
            var (marks, current) = describe(model);
            string[] cost = model.CostMultiplier is { } multiplier ? [multiplier.ToString("0.##", CultureInfo.InvariantCulture) + "×"] : [];
            string[] unavailable = blocked is null ? [] : ["Unavailable"];
            return new(service, model, model.Label, ModelSelectionText.Notice(model.Notice, CultureInfo.CurrentCulture),
                string.Join(" · ", cost.Concat(marks).Concat(unavailable)), current,
                blocked is null, pins?.Contains(service, model.Id) == true, null, pins is not null, blocked);
        }
        var pinnedIds = pins?.For(service) ?? [];
        var pinned = new List<ChatModelRow>();
        foreach (var id in pinnedIds)
        {
            var model = models.FirstOrDefault(item => item.Id == id);
            if (!Matches(model?.Label ?? id.Value, id)) { continue; }
            pinned.Add(model is not null ? Row(model) : MissingPinRow(service, id, listable));
        }
        var other = OrderForDisplay(models.Where(model => !pinnedIds.Contains(model.Id) && Matches(model.Label, model.Id)), observation)
            .Select(Row).ToArray();
        return (pinned, other);
    }

    // A pin is only a remembered ID; when the catalogue doesn't offer it the row says so and is never selectable.
    private static ChatModelRow MissingPinRow(ProviderService service, ProviderChoiceId id, bool listable) =>
        new(service, null, id.Value, SettingsText.Service(service) + (listable ? " no longer offers this model." : "'s model list isn't available right now."),
            "Unavailable", false, false, true, id, true);

    private static string[] Marks(params (string Mark, bool Applies)[] marks) =>
        [.. marks.Where(item => item.Applies).Select(item => item.Mark)];

    private static ChatModelRow AppDefaultRow(SessionProviderDraft draft, ProviderService service, ProviderProfileTuple? appTuple,
        ProviderSelectionAvailability appState, string? blocked)
    {
        // The label already states the reason, so it is also the accessible name.
        if (blocked is not null) { return new(service, null, "Starting model · unavailable: " + blocked, null, string.Empty, false, false); }
        var available = appState == ProviderSelectionAvailability.Available;
        var label = available
            ? "Starting model · " + draft.Observation.For(service).Models.Single(model => model.Id == appTuple!.Model).Label
            : "Starting model · unavailable: " + (appState == ProviderSelectionAvailability.NoSavedChoice
                || appTuple is null && service is ProviderService.Claude or ProviderService.Copilot
                ? "no model was saved for this provider" : ModelSelectionText.Reason(service, appState));
        var current = draft.Availability == ProviderSelectionAvailability.Available && draft.Saved.Desired.Binding is null
            && draft.EffectiveService == service;
        return new(service, null, label, null, string.Empty, current, available);
    }

    private static string ShortService(ProviderService service) => service == ProviderService.Local ? "On-device" : SettingsText.Service(service);
}
