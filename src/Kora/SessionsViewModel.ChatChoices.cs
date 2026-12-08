using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora;

// Chat composer choices: the session permission level and a native model pick apply immediately (D11).
internal sealed partial class SessionsViewModel
{
    private string chatModelLabel = "Model";
    private string chatModelDescription = "Model for this session";
    private long chatModelEpoch = -1;
    private string chatModelSearch = string.Empty;
    private string? chatModelStatus;
    private ProviderService chatDetailService;
    private ProviderCatalogueModel? chatDetailModel;
    private ProviderProfileOption? chatDetailReasoning;
    private ProviderProfileOption? chatDetailContext;
    private PinnedModelService? pins;
    private readonly ModelPickerSections chatModelSections = new();

    public string ModelChipLabel => chatModelEpoch == selectionEpoch ? chatModelLabel : "Model";
    public string ModelChipDescription => (chatModelEpoch == selectionEpoch ? chatModelDescription : "Model for this session")
        + (SuggestionWaiting ? " " + ModelSelectionText.SuggestionWaiting : string.Empty);
    private bool suggestionsObserved;

    // A model-tool suggestion is inert; this only tells the user that a review is available.
    private bool SuggestionWaiting => !closed && providers is { } owner && selected is { } chat && owner.HasSuggestion(chat.Authority.SessionId);
    public IReadOnlyList<ChatModelGroup> ChatModelGroups => providerDraft is { } draft && providerEpoch == selectionEpoch
        && draft.Saved.Session == selected?.Authority ? ChatModelPicker.Build(draft, chatModelSearch, pins?.Current, chatModelSections) : [];
    public string? ChatPinsStatus => pins is { Current: null } ? PinnedModelService.UnreadableText : null;
    public bool CanResetChatPins => pins is { Current: null };

    /// <summary>Shares the device-local pinned list with Settings; pins only order rows.</summary>
    public void BindPinnedModels(PinnedModelService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (closed) { return; }
        if (pins is not null) { pins.Changed -= OnPinsChanged; }
        pins = service;
        service.Changed += OnPinsChanged;
        NotifyChatPins();
    }

    public void ToggleChatModelPin(ChatModelRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (pins is not { } service || row.PinTarget is not { } id) { return; }
        var outcome = service.Toggle(row.Service, id);
        chatModelStatus = outcome is PinnedModelChange.Pinned or PinnedModelChange.Unpinned ? null
            : ModelSelectionText.PinOutcome(outcome, row.Label, row.Service);
        OnPropertyChanged(nameof(ChatModelStatus));
        NotifyChatPins();
    }

    public void ResetChatPins()
    {
        if (pins is not { } service) { return; }
        chatModelStatus = service.Reset() ? null : "Pinned models couldn't be reset. Nothing was changed.";
        OnPropertyChanged(nameof(ChatModelStatus));
        NotifyChatPins();
    }

    private void ReleasePins()
    {
        if (pins is not null) { pins.Changed -= OnPinsChanged; }
        pins = null;
    }

    private void ReleaseSuggestions()
    {
        if (suggestionsObserved) { providers!.SuggestionChanged -= OnSuggestionChanged; }
        suggestionsObserved = false;
    }

    private void ObserveSuggestions()
    {
        if (suggestionsObserved || providers is null) { return; }
        providers.SuggestionChanged += OnSuggestionChanged;
        suggestionsObserved = true;
    }

    private void OnSuggestionChanged(object? sender, EventArgs args)
    {
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) { NotifySuggestion(); }
        else { Avalonia.Threading.Dispatcher.UIThread.Post(NotifySuggestion); }
    }

    private void NotifySuggestion()
    {
        if (closed) { return; }
        OnPropertyChanged(nameof(ModelChipDescription));
        OnPropertyChanged(nameof(ChatModelStatus));
    }

    private void OnPinsChanged(object? sender, EventArgs args)
    {
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) { NotifyChatPins(); }
        else { Avalonia.Threading.Dispatcher.UIThread.Post(NotifyChatPins); }
    }

    private void NotifyChatPins()
    {
        if (closed) { return; }
        OnPropertyChanged(nameof(ChatModelGroups));
        OnPropertyChanged(nameof(ChatPinsStatus));
        OnPropertyChanged(nameof(CanResetChatPins));
    }
    public string ChatModelSearch
    {
        get => chatModelSearch;
        set { chatModelSearch = value ?? string.Empty; OnPropertyChanged(); OnPropertyChanged(nameof(ChatModelGroups)); }
    }
    public string? ChatModelStatus => chatModelStatus ?? (SuggestionWaiting ? ModelSelectionText.SuggestionWaiting : null);
    public bool IsChatModelDetailOpen => chatDetailModel is not null;
    public string ChatModelDetailTitle => chatDetailModel is { } model ? SettingsText.Service(chatDetailService) + " · " + model.Label : string.Empty;
    public IReadOnlyList<ProviderProfileOption> ChatDetailReasonings => chatDetailModel?.Reasoning ?? [];
    public IReadOnlyList<ProviderProfileOption> ChatDetailContexts => chatDetailModel?.Context ?? [];
    public ProviderProfileOption? ChatDetailReasoning
    {
        get => chatDetailReasoning;
        set { chatDetailReasoning = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanApplyChatDetail)); }
    }
    public ProviderProfileOption? ChatDetailContext
    {
        get => chatDetailContext;
        set { chatDetailContext = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanApplyChatDetail)); }
    }
    public bool CanApplyChatDetail => CanReviewProviders && chatDetailModel is not null && chatDetailReasoning is not null && chatDetailContext is not null;

    public Task LoadChatModelAsync() => LoadChatModelAsync(ListReloadTrigger.Native);

    private async Task LoadChatModelAsync(ListReloadTrigger trigger)
    {
        if (!CanInspectProviders) { return; }
        await OpenChatModelsAsync(trigger);
        CloseChatModels();
    }

    public Task OpenChatModelsAsync() => OpenChatModelsAsync(ListReloadTrigger.Native);

    private async Task OpenChatModelsAsync(ListReloadTrigger trigger)
    {
        if (!CanInspectProviders) { return; }
        ObserveSuggestions();
        SetProviderSurfaceOpen(true);
        await RefreshProviders(trigger);
        CaptureChatModelLabel();
        OnPropertyChanged(nameof(ChatModelGroups));
    }

    public void CloseChatModels()
    {
        SetProviderSurfaceOpen(false);
        CloseChatModelDetail();
        chatModelSearch = string.Empty;
        chatModelStatus = null;
        OnPropertyChanged(nameof(ChatModelSearch));
        OnPropertyChanged(nameof(ChatModelStatus));
        OnPropertyChanged(nameof(ChatModelGroups));
    }

    /// <summary>Plans a row pick; a model with several unretained options opens the detail view instead of guessing.</summary>
    public Task ApplyChatModelAsync(ChatModelRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        // A pinned ID the catalogue no longer offers is shown unavailable and is never picked or substituted.
        if (row.Model is null && row.PinnedId is not null) { return Task.CompletedTask; }
        return ApplyChatPickAsync(new(row.Service, row.Model?.Id));
    }

    public void OpenChatModelDetail(ChatModelRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Model is { } model) { ShowChatModelDetail(row.Service, model); }
    }

    private void ShowChatModelDetail(ProviderService service, ProviderCatalogueModel model)
    {
        if (providerDraft is not { } draft) { return; }
        var retained = draft.Effective is { } effective && effective.Service == service ? effective : null;
        chatDetailService = service;
        chatDetailModel = model;
        chatDetailReasoning = model.Reasoning.SingleOrDefault(option => option.Id == retained?.Reasoning)
            ?? (model.Reasoning.Count == 1 ? model.Reasoning[0] : null);
        chatDetailContext = model.Context.SingleOrDefault(option => option.Id == retained?.Context)
            ?? (model.Context.Count == 1 ? model.Context[0] : null);
        NotifyChatModelDetail();
    }

    public void CloseChatModelDetail()
    {
        chatDetailModel = null;
        chatDetailReasoning = null;
        chatDetailContext = null;
        NotifyChatModelDetail();
    }

    public Task ApplyChatDetailAsync() => chatDetailModel is { } model
        ? ApplyChatPickAsync(new(chatDetailService, model.Id, chatDetailReasoning?.Id, chatDetailContext?.Id))
        : Task.CompletedTask;

    public Task UseAppDefaultsForChatAsync() => ApplyChatDesiredAsync(SessionProviderOverrides.Inherit);

    private async Task ApplyChatPickAsync(SessionModelPick pick)
    {
        if (providerDraft is not { } draft || !CanReviewProviders) { return; }
        var plan = providers!.PlanPick(draft, pick);
        if (plan.Detail is { } detail)
        {
            ShowChatModelDetail(pick.Service, detail);
            chatModelStatus = "Choose an effort level and context size for " + detail.Label + ".";
            OnPropertyChanged(nameof(ChatModelStatus));
            return;
        }
        if (plan.Desired is not { } desired)
        {
            chatModelStatus = ModelSelectionText.Unavailable("That choice", pick.Service, plan.Availability);
            OnPropertyChanged(nameof(ChatModelStatus));
            return;
        }
        await ApplyChatDesiredAsync(desired);
    }

    private async Task ApplyChatDesiredAsync(SessionProviderOverrides desired)
    {
        if (providerDraft is not { } draft || !CanReviewProviders) { return; }
        var applied = false;
        await RunAsync(async () =>
        {
            var target = RequireSelected().Authority;
            var epoch = selectionEpoch;
            await providers!.ApplyNativeAsync(draft, desired,
                () => !closed && providerSurfaceOpen && access.CanControl && selectionEpoch == epoch && selected?.Authority == target,
                lifetime.Token);
            applied = true;
        });
        // The writer consumed the draft; a fresh inspection shows the committed state or the reason it was refused.
        await RefreshProviders();
        CaptureChatModelLabel();
        CloseChatModelDetail();
        chatModelStatus = applied ? null : "The model wasn't changed. " + Status;
        if (applied && chatModelEpoch == selectionEpoch)
        {
            status = string.Empty;
            OnPropertyChanged(nameof(Status));
        }
        OnPropertyChanged(nameof(ChatModelStatus));
        OnPropertyChanged(nameof(ChatModelGroups));
    }

    private const string NoChatModelMessage = "No AI model is on or available for this session, so I couldn't answer your message. "
        + "Open Settings > Models to turn one on or check its setup. Your message is still here.";

    /// <summary>Observes the existing exact-session selection without issuing a turn or substituting a model.</summary>
    private async Task<string?> ChatModelRefusalAsync(Func<bool> current)
    {
        if (SettingsFeedbackModel?.ObserveChatModelExecution() is { LocalModelsEnabled: false, HostedModelsEnabled: false })
        { return NoChatModelMessage; }
        if (providers is null) { return null; }
        var target = RequireSelected().Authority;
        var draft = await providers.Inspect(target.SessionId, RequestOrigin.LocalUi, current, lifetime.Token);
        try
        {
            if (!current() || draft.Saved.Session != target || draft.Saved.Held)
            { throw new InvalidOperationException("The original session model observation is unavailable."); }
            var execution = SettingsFeedbackModel?.ObserveChatModelExecution();
            var enabled = execution is null || (draft.EffectiveService == ProviderService.Local
                ? execution.LocalModelsEnabled : execution.HostedModelsEnabled);
            return enabled && draft.Availability == ProviderSelectionAvailability.Available ? null : NoChatModelMessage;
        }
        finally { providers.Discard(draft); }
    }

    public Task ApplyPermissionAsync(SessionPermissionLevel level)
    {
        if (!Enum.IsDefined(level)) { throw new ArgumentOutOfRangeException(nameof(level)); }
        if (!CanReviewPermission || permissionPolicy!.Level == level) { return Task.CompletedTask; }
        permissionChoice = level;
        reviewedPermission = level;
        return ConfirmPermissionAsync();
    }

    private void CaptureChatModelLabel()
    {
        if (providerDraft is not { } draft || providerEpoch != selectionEpoch) { return; }
        chatModelLabel = ChatModelPicker.ChipLabel(draft);
        chatModelDescription = ModelSelectionText.ChatModel(draft);
        chatModelEpoch = selectionEpoch;
        OnPropertyChanged(nameof(ModelChipLabel));
        OnPropertyChanged(nameof(ModelChipDescription));
        OnPropertyChanged(nameof(ChatModelGroups));
    }

    private void NotifyChatModelDetail()
    {
        OnPropertyChanged(nameof(IsChatModelDetailOpen));
        OnPropertyChanged(nameof(ChatModelDetailTitle));
        OnPropertyChanged(nameof(ChatDetailReasonings));
        OnPropertyChanged(nameof(ChatDetailContexts));
        OnPropertyChanged(nameof(ChatDetailReasoning));
        OnPropertyChanged(nameof(ChatDetailContext));
        OnPropertyChanged(nameof(CanApplyChatDetail));
    }
}
