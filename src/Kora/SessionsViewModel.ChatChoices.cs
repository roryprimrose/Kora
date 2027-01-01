using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using RecoveryAction = Kora.Application.Presentation.ChatModelGroup.RecoveryAction;

namespace Kora;

// Chat composer choices: the session permission level and a native model pick apply immediately (D11).
internal sealed partial class SessionsViewModel
{
    private string chatModelLabel = "Model";
    private const string UncheckedChatModelDescription = "This session's model hasn't been checked yet. Open the model picker to check it and its available choices automatically.";
    private string chatModelDescription = UncheckedChatModelDescription;
    private bool checkingChatModels;
    private Task chatModelPreparation = Task.CompletedTask;
    private bool preparingChatModel;
    private long chatModelEpoch = -1;
    private string chatModelSearch = string.Empty;
    private string? chatModelStatus;
    private ProviderService chatDetailService;
    private ProviderCatalogueModel? chatDetailModel;
    private ProviderProfileOption? chatDetailReasoning;
    private ProviderProfileOption? chatDetailContext;
    private PinnedModelService? pins;
    private readonly ModelPickerSections chatModelSections = new();
    private bool chatModelDraftRetired;
    private (long Selection, ProviderService Service)? checkingHostedModels;

    public string ModelChipLabel => chatModelEpoch == selectionEpoch
        ? providerDraft is { } draft && providers?.CatalogueRefresh is not null && !string.Equals(chatModelLabel, "Loading models", StringComparison.Ordinal)
            ? ChatModelPicker.ChipLabel(CachedChatDisplay(draft)) : chatModelLabel : "Model";
    public string ModelChipDescription => (chatModelEpoch == selectionEpoch
        ? providerDraft is { } draft && providers?.CatalogueRefresh is not null && !string.Equals(chatModelLabel, "Loading models", StringComparison.Ordinal)
            ? ModelSelectionText.ChatModel(CachedChatDisplay(draft)) : chatModelDescription : UncheckedChatModelDescription)
        + (SuggestionWaiting ? " " + ModelSelectionText.SuggestionWaiting : string.Empty);
    private bool suggestionsObserved;

    // A model-tool suggestion is inert; this only tells the user that a review is available.
    private bool SuggestionWaiting => !closed && providers is { } owner && selected is { } chat && owner.HasSuggestion(chat.Authority.SessionId);
    public IReadOnlyList<ChatModelGroup> ChatModelGroups
    {
        get
        {
            if (closed || !access.CanInspect || providerDraft is not { } draft || providerEpoch != selectionEpoch
                || draft.Saved.Session != selected?.Authority) { return []; }
            var snapshot = providers?.CatalogueRefresh?.Get();
            return ChatModelPicker.Build(CachedChatDisplay(draft, snapshot), chatModelSearch, pins?.Current,
                chatModelSections, snapshot, PickerAccount);
        }
    }

    internal void NotifyChatModelAccounts()
    {
        if (!closed && providerSurfaceOpen) { OnPropertyChanged(nameof(ChatModelGroups)); }
    }

    private HostedModelAccount PickerAccount(ProviderService service)
    {
        if (SettingsFeedbackModel is not { } host) { return HostedModelAccount.Unknown; }
        if (!host.CanObserveChatModelExecution) { return HostedModelAccount.SettingsUnknown; }
        if (!host.HostedModelsEnabled) { return HostedModelAccount.OnlineDisabled; }
        if (!host.CanRevealPrivatePresentation || !host.CanChangeProviderProfile || !access.CanControl)
        { return HostedModelAccount.Unavailable; }
        if (service == ProviderService.Claude)
        { return host.OpenClaudeSignIn is null ? HostedModelAccount.Unknown : host.ClaudePickerAccount; }
        if (host.OpenCopilotSignInSettings is null || host.CopilotCliDependency is not { } cli) { return HostedModelAccount.Unknown; }
        if (host.IsCopilotSignInActive) { return HostedModelAccount.SigningIn; }
        return cli.Readiness == DependencyReadiness.Ready ? host.CopilotPickerAccount : HostedModelAccount.CliRequired;
    }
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
    public string? ChatModelStatus => chatModelStatus
        ?? (providerSurfaceOpen && checkingHostedModels is { } check && check.Selection == selectionEpoch
            ? "Checking " + SettingsText.Service(check.Service) + " models…" : null)
        ?? (providerDraft is { EffectiveService: ProviderService.Local } draft
            ? providers?.CatalogueRefresh?.Get().For(draft.EffectiveService).Failure : null)
        ?? (SuggestionWaiting ? ModelSelectionText.SuggestionWaiting : null);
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
    public bool CanApplyChatDetail => CanChooseChatModel && chatDetailModel is not null && chatDetailReasoning is not null && chatDetailContext is not null;
    public bool IsChatModelListOpen => !IsChatModelDetailOpen;
    private bool HostedModelExecutionAvailable => SettingsFeedbackModel is null
        || SettingsFeedbackModel.CanObserveChatModelExecution && SettingsFeedbackModel.ObserveChatModelExecution().HostedModelsEnabled;

    public Task LoadChatModelAsync() => LoadChatModelAsync(ListReloadTrigger.Native);

    public bool CanPrepareChatModel => CanInspectProviders && access.CanControl && CanStartPassiveObservation
        && providers?.CatalogueRefresh?.IsPreparationAvailable != false
        && !preparingChatModel
        && selected?.Authority.IsActive == true && SettingsFeedbackModel?.CanObserveChatModelExecution == true
        && providerProposal is null && !IsChatModelDetailOpen;
    public long ProviderCatalogueGeneration => providers?.CatalogueRefresh?.Get().Generation ?? 0;

    internal Task PrepareChatModelAsync(Func<bool> presentationCurrent, Func<bool> presentationReflowed)
    {
        ArgumentNullException.ThrowIfNull(presentationCurrent);
        if (preparingChatModel || !CanPrepareChatModel || !presentationCurrent()) { return chatModelPreparation; }
        var target = RequireSelected().Authority;
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        var reviewRevision = providerReviewRevision;
        var execution = SettingsFeedbackModel!.ObserveChatModelExecution();
        bool SourceCurrent() => !closed && access.CanInspect && access.CanControl
            && control == access.ControlRevision && selected?.Authority == target && selectionEpoch == epoch
            && providerReviewRevision == reviewRevision
            && providers?.CatalogueRefresh?.IsPreparationAvailable != false
            && SettingsFeedbackModel.ObserveChatModelExecution() == execution;
        var presentationRetired = false;
        bool Current()
        {
            if (presentationCurrent()) { return SourceCurrent(); }
            Volatile.Write(ref presentationRetired, true);
            return false;
        }
        bool Reflowed() => !lifetime.IsCancellationRequested && presentationReflowed() && SourceCurrent();
        preparingChatModel = true;
        chatModelPreparation = PrepareAsync();
        return chatModelPreparation;

        async Task PrepareAsync()
        {
            try
            {
                await RunAsync(async () =>
                {
                    BeginChatModelCheck();
                    await Task.Yield();
                    if (providers!.CatalogueRefresh is { } cache && !await cache.WaitForMetadataAsync(lifetime.Token))
                    { RetireChatModelCheck(); return; }
                    SessionProviderDraft? draft = null;
                    try
                    {
                        if (Reflowed()) { return; }
                        if (execution.LocalModelsEnabled)
                        {
                            await SettingsFeedbackModel!.UpgradeLegacyChatThinkingAsync(Current, lifetime.Token);
                            if (Reflowed()) { return; }
                            if (closed || !presentationCurrent() || !access.CanInspect || !access.CanControl
                                || selected?.Authority != target || selectionEpoch != epoch || providerReviewRevision != reviewRevision
                                || SettingsFeedbackModel.ObserveChatModelExecution() != execution)
                            { throw new OperationCanceledException("The original chat presentation changed during app migration."); }
                            control = access.ControlRevision;
                        }
                        draft = await providers!.Inspect(target.SessionId, RequestOrigin.LocalUi, Current, lifetime.Token);
                        if (!Current()) { throw new OperationCanceledException("The original chat presentation changed."); }
                        var migrated = execution.LocalModelsEnabled
                            ? await providers.UpgradeLegacyThinkingAsync(draft, Current, lifetime.Token) : null;
                        if (migrated is not null)
                        {
                            providers.Discard(draft);
                            draft = null;
                            draft = await providers.Inspect(target.SessionId, RequestOrigin.LocalUi, Current, lifetime.Token);
                        }
                        if (!Current()) { throw new OperationCanceledException("The original chat presentation changed."); }
                        providerEpoch = epoch;
                        PublishProviderDraft(draft);
                        draft = null;
                    }
                    catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException
                        && Volatile.Read(ref presentationRetired) && Reflowed())
                    {
                        // The provider rejected the old layout. Discard its draft, not the still-current conversation.
                        Failure(logger, exception.GetType().Name);
                    }
                    finally
                    {
                        if (draft is not null) { providers!.Discard(draft); }
                        RetireChatModelCheck();
                    }
                }, passive: true);
            }
            finally
            {
                preparingChatModel = false;
                OnPropertyChanged(nameof(CanPrepareChatModel));
            }
        }
    }

    private async Task LoadChatModelAsync(ListReloadTrigger trigger)
    {
        if (!CanInspectProviders) { return; }
        await OpenChatModelsAsync(trigger);
        CloseChatModels();
    }

    public Task OpenChatModelsAsync() => OpenChatModelsAsync(ListReloadTrigger.Native);

    internal async Task<bool> RecoverChatModelsAsync(ChatModelGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (checkingHostedModels is not null || !CanChooseChatModel || !providerSurfaceOpen || IsChatModelDetailOpen
            || group.Session is not { } session || session != selected?.Authority
            || group.Service is not (ProviderService.Copilot or ProviderService.Claude) || group.Recovery == RecoveryAction.None
            || providers?.CatalogueRefresh is not { IsPreparationAvailable: true } cache
            || !ChatModelGroups.Any(current => current.Service == group.Service && current.Recovery == group.Recovery))
        { NotifyChatModelAccounts(); return false; }

        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        bool Current() => !closed && providerSurfaceOpen && access.CanInspect && access.CanControl
            && access.ControlRevision == control && selectionEpoch == epoch && selected?.Authority == session;
        chatModelStatus = null;
        if (group.Recovery is RecoveryAction.SignIn or RecoveryAction.SignInAgain)
        {
            var open = group.Service == ProviderService.Claude ? SettingsFeedbackModel?.OpenClaudeSignIn : SettingsFeedbackModel?.OpenCopilotSignInSettings;
            if (Current() && open?.Invoke() == true) { return true; }
            if (Current())
            {
                chatModelStatus = $"Sign-in didn't open. Check the current account in Settings > Models > {SettingsText.Service(group.Service)}.";
                NotifyChatModelChoice();
            }
            return false;
        }

        // A failed account check must not clear the session selection or turn into a model pick.
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), session.SessionId, viewer.TaskId,
            RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        checkingHostedModels = (epoch, group.Service);
        try
        {
            OnPropertyChanged(nameof(ChatModelStatus));
            await cache.RefreshAsync(group.Service, Current, lifetime.Token);
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (OperationCanceledException)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            if (Current()) { chatModelStatus = "The check stopped. Choose Check availability to check this service again."; }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException
            && (exception is InvalidOperationException || cache.Get().For(group.Service).Phase == ProviderCatalogueRefreshPhase.Failed))
        {
            Failure(logger, exception.GetType().Name);
            activity.Complete(HostOperationOutcome.Failed);
            if (Current() && cache.Get().For(group.Service).Failure is null)
            { chatModelStatus = $"Kora couldn't check this service. Check Settings > Models > {SettingsText.Service(group.Service)}."; }
        }
        finally
        {
            checkingHostedModels = null;
            if (!closed && selectionEpoch == epoch) { NotifyChatModelChoice(); }
        }
        return false;
    }

    private async Task OpenChatModelsAsync(ListReloadTrigger trigger)
    {
        if (!CanInspectProviders) { return; }
        ObserveSuggestions();
        SetProviderSurfaceOpen(true);
        RefreshCachedChatDisplay();
        if (providerDraft is null || providerEpoch != selectionEpoch || providerDraft.Saved.Session != selected?.Authority)
        { await RefreshProviders(trigger); }
        else { NotifyChatModelChoice(); }
    }

    private async Task JoinChatModelPreparationAsync()
    {
        Task observed;
        do
        {
            observed = chatModelPreparation;
            await observed.WaitAsync(lifetime.Token);
        }
        while (!ReferenceEquals(observed, chatModelPreparation));
    }

    public void CloseChatModels()
    {
        providerSurfaceOpen = false;
        if (providerProposal is not null) { ClearProviderReview(); }
        else if (providerDraft is { } draft) { providers!.Discard(draft); chatModelDraftRetired = true; }
        CloseChatModelDetail();
        chatModelSearch = string.Empty;
        chatModelStatus = null;
        OnPropertyChanged(nameof(ChatModelSearch));
        OnPropertyChanged(nameof(ChatModelStatus));
        OnPropertyChanged(nameof(ChatModelGroups));
    }

    private void RefreshCachedChatDisplay()
    {
        if (providerDraft is not { } previous || providers?.CatalogueRefresh is not { } cache
            || previous.Saved.Session != selected?.Authority || providerEpoch != selectionEpoch)
        { return; }
        providers.Discard(previous);
        providerDraft = CachedChatDisplay(previous);
        chatModelDraftRetired = true;
        CaptureChatModelLabel();
    }

    private SessionProviderDraft CachedChatDisplay(SessionProviderDraft previous, ProviderCatalogueRefreshState? snapshot = null)
    {
        if (providers?.CatalogueRefresh is not { } cache) { return previous; }
        var current = (snapshot ?? cache.Get()).Observation;
        var app = previous.App;
        var now = providers.Time.GetUtcNow();
        var availability = previous.Saved.Desired.Explain(app, current, now);
        var mode = providers.ObserveMode(previous.Saved);
        var onDeviceOnly = mode is not (Kora.Core.Dependencies.ModelProviderMode.LocalFirst or Kora.Core.Dependencies.ModelProviderMode.HostedPreferred);
        if (onDeviceOnly && SessionProviderProfileConfigurationService.IsHosted(previous.Saved.Desired.EffectiveService(app)))
        { availability = ProviderSelectionAvailability.OnDeviceOnly; }
        return new(previous.Saved, app, current,
            !previous.Saved.Held && availability == ProviderSelectionAvailability.Available
                ? previous.Saved.Desired.ResolveDesired(app) : null,
            Kora.Core.Hosting.RequestOrigin.LocalUi, static () => false, previous.AppRevision, availability, now, onDeviceOnly,
            mode, providers.CanAuthorizeHostedProcessing(previous.Saved.Session.SessionId));
    }

    /// <summary>Plans a row pick; a model with several unretained options opens the detail view instead of guessing.</summary>
    public Task ApplyChatModelAsync(ChatModelRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        // A pinned ID the catalogue no longer offers is shown unavailable and is never picked or substituted.
        if (row.Model is null && row.PinnedId is not null) { return Task.CompletedTask; }
        return ApplyChatPickAsync(new(row.Service, row.Model?.Id), row.Model?.Binding);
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
        ? ApplyChatPickAsync(new(chatDetailService, model.Id, chatDetailReasoning?.Id, chatDetailContext?.Id), model.Binding)
        : Task.CompletedTask;

    private async Task ApplyChatPickAsync(SessionModelPick pick, ProviderModelBinding? expectedBinding = null)
    {
        if (chatModelDraftRetired || providers?.CatalogueRefresh is not null) { await RefreshProviders(); }
        if (providerDraft is not { } draft || !CanChooseChatModel) { return; }
        if (expectedBinding is not null && draft.Observation.For(pick.Service).Models.SingleOrDefault(model => model.Id == pick.Model)?.Binding != expectedBinding)
        {
            chatModelStatus = "That model changed since this menu was shown. Choose it again from the updated list.";
            OnPropertyChanged(nameof(ChatModelStatus));
            return;
        }
        var plan = providers!.PlanManualPick(draft, pick);
        if (plan.Detail is { } detail)
        {
            ShowChatModelDetail(pick.Service, detail);
            chatModelStatus = "Choose an effort level and context size for " + detail.Label + ".";
            OnPropertyChanged(nameof(ChatModelStatus));
            return;
        }
        if (plan.Desired is not { } desired)
        {
            chatModelStatus = "That choice isn't available because " + ModelSelectionText.Reason(pick.Service, plan.Availability)
                + ". " + ModelSelectionText.ChatRecovery(pick.Service, plan.Availability);
            OnPropertyChanged(nameof(ChatModelStatus));
            return;
        }
        await ApplyPreparedChatDesiredAsync(desired);
    }

    private async Task ApplyPreparedChatDesiredAsync(SessionProviderOverrides desired)
    {
        if (providerDraft is not { } draft || !CanChooseChatModel) { return; }
        var recovering = SessionProviderProfileConfigurationService.RequiresFreshPick(draft);
        if (recovering && (desired.Service is null || desired.Binding is null))
        {
            chatModelStatus = "Choose a specific model to replace the choice Kora couldn't confirm. Nothing was changed.";
            OnPropertyChanged(nameof(ChatModelStatus));
            return;
        }
        var authorizesHostedProcessing = recovering ? providers!.RecoveryAllowsHistory(draft, desired)
            : SessionProviderProfileConfigurationService.RequiresHostedProcessingReview(draft, desired);
        if (authorizesHostedProcessing && !HostedModelExecutionAvailable)
        {
            chatModelStatus = "Online models are off or couldn't be confirmed. Check Settings > Models, then choose the model again. Nothing was sent.";
            OnPropertyChanged(nameof(ChatModelStatus));
            return;
        }
        var applied = false;
        await RunAsync(async () =>
        {
            var target = RequireSelected().Authority;
            var epoch = selectionEpoch;
            bool Current() => !closed && providerSurfaceOpen && access.CanControl
                && selectionEpoch == epoch && selected?.Authority == target;
            if (recovering)
            {
                // The pick itself is the fresh choice, including any history decision; online models must be on now.
                await providers!.RecoverNativeAsync(draft, desired,
                    () => Current() && (!authorizesHostedProcessing || HostedModelExecutionAvailable), lifetime.Token);
            }
            else if (authorizesHostedProcessing)
            {
                var proposal = providers!.ReviewPick(draft, desired);
                providerProposal = proposal;
                await providers.Confirm(proposal, RequestOrigin.LocalUi,
                    () => Current() && ReferenceEquals(providerProposal, proposal) && HostedModelExecutionAvailable,
                    lifetime.Token);
            }
            else
            {
                await providers!.ApplyNativeAsync(draft, desired, Current, lifetime.Token);
            }
            applied = true;
        });
        // The writer consumed the draft; a fresh inspection shows the committed state or the reason it was refused.
        await RefreshProviders();
        CloseChatModelDetail();
        chatModelStatus = applied ? null : "The model change couldn't be confirmed. " + Status;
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
    private async Task<(string Message, string? SettingsPath, string? Label)?> ChatModelRefusalAsync(Func<bool> current)
    {
        if (SettingsFeedbackModel?.ObserveChatModelExecution() is { LocalModelsEnabled: false, HostedModelsEnabled: false })
        { return (NoChatModelMessage, "settings.models", "Open Settings > Models"); }
        if (providers is null) { return null; }
        var target = RequireSelected().Authority;
        var draft = await providers.Inspect(target.SessionId, RequestOrigin.LocalUi, current, lifetime.Token);
        try
        {
            if (!current() || draft.Saved.Session != target)
            { throw new InvalidOperationException("The original session model observation is unavailable."); }
            if (SessionProviderProfileConfigurationService.RequiresFreshPick(draft))
            { return (ModelSelectionText.FreshPickRequired(draft) + " Nothing was sent. Your message is still here.", null, null); }
            if (draft.Saved.Held)
            { throw new InvalidOperationException("The original session model observation is unavailable."); }
            var execution = SettingsFeedbackModel?.ObserveChatModelExecution();
            var enabled = execution is null || draft.EffectiveService switch
            {
                ProviderService.Local => execution.LocalModelsEnabled,
                ProviderService.Copilot or ProviderService.Claude => execution.HostedModelsEnabled,
                _ => true,
            };
            if (!enabled)
            {
                var name = draft.EffectiveService == ProviderService.Local ? "On-device" : "Online";
                return ($"{name} models are turned off. Turn them on in Settings > Models or choose an available model in this chat's model picker. Nothing was sent. Your message is still here.",
                    "settings.models", "Open Settings > Models");
            }
            if (draft.EffectiveService == ProviderService.Copilot
                && SettingsFeedbackModel?.CopilotCliDependency is { Readiness: DependencyReadiness.Incompatible } cli)
            {
                return ("Not sent. " + cli.Detail + " Your message is still here.",
                    "settings.models.github-copilot.account", "Open GitHub Copilot settings");
            }
            return draft.Availability == ProviderSelectionAvailability.Available ? null
                : ("I couldn't answer because " + ModelSelectionText.Reason(draft.EffectiveService, draft.Availability)
                    + ". " + ModelSelectionText.ChatRecovery(draft.EffectiveService, draft.Availability)
                    + " Nothing was sent. Your message is still here.", "settings.providers", "Open Models");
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
        checkingChatModels = false;
        if (providers?.CatalogueRefresh?.Get() is { } loading
            && !loading.Observation.Catalogues.Any(item => item.IsCurrent(providers.Time.GetUtcNow()))
            && loading.Services.Any(item => item.Phase is ProviderCatalogueRefreshPhase.Refreshing or ProviderCatalogueRefreshPhase.NotLoaded))
        {
            chatModelLabel = "Loading models";
            chatModelDescription = "The model list is loading in the background. Nothing is being sent.";
            chatModelEpoch = selectionEpoch;
            chatModelStatus = chatModelDescription;
            NotifyChatModelChoice();
            return;
        }
        chatModelLabel = ChatModelPicker.ChipLabel(draft);
        chatModelDescription = ModelSelectionText.ChatModel(draft);
        chatModelEpoch = selectionEpoch;
        chatModelStatus = draft.Availability == ProviderSelectionAvailability.Available ? null : chatModelDescription;
        NotifyChatModelChoice();
    }

    private void BeginChatModelCheck()
    {
        if (providers?.CatalogueRefresh?.Get().Observation.Catalogues.Any(item => item.IsCurrent(providers.Time.GetUtcNow())) == true)
        { return; }
        if (providerDraft is not null && providerEpoch == selectionEpoch && providerDraft.Saved.Session == selected?.Authority)
        { return; }
        checkingChatModels = true;
        chatModelLabel = "Checking models";
        chatModelDescription = "Checking this session's model and available choices. Nothing is being sent.";
        chatModelStatus = chatModelDescription;
        chatModelEpoch = selectionEpoch;
        NotifyChatModelChoice();
    }

    private void RetireChatModelCheck()
    {
        if (!checkingChatModels) { return; }
        checkingChatModels = false;
        chatModelEpoch = -1;
        chatModelStatus = null;
        NotifyChatModelChoice();
    }

    private void NotifyChatModelChoice()
    {
        OnPropertyChanged(nameof(ModelChipLabel));
        OnPropertyChanged(nameof(ModelChipDescription));
        OnPropertyChanged(nameof(ChatModelStatus));
        OnPropertyChanged(nameof(ChatModelGroups));
    }

    private void NotifyChatModelDetail()
    {
        OnPropertyChanged(nameof(IsChatModelListOpen));
        OnPropertyChanged(nameof(IsChatModelDetailOpen));
        OnPropertyChanged(nameof(ChatModelDetailTitle));
        OnPropertyChanged(nameof(ChatDetailReasonings));
        OnPropertyChanged(nameof(ChatDetailContexts));
        OnPropertyChanged(nameof(ChatDetailReasoning));
        OnPropertyChanged(nameof(ChatDetailContext));
        OnPropertyChanged(nameof(CanApplyChatDetail));
    }
}
