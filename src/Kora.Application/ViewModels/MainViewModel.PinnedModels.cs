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

    /// <summary>Settings > Providers model picker for the selected service; choosing a row fills the unsaved complete-tuple draft.</summary>
    public IReadOnlyList<ChatModelGroup> ProviderModelGroups
    {
        get
        {
            if (SelectedProviderServiceChoice is not { Service: not ProviderService.Unset } choice) { return []; }
            var group = ChatModelPicker.ServiceGroup(choice.Service, ProviderProfileModels, providerProfileConfiguration!.SavedModelFor(choice)?.Id,
                SelectedProviderProfileModel?.Id, providerModelSearch, pinnedModels?.Current, providerModelSections);
            // The service status above already explains an empty list; an empty heading would add nothing.
            return group.Rows.Count == 0 ? [] : [group];
        }
    }

    /// <summary>Why pins are unavailable or the last native pin change failed; null when there is nothing to report.</summary>
    public string? ProviderModelPinStatus => providerModelPinStatus ?? (pinnedModels is { Current: null } ? PinnedModelService.UnreadableText : null);
    public bool CanResetPinnedModels => pinnedModels is { Current: null };

    /// <summary>
    /// Fills the Settings draft from a picked row. An option is kept only when the model advertises the saved tuple's exact
    /// ID or offers exactly one; anything else stays unselected until the user chooses. Nothing is saved here.
    /// </summary>
    internal void SelectProviderModel(ChatModelRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!CanChangeProviderProfile || row.Model is not { } model || !ProviderProfileModels.Any(item => ReferenceEquals(item, model))) { return; }
        // Settings lists models only from a current catalogue, which exists only after a completed inspection populated Desired.
        var saved = providerProfileConfiguration!.Get().Desired!.For(row.Service);
        SelectedProviderProfileModel = model;
        SelectedProviderReasoning = Retained(model.Reasoning, saved?.Reasoning);
        SelectedProviderContext = Retained(model.Context, saved?.Context);
    }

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
            if (!disposed) { ShowFailure("Pinned models unchanged.", exception.Message + " Nothing was changed."); }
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
        var candidates = Enum.GetValues<ProviderService>()
            .Where(service => service != ProviderService.Unset && ProviderProfileRules.Explain(service, null, snapshot.Observation, snapshot.ObservedAt)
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
        var candidates = Enum.GetValues<ProviderService>().SelectMany(service => pins.For(service).Select(id => (Service: service, Id: id,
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

    private static ProviderProfileOption? Retained(IReadOnlyList<ProviderProfileOption> options, ProviderChoiceId? saved) =>
        options.SingleOrDefault(option => option.Id == saved) ?? (options.Count == 1 ? options[0] : null);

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
