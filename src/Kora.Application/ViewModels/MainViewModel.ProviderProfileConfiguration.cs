using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    // A Settings page change that policy refused, such as during a call that limits setting changes, wrote nothing.
    private const string SettingNotSavedTitle = "AI service setting not saved.";
    private string SettingNotSavedDetail =>
        $"{AssistantName} couldn't save this change right now, for example because a call limits setting changes. Your previous choice is unchanged.";
    private static readonly JsonSerializerOptions ProviderProfileJsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter<ProviderService>(), new JsonStringEnumConverter<LocalProviderInstallation>(),
            new JsonStringEnumConverter<Kora.Core.Dependencies.ModelProviderIdentity>(), new JsonStringEnumConverter<ProviderProfileField>() },
    };
    private readonly ProviderProfileConfigurationService? providerProfileConfiguration;
    private ProviderProfileChoice? selectedProviderServiceChoice;
    private bool publishingProviderChoices;
    private ProviderCatalogueModel? selectedProviderProfileModel;
    private ProviderProfileOption? selectedProviderReasoning;
    private ProviderProfileOption? selectedProviderContext;
    private bool providerProfileControlActive;
    private ProviderProfileChoice? providerFieldPreview;
    private long providerFieldPreviewCallRevision;
    private long providerServiceDraftRevision;
    private long providerFieldPreviewSelectionRevision;
    private long providerProfileSynchronizations;
    private ProviderProfileOption? selectedProviderReasoningField;
    private ProviderProfileOption? selectedProviderContextField;

    public AsyncCommand RefreshProviderProfileCommand { get; }
    public AsyncCommand ReviewProviderSuggestionCommand { get; }
    public AsyncCommand DiscardProviderSuggestionCommand { get; }
    public bool CanReviewProviderSuggestion => CanChangeProviderProfile && providerProfileConfiguration!.Suggested is not null;
    public string ProviderSuggestionStatus => providerProfileConfiguration?.Suggested is { } proposed
        ? $"Unsaved AI service suggestion: {SettingsText.Service(proposed.Service)}. "
            + (proposed.For(proposed.Service) is { } tuple ? DescribeProviderTuple(tuple) : "No model selected.")
            + " Review and separately confirm to save; a model cannot confirm it."
        : "No current AI service suggestion. Model suggestions never save preferences automatically.";
    public AsyncCommand SaveProviderServiceCommand { get; }
    public AsyncCommand ResetProviderServiceCommand { get; }
    public AsyncCommand SaveProviderProfileCommand { get; }
    public AsyncCommand ResetProviderProfileCommand { get; }
    public AsyncCommand ReviewProviderModelCommand { get; }
    public AsyncCommand ReviewProviderReasoningCommand { get; }
    public AsyncCommand ReviewProviderContextCommand { get; }
    public AsyncCommand ConfirmProviderFieldCommand { get; }
    public AsyncCommand CancelProviderFieldCommand { get; }
    public Guid? ProviderFieldConfirmationId => providerFieldPreview?.Confirmation;
    public bool CanConfirmProviderField => CanChangeProviderProfile && providerFieldPreview is not null;
    public IReadOnlyList<ProviderProfileOption> ProviderReasoningFieldChoices => SavedProviderModel?.Reasoning ?? [];
    public IReadOnlyList<ProviderProfileOption> ProviderContextFieldChoices => SavedProviderModel?.Context ?? [];
    private ProviderCatalogueModel? SavedProviderModel => SelectedProviderServiceChoice is { } choice
        ? providerProfileConfiguration?.SavedModelFor(choice) : null;
    public ProviderProfileOption? SelectedProviderReasoningField
    {
        get => selectedProviderReasoningField;
        set { if (SetProperty(ref selectedProviderReasoningField, value)) { OnPropertyChanged(nameof(CanReviewProviderReasoning)); } }
    }
    public ProviderProfileOption? SelectedProviderContextField
    {
        get => selectedProviderContextField;
        set { if (SetProperty(ref selectedProviderContextField, value)) { OnPropertyChanged(nameof(CanReviewProviderContext)); } }
    }
    public bool CanReviewProviderModel => CanChangeProviderProfile && SavedProviderModel is not null
        && SelectedProviderProfileModel is not null && ProviderProfileModels.Any(model => ReferenceEquals(model, SelectedProviderProfileModel));
    public bool CanReviewProviderReasoning => CanChangeProviderProfile && SelectedProviderReasoningField is not null
        && ProviderReasoningFieldChoices.Any(option => ReferenceEquals(option, SelectedProviderReasoningField));
    public bool CanReviewProviderContext => CanChangeProviderProfile && SelectedProviderContextField is not null
        && ProviderContextFieldChoices.Any(option => ReferenceEquals(option, SelectedProviderContextField));
    public string ProviderFieldPreviewStatus
    {
        get
        {
            if (providerFieldPreview is not { } preview)
            { return "No change awaiting confirmation. Save a complete set of model settings before changing an individual option."; }
            var before = preview.BaseTuple;
            var after = preview.Value.For(preview.Tuple?.Service ?? preview.Service);
            var accountChanged = before?.Account != after?.Account;
            return $"Review changes for {SettingsText.Service(preview.Tuple?.Service ?? preview.Service)}. Nothing is saved until you confirm. "
                + "Current: default service: " + SettingsText.Service(providerProfileConfiguration!.Get().Desired!.Service) + ". "
                + (before is not null
                    ? (accountChanged ? $"Account: {before.Account.Value}. " : string.Empty)
                        + DescribeProviderTuple(before, distinguishChoices: true) : "No saved model tuple.")
                + " Proposed: default service: " + SettingsText.Service(preview.Value.Service) + ". "
                + (after is not null
                    ? (accountChanged ? $"Account: {after.Account.Value}. " : string.Empty)
                        + DescribeProviderTuple(after, distinguishChoices: true) : "No model tuple.");
        }
    }

    private string? SerializeProviderFieldPreview() => providerFieldPreview is { } preview ? JsonSerializer.Serialize(new
    {
        scope = "App provider settings review; no write before confirmation",
        field = preview.Field,
        service = preview.Tuple?.Service ?? preview.Service,
        savedTuple = preview.BaseTuple,
        proposedTuple = preview.Tuple,
        dependentValidity = preview.Tuple is not null ? "All retained exact IDs supported in this account/catalogue"
            : "Desired service may remain unavailable; no authentication, fallback or runtime enablement",
        preferenceRevision = preview.Revision,
        catalogue = providerProfileConfiguration!.CatalogueFor(preview),
        confirmation = preview.Confirmation,
    }, ProviderProfileJsonOptions) : null;
    public IReadOnlyList<ProviderProfileChoice> ProviderServiceChoices => providerProfileConfiguration?.Choices ?? [];
    public IReadOnlyList<ProviderCatalogueModel> ProviderProfileModels
    {
        get
        {
            if (SelectedProviderServiceChoice is { } choice && providerProfileConfiguration is { } configuration)
            { return configuration.ModelsFor(choice); }
            var cached = providerProfileConfiguration?.CachedDisplay;
            return cached is not null && cached.App.Service != ProviderService.Unset ? cached.Models(cached.App.Service) : [];
        }
    }
    public IReadOnlyList<ProviderProfileOption> ProviderReasoningChoices => SelectedProviderProfileModel?.Reasoning ?? [];
    public IReadOnlyList<ProviderProfileOption> ProviderContextChoices => SelectedProviderProfileModel?.Context ?? [];
    public ProviderProfileChoice? SelectedProviderServiceChoice
    {
        get => selectedProviderServiceChoice;
        set
        {
            if (publishingProviderChoices) { return; }
            var previousService = selectedProviderServiceChoice?.Service;
            if (!SetProperty(ref selectedProviderServiceChoice, value)) { return; }
            if (previousService != value?.Service)
            {
                ProviderModelSearch = string.Empty;
                providerModelSelectionError = null;
            }
            providerModelDraftSnapshot = null;
            providerServiceDraftRevision = checked(providerServiceDraftRevision + 1);
            ShowSavedProviderModel();
            SelectedProviderReasoningField = null;
            SelectedProviderContextField = null;
            OnPropertyChanged(nameof(ProviderReasoningFieldChoices));
            OnPropertyChanged(nameof(ProviderContextFieldChoices));
            NotifyProviderFieldControls();
            OnPropertyChanged(nameof(ProviderProfileModels));
            OnPropertyChanged(nameof(ProviderModelGroups));
            OnPropertyChanged(nameof(ProviderSelectedServiceStatus));
            OnPropertyChanged(nameof(ProviderSelectedServiceStatusFeedback));
            OnPropertyChanged(nameof(CanSaveProviderService));
            OnPropertyChanged(nameof(ProviderProfileDraftStatus));
        }
    }
    public ProviderCatalogueModel? SelectedProviderProfileModel
    {
        get
        {
            if (selectedProviderProfileModel is not null) { return selectedProviderProfileModel; }
            if (SelectedProviderServiceChoice is not null) { return null; }
            var cached = providerProfileConfiguration?.CachedDisplay;
            return cached is not null && cached.App.Service != ProviderService.Unset ? cached.DefaultModel(cached.App.Service) : null;
        }
        set
        {
            if (!SetProperty(ref selectedProviderProfileModel, value)) { return; }
            SelectedProviderReasoning = null;
            SelectedProviderContext = null;
            OnPropertyChanged(nameof(ProviderReasoningChoices));
            OnPropertyChanged(nameof(ProviderContextChoices));
            OnPropertyChanged(nameof(ProviderModelGroups));
            OnPropertyChanged(nameof(CanSaveProviderProfile));
            OnPropertyChanged(nameof(ProviderProfileDraftStatus));
            OnPropertyChanged(nameof(CanReviewProviderModel));
        }
    }
    public ProviderProfileOption? SelectedProviderReasoning
    {
        get => selectedProviderReasoning;
        set
        {
            if (SetProperty(ref selectedProviderReasoning, value))
            { OnPropertyChanged(nameof(CanSaveProviderProfile)); OnPropertyChanged(nameof(ProviderProfileDraftStatus)); }
        }
    }
    public ProviderProfileOption? SelectedProviderContext
    {
        get => selectedProviderContext;
        set
        {
            if (SetProperty(ref selectedProviderContext, value))
            {
                OnPropertyChanged(nameof(CanSaveProviderProfile));
                OnPropertyChanged(nameof(ProviderProfileDraftStatus));
                OnPropertyChanged(nameof(ProviderContextLimitText));
            }
        }
    }
    public bool CanChangeProviderProfile => providerProfileConfiguration is not null && !disposed && IsCallMutationHostEligible
        && !providerProfileControlActive && !IsResponseInteractionPending;
    public bool CanSaveProviderService => CanChangeProviderProfile && SelectedProviderServiceChoice is not null
        && ProviderServiceChoices.Any(choice => ReferenceEquals(choice, SelectedProviderServiceChoice));
    public bool CanSaveProviderProfile => CanChangeProviderProfile && SelectedProviderProfileModel is not null
        && SelectedProviderReasoning is not null && SelectedProviderContext is not null
        && (providerModelDraftSnapshot is not null
            ? SelectedProviderServiceChoice is { } service && CanPickProvider(service.Service)
            : ProviderProfileModels.Any(model => ReferenceEquals(model, SelectedProviderProfileModel)));
    /// <summary>
    /// Which option the chosen model still needs, or empty when there is nothing to choose. Choosing a model fills in
    /// the service's defaults and saves straight away, so this applies only when a service offers several options and
    /// no default for one of them.
    /// </summary>
    public string ProviderProfileDraftStatus
    {
        get
        {
            if (providerModelSelectionError is not null) { return providerModelSelectionError; }
            if (SelectedProviderProfileModel is not { } model) { return string.Empty; }
            var missing = (SelectedProviderReasoning, SelectedProviderContext) switch
            {
                (null, null) => "a thinking level and conversation size",
                (null, _) => "a thinking level",
                (_, null) => "a conversation size",
                _ => null,
            };
            if (missing is null) { return string.Empty; }
            var label = providerModelDraftSnapshot is not null && SelectedProviderServiceChoice is { } service
                ? $"{SettingsText.Service(service.Service)} · {model.Label}" : model.Label;
            return $"Choose {missing} to use {label} for new chats.";
        }
    }

    // Shows the selected service's saved model and its options, so the page always reflects what is saved.
    private void ShowSavedProviderModel()
    {
        var choice = SelectedProviderServiceChoice;
        var model = choice is null ? null : providerProfileConfiguration?.SavedModelFor(choice);
        SelectedProviderProfileModel = model;
        if (model is null) { return; }
        // SavedModelFor resolves only a saved tuple whose exact options the model still offers.
        var saved = providerProfileConfiguration!.Get().Desired!.For(choice!.Service)!;
        SelectedProviderReasoning = model.Reasoning.Single(option => option.Id == saved.Reasoning);
        SelectedProviderContext = model.Context.Single(option => option.Id == saved.Context);
    }

    /// <summary>The chosen conversation size's input limit, or empty when the service doesn't publish one.</summary>
    public string ProviderContextLimitText => SelectedProviderContext?.InputTokenLimit is { } limit
        ? "Maximum input size: " + limit.ToString("N0", System.Globalization.CultureInfo.CurrentCulture) + " tokens."
        : string.Empty;
    public string ProviderProfileConfigurationStatus
    {
        get
        {
            if (providerProfileConfiguration is null) { return "AI service settings are unavailable."; }
            var configuration = providerProfileConfiguration.Get();
            return SettingsText.Describe(configuration,
                ProviderDisplayCatalogue(configuration.Desired?.Service ?? ProviderService.Unset));
        }
    }

    private string DescribeProviderTuple(ProviderProfileTuple tuple, bool distinguishChoices = false) =>
        SettingsText.Describe(tuple, ProviderDisplayCatalogue(tuple.Service), distinguishChoices);

    private ProviderCapabilityCatalogue? ProviderDisplayCatalogue(ProviderService service)
    {
        var configuration = providerProfileConfiguration!;
        var choice = configuration.Choices.FirstOrDefault(candidate => candidate.Service == service);
        return choice is null ? null : configuration.CatalogueFor(choice);
    }
    public string ProviderSelectedServiceStatus
    {
        get
        {
            if (providerProfileConfiguration is { Choices.Count: 0 } configuration && configuration.Get().Revision == 0)
            {
                if (configuration.CatalogueRefresh is { } cache)
                {
                    return cache.Get().Services.Any(item => item.Phase is ProviderCatalogueRefreshPhase.Refreshing or ProviderCatalogueRefreshPhase.NotLoaded)
                        ? "The model list is loading in the background. Your saved choices are unchanged."
                        : "Models are checked automatically every 15 minutes while private access and model settings allow it. Your saved choices are unchanged.";
                }
                return "AI services haven't been loaded in this window. Open Models or a session's model picker to load them. To check again, "
                    + SettingsText.RefreshFromActionsMenu + ". Loading won't change your saved choices.";
            }
            if (SelectedProviderServiceChoice is not { } choice || choice.Service == ProviderService.Unset)
            { return "Choose a model for new chats or choose one in each chat. Built-in commands still work without a model."; }
            var current = providerProfileConfiguration?.CatalogueFor(choice);
            var name = SettingsText.Service(choice.Service);
            if (providerProfileConfiguration?.CatalogueRefresh?.Get().For(choice.Service).Failure is { } refreshFailure)
            { return refreshFailure; }
            if (current is null)
            { return $"{AssistantName} hasn't checked {name} in this window yet, or the last check didn't finish. To check it now, {SettingsText.RefreshFromActionsMenu}."; }
            if (choice.Service == ProviderService.Local)
            {
                var installation = providerProfileConfiguration!.Get().Installation;
                if (installation == LocalProviderInstallation.Unknown) { return ChatModelPicker.OllamaUnknown; }
                if (installation == LocalProviderInstallation.Missing)
                {
                    return $"{AssistantName} couldn't confirm that Ollama is installed on this PC. Install Ollama, then " + SettingsText.RefreshFromActionsMenu
                        + $". {AssistantName} won't switch to another service automatically.";
                }
                if (!current.IsCurrent(providerProfileConfiguration.Time.GetUtcNow())) { return ChatModelPicker.OllamaNotVerified; }
            }
            if (current.Status == ProviderCatalogueStatus.AuthenticationRequired)
            { return $"Sign in to {name} under Models > {name} to see its models. Enter credentials only in the sign-in window; do not speak them."; }
            var models = ProviderProfileModels.Count switch
            {
                0 when choice.Service == ProviderService.Local => ChatModelPicker.OllamaEmpty,
                0 => $"{name} has no models available right now. Check that you're signed in and your plan includes models, then "
                    + SettingsText.RefreshFromActionsMenu + ". Your saved choice is kept; no other service is selected automatically.",
                1 => "1 model available.",
                var count => $"{count} models available.",
            };
            return models + ModelSelectionText.SavedChoice(choice.Service, providerProfileConfiguration!.ExplainSaved(choice),
                providerProfileConfiguration.SavedChoiceChanged(choice));
        }
    }

    private static ResponseAction OpenReadinessSettings =>
        new(ResponseActionKind.OpenSettings, "Open readiness settings", "settings.readiness");

    public SettingsFeedbackActions OllamaReadinessFeedback => new([OpenReadinessSettings],
        () => !disposed && CanRevealPrivatePresentation && IsHostInputEligible);

    public SettingsFeedbackActions? ProviderSelectedServiceStatusFeedback
    {
        get
        {
            if (providerProfileConfiguration is not { } configuration
                || SelectedProviderServiceChoice is not { } choice || choice.Service == ProviderService.Unset
                || configuration.CatalogueFor(choice) is not { } catalogue
                || catalogue.Status == ProviderCatalogueStatus.AuthenticationRequired || ProviderProfileModels.Count != 0)
            { return null; }
            var revision = providerServiceDraftRevision;
            var source = CaptureSettingsFeedbackSource();
            var generation = configuration.CatalogueRefresh?.Get().Generation;
            bool StillEmpty()
            {
                // Switching pages retires the model editor's write admission. The link only needs the
                // original, still-empty observation; native navigation guards the visible source.
                if (disposed || !source() || revision != providerServiceDraftRevision || !ReferenceEquals(choice, SelectedProviderServiceChoice)
                    || !configuration.Choices.Contains(choice) || configuration.Display is not { } display
                    || display.Models(choice.Service).Count != 0)
                { return false; }
                var current = display.Observation.For(choice.Service);
                // The cache projects a new unavailable placeholder on each read, even within one generation.
                return ReferenceEquals(catalogue, current) || generation is not null
                    && catalogue.Status == ProviderCatalogueStatus.Unavailable && current.Status == ProviderCatalogueStatus.Unavailable
                    && configuration.CatalogueRefresh?.Get().Generation == generation;
            }
            return new([OpenReadinessSettings], StillEmpty);
        }
    }

    private void OnProviderProfileConfigurationChanged(object? sender, EventArgs args)
    {
        // A synchronization that starts after this change already shows it. Repeating it later would undo the page's
        // newer selection, such as the service a Settings refresh just checked.
        var observed = Interlocked.Read(ref providerProfileSynchronizations);
        uiDispatcher.Post(() =>
        {
            if (Interlocked.Read(ref providerProfileSynchronizations) == observed) { SynchronizeProviderProfileConfiguration(); }
        });
    }
    private void OnProviderSuggestionChanged(object? sender, EventArgs args) => uiDispatcher.Post(() =>
    {
        if (disposed) { return; }
        OnPropertyChanged(nameof(CanReviewProviderSuggestion));
        OnPropertyChanged(nameof(ProviderSuggestionStatus));
    });
    private void SynchronizeProviderProfileConfiguration()
    {
        if (disposed) { return; }
        Interlocked.Increment(ref providerProfileSynchronizations);
        var pendingService = providerModelDraftSnapshot is not null ? SelectedProviderServiceChoice?.Service : null;
        var configuration = providerProfileConfiguration!.Get();
        if (providerModelDraftSnapshot is not null && !ProviderProfileConfigurationService.Same(providerModelDraftSnapshot.App, configuration.Desired))
        { providerModelDraftSnapshot = null; }
        // Replacing the list can clear the bound selector before it receives the reissued choice.
        publishingProviderChoices = true;
        try { OnPropertyChanged(nameof(ProviderServiceChoices)); }
        finally { publishingProviderChoices = false; }
        if (providerModelDraftSnapshot is null)
        { SelectedProviderServiceChoice = ProviderServiceChoices.FirstOrDefault(choice => choice.Service == configuration.Desired?.Service); }
        else
        {
            selectedProviderServiceChoice = ProviderServiceChoices.FirstOrDefault(choice => choice.Service == pendingService);
            OnPropertyChanged(nameof(SelectedProviderServiceChoice));
        }
        if (providerModelDraftSnapshot is null) { ShowSavedProviderModel(); }
        OnPropertyChanged(nameof(ProviderProfileModels));
        OnPropertyChanged(nameof(ProviderModelGroups));
        OnPropertyChanged(nameof(ProviderProfileConfigurationStatus));
        OnPropertyChanged(nameof(ProviderSelectedServiceStatusFeedback));
        OnPropertyChanged(nameof(ProviderSelectedServiceStatus));
        OnPropertyChanged(nameof(CanChangeProviderProfile));
        OnPropertyChanged(nameof(CanSaveProviderService));
        OnPropertyChanged(nameof(CanSaveProviderProfile));
        OnPropertyChanged(nameof(ProviderDefaultPolicyStatus));
        NotifyProviderFieldControls();
    }

    private void NotifyProviderFieldControls()
    {
        OnPropertyChanged(nameof(CanReviewProviderModel));
        OnPropertyChanged(nameof(CanReviewProviderReasoning));
        OnPropertyChanged(nameof(CanReviewProviderContext));
        OnPropertyChanged(nameof(CanConfirmProviderField));
        OnPropertyChanged(nameof(ProviderFieldConfirmationId));
        OnPropertyChanged(nameof(ProviderFieldPreviewStatus));
        OnPropertyChanged(nameof(CanReviewProviderSuggestion));
        OnPropertyChanged(nameof(ProviderSuggestionStatus));
    }

    private Task ReviewNativeProviderField(ProviderProfileField field)
    {
        var id = field switch
        {
            ProviderProfileField.Model when CanReviewProviderModel => SelectedProviderProfileModel!.Id,
            ProviderProfileField.Reasoning when CanReviewProviderReasoning => SelectedProviderReasoningField!.Id,
            ProviderProfileField.Context when CanReviewProviderContext => SelectedProviderContextField!.Id,
            _ => throw new InvalidOperationException("Choose an exact advertised field for a current saved complete tuple; use the complete profile draft/save to recover."),
        };
        var choice = providerProfileConfiguration!.CreateFieldChoice(field, id, SelectedProviderServiceChoice);
        return ExecuteProviderProfileCommandAsync(new(AppearanceCommandOperation.Set, Field: field, FieldValue: id),
            SecurityAuditInitiator.LocalUser, choice);
    }

    private Task RunNativeProviderProfileAsync(ProviderProfileCommand command) =>
        ExecuteProviderProfileCommandAsync(command.Refresh ? command with { Service = SelectedProviderServiceChoice?.Service } : command,
            SecurityAuditInitiator.LocalUser,
            command.Operation == AppearanceCommandOperation.Reset && command.TupleOnly && SelectedProviderServiceChoice is { } selected
                ? providerProfileConfiguration!.CreateResetChoice(tupleOnly: true, selected)
            : command.Operation != AppearanceCommandOperation.Set ? null : command.Service is not null
                ? SelectedProviderServiceChoice ?? throw new InvalidOperationException("Inspect and explicitly choose a desired app service.")
                : providerModelDraftSnapshot is { } snapshot
                    ? providerProfileConfiguration!.CreateDefaultChoice(snapshot,
                        SelectedProviderServiceChoice?.Service ?? throw new InvalidOperationException("Choose a model's service."),
                        SelectedProviderProfileModel ?? throw new InvalidOperationException("Choose a current exact model."),
                        SelectedProviderReasoning ?? throw new InvalidOperationException("Choose a current exact reasoning option."),
                        SelectedProviderContext ?? throw new InvalidOperationException("Choose a current exact context option."))
                    : providerProfileConfiguration!.CreateTupleChoice(
                    SelectedProviderProfileModel ?? throw new InvalidOperationException("Choose a current exact model."),
                    SelectedProviderReasoning ?? throw new InvalidOperationException("Choose a current exact reasoning option."),
                    SelectedProviderContext ?? throw new InvalidOperationException("Choose a current exact context option."),
                    SelectedProviderServiceChoice), settingsPage: true);

    public Task PrepareProviderProfileAsync(Func<bool> presentationCurrent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentationCurrent);
        return ExecuteProviderProfileCommandAsync(new(AppearanceCommandOperation.Get, SelectedProviderServiceChoice?.Service),
            SecurityAuditInitiator.LocalUser, settingsPage: true, cancellationToken: cancellationToken,
            presentationCurrent: presentationCurrent);
    }

    public string ProviderDefaultPolicyStatus => providerProfileConfiguration?.Get().Desired?.Service is
        ProviderService.Copilot or ProviderService.Claude
        && providerModeConfiguration?.Get().Desired == Kora.Core.Dependencies.ModelProviderMode.LocalOnly
        ? "Choosing an online provider doesn't change the On-device only mode for new sessions. To use this provider, change AI service mode for new sessions. Existing chats keep their own processing permissions."
        : string.Empty;

    /// <summary>Runs the approved device-local definition upgrade from a currently visible private native chat.</summary>
    public async Task<bool> UpgradeLegacyChatThinkingAsync(Func<bool> presentationCurrent, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(presentationCurrent);
        if (providerProfileConfiguration is null || !CanChangeProviderProfile || !LocalModelsEnabled) { return false; }
        var current = CaptureAudioControlEligibility(RequestOrigin.LocalUi);
        var call = CallPolicyRevision;
        bool Eligible() => !disposed && current() && presentationCurrent() && LocalModelsEnabled;
        try
        {
            var changed = await providerProfileConfiguration.UpgradeLegacyThinkingAsync(call, communicationPolicy, Eligible, token);
            if (changed) { SynchronizeProviderProfileConfiguration(); }
            return changed;
        }
        finally { NotifyProviderFieldControls(); }
    }

    /// <summary>
    /// Runs one provider settings command. Settings page actions show their result in the page's own status text, so
    /// only a review or a change that wasn't saved is presented; typed and spoken commands keep their exact readback.
    /// </summary>
    internal async Task ExecuteProviderProfileCommandAsync(ProviderProfileCommand command, SecurityAuditInitiator initiator,
        ProviderProfileChoice? nativeChoice = null, bool settingsPage = false, Func<bool>? presentationCurrent = null,
        bool preserveSelection = false, CancellationToken cancellationToken = default)
    {
        if (!CanChangeProviderProfile)
        {
            if (!disposed) { Transcript = "To change the default AI service, finish the pending interaction and make the request in the unlocked window that owns Settings."; }
            return;
        }
        if (command.Operation == AppearanceCommandOperation.Clarify)
        { ShowFailure("App provider scope or exact choice required.", command.Error!); return; }
        var service = providerProfileConfiguration!;
        var origin = OriginalOrigin(initiator);
        if (initiator == SecurityAuditInitiator.VoiceCommand && HostActivity.Current is null) { origin = RequestOrigin.ActivatedVoice; }
        var remainsEligible = CaptureAudioControlEligibility(origin);
        var picked = providerModelDraftSnapshot is not null ? nativeChoice?.Tuple : null;
        bool Eligible() => !disposed && remainsEligible() && presentationCurrent?.Invoke() != false
            && (picked is null || CanPickProvider(picked.Service));
        var callRevision = CallPolicyRevision;
        providerProfileControlActive = true;
        var previousSelection = preserveSelection ? SelectedProviderServiceChoice?.Service : null;
        ProviderService? refreshedService = null;
        string? failureReason = null;
        OnPropertyChanged(nameof(CanChangeProviderProfile));
        NotifyProviderFieldControls();
        try
        {
            if (command.Confirmation is null)
            {
                providerFieldPreview = null;
                if (nativeChoice is null)
                {
                    if (command.Refresh && command.Service is null && service.Get().Desired is null)
                    { await service.RefreshAsync(origin, Eligible, cancellationToken); }
                    refreshedService = command.Refresh
                        ? command.Service ?? service.Get().Desired!.Service
                        : (ProviderService?)null;
                    if (refreshedService == ProviderService.Codex)
                    {
                        ShowInformation("Saved service unavailable.", "Choose a supported model in Settings > Models. Your saved choice is unchanged.");
                        return;
                    }
                    var beforeCheck = service.CatalogueRefresh?.Get().Generation;
                    try { await service.RefreshAsync(origin, Eligible, cancellationToken, refreshedService); }
                    catch (Exception exception) when (settingsPage && preserveSelection && refreshedService is { } target
                        && exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException
                            or TimeoutException or HttpRequestException
                        && service.CatalogueRefresh?.Get() is { } after && after.Generation > beforeCheck
                        && after.For(target).Phase == ProviderCatalogueRefreshPhase.Failed && Eligible())
                    {
                        // A failed named check is shown inline. Reissue choices only through a fresh admitted
                        // read of the preferences and cache, never by clearing a hold or repeating provider I/O.
                        ApplicationLog.Error(logger, exception, "Refreshing the selected model list");
                        await service.RefreshAsync(origin, Eligible, cancellationToken);
                        return;
                    }
                }
            }
            var saved = false;
            var reviewed = false;
            if (command.ReviewSuggestion)
            {
                var preview = service.CreateSuggestionChoice();
                SynchronizeProviderProfileConfiguration();
                providerFieldPreview = preview;
                providerFieldPreviewCallRevision = callRevision;
                providerFieldPreviewSelectionRevision = providerServiceDraftRevision;
                reviewed = true;
            }
            else if (command.DiscardSuggestion) { service.DiscardSuggestion(); }
            else if (command.Confirmation is { } confirmation)
            {
                var preview = providerFieldPreview;
                if (preview is null || preview.Confirmation != confirmation || providerFieldPreviewSelectionRevision != providerServiceDraftRevision)
                { throw new InvalidOperationException("App field confirmation is missing, foreign or the selected service changed. Review the exact complete tuple again."); }
                providerFieldPreview = null;
                if (!command.Cancel)
                { saved = await service.SelectAsync(preview, providerFieldPreviewCallRevision, origin, initiator, communicationPolicy, Eligible, cancellationToken); }
            }
            else if (command.Field is { } field && command.Operation == AppearanceCommandOperation.Set)
            {
                var choice = nativeChoice ?? service.CreateFieldChoice(field,
                    command.FieldValue ?? throw new InvalidOperationException("An exact field ID is required."));
                if (nativeChoice is null && (!string.Equals(choice.Tuple!.Account.Value, command.Account, StringComparison.Ordinal)
                    || choice.Tuple.CatalogueRevision.Value != command.CatalogueRevision))
                { throw new InvalidOperationException("Account/catalogue preview changed; inspect and explicitly choose again."); }
                if (nativeChoice is null) { SynchronizeProviderProfileConfiguration(); }
                providerFieldPreview = choice;
                providerFieldPreviewCallRevision = callRevision;
                providerFieldPreviewSelectionRevision = providerServiceDraftRevision;
                reviewed = true;
            }
            else if (command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset)
            {
                var choice = nativeChoice;
                if (choice is null && command.Operation == AppearanceCommandOperation.Reset) { choice = service.CreateResetChoice(command.TupleOnly); }
                if (choice is null && command.Service is { } provider) { choice = service.Choices.Single(item => item.Service == provider); }
                if (choice is null)
                {
                    var model = service.Models.SingleOrDefault(item => string.Equals(item.Id.Value, command.Model, StringComparison.Ordinal))
                        ?? throw new InvalidOperationException("No current advertised model matches that exact ID; no substitute was selected.");
                    var selection = service.CreateTupleChoice(model,
                        model.Reasoning.SingleOrDefault(item => string.Equals(item.Id.Value, command.Reasoning, StringComparison.Ordinal))
                            ?? throw new InvalidOperationException("Choose an exact current reasoning ID."),
                        model.Context.SingleOrDefault(item => string.Equals(item.Id.Value, command.Context, StringComparison.Ordinal))
                            ?? throw new InvalidOperationException("Choose an exact current context ID."));
                    if (!string.Equals(selection.Tuple!.Account.Value, command.Account, StringComparison.Ordinal) || selection.Tuple.CatalogueRevision.Value != command.CatalogueRevision)
                    { throw new InvalidOperationException("Account/catalogue preview changed; inspect and explicitly choose again."); }
                    choice = selection;
                }
                saved = await service.SelectAsync(choice, callRevision, origin, initiator, communicationPolicy, Eligible, cancellationToken);
            }
            // A save retires the issued choices; reading the cached observation again keeps the page's lists filled.
            if (settingsPage && saved) { await service.RefreshAsync(origin, Eligible, cancellationToken); }
            if (saved) { providerModelDraftSnapshot = null; providerModelSelectionError = null; }
            // A refusal also ends this request's admission, so it is reported before that check turns it into a generic failure.
            if (settingsPage && !reviewed && !saved && command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset)
            {
                ReportSettingNotSaved();
                return;
            }
            if (!Eligible()) { throw new InvalidOperationException("App provider presentation admission changed."); }
            if (!reviewed) { SynchronizeProviderProfileConfiguration(); }
            // The preceding refresh always resolves a desired service.
            ProviderService? signInTarget = command.SignIn ? service.Get().Desired!.Service : null;
            var response = JsonSerializer.Serialize(new
            {
                scope = "App default only; exact session overrides use separate review; one-turn changes are unavailable",
                outcome = command.SignIn ? SignInOutcome(signInTarget)
                    : reviewed ? "Review exact field and whole resulting tuple; confirm or cancel using the host-issued ID; no write yet"
                    : command.Cancel || command.DiscardSuggestion ? "Cancelled; no write"
                    : saved ? "Desired configuration saved only; nothing authenticated, sent or executed"
                    : command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset ? "Denied; no confirmed write"
                    : "Observed; no execution authority",
                fieldReview = reviewed ? SerializeProviderFieldPreview() : null,
                state = service.Get(),
                refreshedService,
                models = (refreshedService ?? command.Service) is { } observedService
                    && service.Choices.SingleOrDefault(choice => choice.Service == observedService) is { } observedChoice
                    ? service.ModelsFor(observedChoice) : service.Models,
                syntax = ProviderProfileCommand.Syntax,
            }, ProviderProfileJsonOptions);
            if (Encoding.UTF8.GetByteCount(response) > 65536)
            {
                failureReason = "The complete model list exceeds the 64 KiB display limit, so no partial list was shown. "
                    + "List models for one AI service instead.";
                throw new InvalidDataException(failureReason);
            }
            // A Settings page result shows in the page's status text; reviews and typed or spoken commands present it here.
            if (!settingsPage || reviewed)
            {
                if (IsSpeaking)
                {
                    Transcript = response;
                    PreserveSpokenResponseFailure("App provider result remains visual; nothing authenticated or executed.");
                }
                else
                {
                    PresentResponse(AssistantState.Information, "App provider configuration only.", response, refreshOutput: false);
                    forceVisualResponse = true;
                    NotifyOutputPolicyChanged();
                    if (CanShowPrivatePresentation) { WindowActionRequested?.Invoke(this, WindowAction.Show); }
                }
            }
            // Opening is presentation only: every credential step stays in the native window's own controls.
            if (signInTarget is ProviderService.Claude) { ConfigureClaudeAccount(); }
            else if (signInTarget is ProviderService.Copilot) { ConfigureCopilotAccount(); }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException
            or OperationCanceledException or TimeoutException or ArgumentOutOfRangeException or HttpRequestException)
        {
            providerFieldPreview = null;
            if (!command.Refresh || service.CatalogueRefresh?.Get().Observation.Catalogues.Any(item => item.IsCurrent(service.Time.GetUtcNow())) != true)
            { service.HoldUnavailable(); }
            ApplicationLog.Error(logger, exception, "Inspecting or saving app provider profiles");
            if (!disposed && presentationCurrent?.Invoke() != false)
            {
                var recovery = failureReason ?? "The requested model or options could not be confirmed. "
                    + "Review the complete model, thinking level and conversation size in AI service settings, "
                    + "and check the saved choices and audit records before confirming a new change.";
                if (IsSpeaking || IsResponseInteractionPending)
                {
                    ReportTranscriptFeedback("App provider configuration not confirmed. " + recovery,
                        actions: [new(ResponseActionKind.OpenSettings, "Open AI service settings", "settings.providers")]);
                    PreserveSpokenResponseFailure("App provider configuration not confirmed; inspect saved state and receipts.");
                }
                else
                {
                    ShowFailure("App provider configuration not confirmed.", recovery,
                        actions: [new(ResponseActionKind.OpenSettings, "Open AI service settings", "settings.providers")]);
                }
            }
        }
        finally
        {
            providerProfileControlActive = false;
            if (providerFieldPreview is null) { SynchronizeProviderProfileConfiguration(); }
            var selection = preserveSelection ? previousSelection : settingsPage ? refreshedService : null;
            if (selection is { } selected)
            { SelectedProviderServiceChoice = ProviderServiceChoices.SingleOrDefault(choice => choice.Service == selected); }
            OnPropertyChanged(nameof(CanChangeProviderProfile));
            NotifyProviderFieldControls();
        }
    }
    // The call policy refuses only after the request lost its call evidence, which has already stopped any speech.
    private void ReportSettingNotSaved() => ShowFailure(SettingNotSavedTitle, SettingNotSavedDetail);

    private static string SignInOutcome(ProviderService? target) => target switch
    {
        ProviderService.Claude => "Opened Claude sign-in; enter the API key in that window. Nothing was sent or saved",
        ProviderService.Copilot => "Opened GitHub Copilot settings. Choose Sign in with GitHub to continue. Nothing was sent or saved",
        _ => "Unavailable: choose Claude or GitHub Copilot as the default service to sign in; no account credentials accessed",
    };
}
