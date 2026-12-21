using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Application.ViewModels;

// Pinned models: the shared device-local display preference, the Settings model picker and the pin phrases.
public sealed partial class MainViewModel
{
    private PinnedModelService? pinnedModels;
    private readonly ModelPickerSections providerModelSections = new();
    private string providerModelSearch = string.Empty;
    private string? providerModelPinStatus;
    private ProviderSelectionSnapshot? providerModelDraftSnapshot;
    private string? providerModelSelectionError;

    internal PinnedModelService? PinnedModels => pinnedModels;
    public AsyncCommand ResetPinnedModelsCommand { get; }

    public void BindPinnedModels(PinnedModelService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (pinnedModels is not null) { pinnedModels.Changed -= OnPinnedModelsChanged; }
        pinnedModels = service;
        service.Changed += OnPinnedModelsChanged;
        NotifyProviderModelPicker();
    }

    public string ProviderModelSearch
    {
        get => providerModelSearch;
        set
        {
            if (SetProperty(ref providerModelSearch, value ?? string.Empty)) { OnPropertyChanged(nameof(ProviderModelGroups)); }
        }
    }

    /// <summary>One cached list for new chats. Browsing providers and pins never selects a default.</summary>
    public IReadOnlyList<ChatModelGroup> ProviderModelGroups => GetProviderModelGroups(ProviderDisplay, providerModelSearch);

    internal ProviderSelectionSnapshot? ProviderDisplay => providerProfileConfiguration?.Display;
    internal ProviderService SavedModelService => providerProfileConfiguration?.Get().Saved?.Service ?? ProviderService.Unset;

    internal IReadOnlyList<ChatModelGroup> GetProviderModelGroups(ProviderSelectionSnapshot? snapshot, string search,
        ProviderService? onlyService = null)
    {
        if (snapshot is null) { return []; }
        var groups = ChatModelPicker.SettingsGroups(snapshot, search, pinnedModels?.Current, providerModelSections,
            providerProfileConfiguration?.CatalogueRefresh?.Get(),
            CanObserveChatModelExecution ? ObserveChatModelExecution() : null, onlyService);
        if (!HasCopilotAccessIssue) { return groups; }
        // A refused renewal can precede cache invalidation. The combined pinned group also contains hosted rows.
        return [.. groups.Where(group => group.Service != ProviderService.Copilot).Select(group =>
            group.Service != ProviderService.Unset ? group : new ChatModelGroup(group.Service, group.Title, group.Status, [], [],
                [.. group.Other.Where(row => row.Service != ProviderService.Copilot)], false, providerModelSections, settings: true))];
    }

    /// <summary>Why pins are unavailable or the last native pin change failed; null when there is nothing to report.</summary>
    public string? ProviderModelPinStatus => providerModelPinStatus ?? (pinnedModels is { Current: null } ? PinnedModelService.UnreadableText : null);
    public bool CanResetPinnedModels => pinnedModels is { Current: null };

    /// <summary>
    /// Fills the Settings choice from a picked row: each option keeps the saved tuple's exact ID while the model still
    /// offers it, otherwise takes the only option or the service's provider default. A control with neither stays
    /// unselected for the user to choose. Nothing is saved here; the row's caller saves a complete choice.
    /// </summary>
    internal bool SelectProviderModel(ChatModelRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!CanChangeProviderProfile || !row.Enabled || row.Model is not { } model || row.SettingsSnapshot is not { } snapshot
            || ProviderDisplay is not { } current || !ProviderProfileConfigurationService.Same(snapshot.App, current.App)
            || row.Service == ProviderService.Unset
            || providerProfileConfiguration!.Choices.SingleOrDefault(choice => choice.Service == row.Service) is not { } service
            || !CanPickProvider(row.Service)
            || !snapshot.Models(row.Service).Any(item => ReferenceEquals(item, model))
            || snapshot.Observation.For(row.Service).Account != current.Observation.For(row.Service).Account
            || !current.Models(row.Service).Any(item => item.Id == model.Id && item.Binding == model.Binding))
        {
            providerModelSelectionError = "This model choice can't be confirmed. Choose an available model for new chats. Your saved choice is unchanged.";
            OnPropertyChanged(nameof(ProviderProfileDraftStatus));
            return false;
        }
        providerModelSelectionError = null;
        SelectedProviderServiceChoice = service;
        providerModelDraftSnapshot = snapshot;
        var saved = snapshot.App.For(row.Service);
        SelectedProviderProfileModel = model;
        SelectedProviderReasoning = ProviderProfileRules.Prefill(model.Reasoning, saved?.Reasoning);
        SelectedProviderContext = ProviderProfileRules.Prefill(model.Context, saved?.Context);
        return true;
    }

    private bool CanPickProvider(ProviderService service) => CanObserveChatModelExecution
        && (service == ProviderService.Local ? LocalModelsEnabled
            : HostedModelsEnabled && (service != ProviderService.Copilot || !HasCopilotAccessIssue));

    internal void ToggleProviderModelPin(ChatModelRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (pinnedModels is not { } pins || row.PinTarget is not { } id) { return; }
        var outcome = pins.Toggle(row.Service, id);
        providerModelPinStatus = outcome is PinnedModelChange.Pinned or PinnedModelChange.Unpinned ? null
            : ModelSelectionText.PinOutcome(outcome, row.Label, row.Service);
        NotifyProviderModelPicker();
    }

    public void ResetPinnedModels()
    {
        if (pinnedModels is not { } pins) { return; }
        providerModelPinStatus = pins.Reset() ? null : "Pinned models couldn't be reset. Nothing was changed.";
        NotifyProviderModelPicker();
    }

    internal async Task ExecuteModelPinAsync(ModelPinCommand command, SecurityAuditInitiator initiator, CancellationToken token = default)
    {
        if (disposed) { return; }
        if (pinnedModels is not { } pins)
        {
            ShowFailure("Pinned models unavailable.", "Pinned models aren't available in this host. Nothing was changed.");
            return;
        }
        if (!CanChangeProviderProfile)
        {
            Transcript = "Pinning a model needs original input in the current unlocked host and no pending interaction.";
            return;
        }
        var origin = OriginalOrigin(initiator);
        var remainsEligible = CaptureConfigurationControlEligibility(origin);
        bool Eligible() => !disposed && remainsEligible();
        providerProfileControlActive = true;
        providerFieldPreview = null;
        OnPropertyChanged(nameof(CanChangeProviderProfile));
        try
        {
            var snapshot = await providerProfileConfiguration!.RefreshAsync(origin, Eligible, token);
            var (target, refusal) = command.Pin ? ResolvePin(snapshot, command.Name) : ResolveUnpin(snapshot, pins.Current, command.Name);
            if (target is not { } chosen)
            {
                ShowInformation("Pinned models unchanged.", refusal!);
                return;
            }
            var (service, id, label) = chosen;
            if (!Eligible()) { throw new InvalidOperationException("Input admission changed before the pin was saved."); }
            var outcome = command.Pin ? pins.Pin(service, id) : pins.Unpin(service, id);
            ShowInformation(outcome is PinnedModelChange.Pinned or PinnedModelChange.Unpinned ? "Pinned models" : "Pinned models unchanged.",
                ModelSelectionText.PinOutcome(outcome, label, service));
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or InvalidDataException
            or UnauthorizedAccessException or OperationCanceledException or TimeoutException or HttpRequestException)
        {
            ApplicationLog.Error(logger, exception, "Changing pinned models");
            if (!disposed) { ShowFailure("Pinned models unchanged.", "The cause is unknown. No safe recovery is currently available from this message." + " Nothing was changed."); }
        }
        finally
        {
            providerProfileControlActive = false;
            SynchronizeProviderProfileConfiguration();
            OnPropertyChanged(nameof(CanChangeProviderProfile));
        }
    }

    private static ((ProviderService Service, ProviderChoiceId Id, string Label)? Target, string? Refusal) ResolvePin(
        ProviderSelectionSnapshot snapshot, string name)
    {
        var candidates = ProviderProfileRules.ActiveServices
            .Where(service => ProviderProfileRules.Explain(service, null, snapshot.Observation, snapshot.ObservedAt)
                == ProviderSelectionAvailability.NoSavedChoice)
            .SelectMany(service => snapshot.Models(service).Select(model => (Service: service, Id: model.Id, Label: model.Label))).ToArray();
        return Resolve(candidates, name, "No available service offers " + name
            + ". Say 'what AI services can I use' to hear what's available. Nothing was pinned.");
    }

    private static ((ProviderService Service, ProviderChoiceId Id, string Label)? Target, string? Refusal) ResolveUnpin(
        ProviderSelectionSnapshot snapshot, PinnedModels? pins, string name)
    {
        if (pins is null) { return (null, PinnedModelService.UnreadableText); }
        // A pinned model may have left the catalogue; its exact ID still names it.
        var candidates = ProviderProfileRules.ActiveServices.SelectMany(service => pins.For(service).Select(id => (Service: service, Id: id,
            Label: snapshot.Observation.For(service).Models.FirstOrDefault(model => model.Id == id)?.Label ?? id.Value))).ToArray();
        return Resolve(candidates, name, "No pinned model matches " + name + ". Nothing was unpinned.");
    }

    private static ((ProviderService Service, ProviderChoiceId Id, string Label)? Target, string? Refusal) Resolve(
        (ProviderService Service, ProviderChoiceId Id, string Label)[] candidates, string name, string none)
    {
        var matches = ProviderSpokenNames.Match(name, candidates, candidate => [candidate.Label, candidate.Id.Value]);
        return matches.Count switch
        {
            0 => (null, none),
            1 => (matches[0], null),
            _ => (null, "Several models match " + name + ": " + string.Join(", ", matches.Take(ModelSelectionText.SpokenPageSize)
                .Select(match => match.Label + " on " + SettingsText.Service(match.Service))) + ". Say the full name. Nothing was changed."),
        };
    }

    private void OnPinnedModelsChanged(object? sender, EventArgs args) => uiDispatcher.Post(() =>
    {
        if (!disposed) { NotifyProviderModelPicker(); }
    });

    private void NotifyProviderModelPicker()
    {
        OnPropertyChanged(nameof(ProviderModelGroups));
        OnPropertyChanged(nameof(ProviderModelPinStatus));
        OnPropertyChanged(nameof(CanResetPinnedModels));
    }
}
