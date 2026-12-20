using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Controls;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora;

public sealed partial class SettingsView
{
    private readonly List<ServiceSection> serviceSections = [];
    private ServiceSection? selectedServicePage;
    private bool checkOnEntry;

    internal Task ProviderModelOperation { get; private set; } = Task.CompletedTask;

    private void InitializeModelPages()
    {
        AddService(ProviderService.Copilot, "Copilot");
        AddService(ProviderService.Claude, "Claude");
        AddService(ProviderService.Local, "Ollama");
        UpdateModelPages();
    }

    private void AddService(ProviderService service, string name)
    {
        var section = this.FindControl<StackPanel>(name + "Section")!;
        var details = this.FindControl<StackPanel>(name + "Details")!;
        var status = this.FindControl<TextBlock>(name + "ModelsStatus")!;
        var refresh = this.FindControl<MenuItem>("Refresh" + name)!;
        var picker = new ModelPickerList { SettingsPresentation = true, ShowDetails = false };
        AutomationProperties.SetName(picker, SettingsText.Service(service) + " models");
        picker.Bind(IsEnabledProperty, new Binding(nameof(MainViewModel.CanChangeProviderProfile)));
        picker.RowInvoked += OnProviderModelRow;
        picker.PinToggled += OnProviderModelPin;
        details.Children.Add(picker);
        var page = new ServiceSection(service, section, details, status, picker, refresh);
        serviceSections.Add(page);
        refresh.Command = new AsyncCommand(async () =>
        {
            if (!nativePresented || !section.IsEffectivelyVisible || !refresh.IsEnabled || !model.CanChangeProviderProfile)
            { throw new InvalidOperationException("Refresh requires the visible provider and current model access."); }
            var presentation = CapturePresentation();
            // The resulting choices belong to the visible Models editor, including its other subsections.
            var revision = Interlocked.Read(ref providerChoicesRevision);
            page.RefreshPending = true;
            try
            {
                UpdateModelPages();
                await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => model.ExecuteProviderProfileCommandAsync(
                    new(AppearanceCommandOperation.Get, service, Refresh: true), SecurityAuditInitiator.LocalUser,
                    settingsPage: true, presentationCurrent: () => presentation() && providerChoicesVisible
                        && revision == Interlocked.Read(ref providerChoicesRevision),
                    preserveSelection: true));
            }
            finally
            {
                page.RefreshPending = false;
                if (!disposed) { UpdateModelPages(); }
            }
        }, exception => model.ReportHostInteractionFailure(exception, "Model list couldn't be refreshed.",
            $"Open Models and check {SettingsText.Service(service)} before refreshing its models."));
    }

    private void UpdateProviderDetails()
    {
        foreach (var page in serviceSections)
        {
            page.Details.IsVisible = !settingsTabs.ShowingOverview;
            if (page.Service == ProviderService.Copilot) { UpdateCopilotStatusVisibility(page); }
        }
    }

    private void UpdateCopilotStatusVisibility(ServiceSection page)
    {
        // On the account page the account row owns sign-in state; keep discovery progress and errors separate.
        page.Status.IsVisible = !page.Details.IsVisible || !model.IsCopilotSignInActive
            && !model.HasCopilotAccessIssue && (model.IsCopilotSignedIn || page.RefreshPending || !model.HostedModelsEnabled
                || model.ModelCatalogueState?.For(page.Service).Phase is ProviderCatalogueRefreshPhase.Refreshing
                    or ProviderCatalogueRefreshPhase.Failed);
    }

    private bool ObserveModelPage(bool shown)
    {
        // Only a specific service page requests metadata. Search results and the overview read the cache.
        var next = shown && ReferenceEquals(settingsTabs.SelectedItem, providersTab)
            ? serviceSections.FirstOrDefault(page => page.Section.IsVisible
                && string.Equals(settingsTabs.SelectedGroup, SettingsSearch.GetGroup(page.Section), StringComparison.Ordinal))
            : null;
        if (ReferenceEquals(next, selectedServicePage)) { return false; }
        selectedServicePage = next;
        checkOnEntry = next is not null;
        return checkOnEntry;
    }

    private void CheckEnteredService()
    {
        if (!checkOnEntry || selectedServicePage is not { } page || !nativePresented || !model.CanChangeProviderProfile)
        { return; }
        checkOnEntry = false;
        model.RequestMissingModels(page.Service);
        UpdateModelPages();
    }

    private void UpdateModelPages()
    {
        var snapshot = model.ProviderDisplay;
        var catalogue = model.ModelCatalogueState;
        var groups = model.GetProviderModelGroups(snapshot, string.Empty);
        var service = snapshot?.App.Service ?? model.SavedModelService;
        var rows = groups.SelectMany(group => group.Other).ToArray();
        var selectedRows = rows.Where(row => row.Service == service).ToArray();
        var refused = service == ProviderService.Copilot && model.HasCopilotAccessIssue;
        var canChoose = !refused && selectedRows.Any(row => row.Enabled);
        var current = canChoose ? selectedRows.FirstOrDefault(row => row.IsCurrent && row.Enabled) : null;
        var chooser = this.FindControl<Expander>("DefaultModelChooser")!;
        chooser.IsVisible = selectedRows.Length > 0 && !refused;
        chooser.Header = current?.Label ?? (canChoose ? "Choose a model" : "Pinned models");
        this.FindControl<TextBlock>("ModelRecovery")!.IsVisible = snapshot is null || service == ProviderService.Codex;
        var setup = this.FindControl<TextBlock>("ModelSetup")!;
        setup.IsVisible = snapshot is not null && service != ProviderService.Codex && current is null;
        setup.Text = service == ProviderService.Unset
            ? "Choose a provider here, or choose a model in each chat."
            : "Choose a model for this provider. You can choose a different model in any chat.";
        var showOptions = canChoose && model.SelectedProviderServiceChoice?.Service == service
            && model.SelectedProviderProfileModel is { } editing && selectedRows.Any(row => row.Model?.Binding == editing.Binding);
        this.FindControl<Grid>("ModelThinking")!.IsVisible = showOptions && model.ProviderReasoningChoices.Count > 1;
        this.FindControl<Grid>("ModelSize")!.IsVisible = showOptions && model.ProviderContextChoices.Count > 1;

        foreach (var page in serviceSections)
        {
            var local = page.Service == ProviderService.Local;
            var enabled = model.CanObserveChatModelExecution && (local ? model.LocalModelsEnabled : model.HostedModelsEnabled);
            var connected = page.Service switch
            {
                ProviderService.Local => (catalogue?.Observation ?? snapshot?.Observation)?.Installation == LocalProviderInstallation.Installed,
                ProviderService.Copilot => model.IsCopilotSignedIn,
                ProviderService.Claude => model.IsClaudeSignedIn,
                _ => false,
            };
            var available = rows.Where(row => row.Service == page.Service).ToArray();
            var count = available.Count(row => row.Enabled);
            var active = enabled && (connected || count > 0);
            var visible = active || page.Service == model.SavedModelService;
            SettingsSearch.SetShowInOverview(page.Section, visible);
            var status = groups.FirstOrDefault(group => group.Service == page.Service)?.Status;
            var check = catalogue?.For(page.Service);
            var checking = page.RefreshPending || check?.Phase == ProviderCatalogueRefreshPhase.Refreshing;
            page.Status.Text = ServiceStatus(page.Service, check, status, count, enabled, connected, checking);
            if (page.Service == ProviderService.Copilot) { UpdateCopilotStatusVisibility(page); }
            var chosenProvider = page.Service == service;
            if (chosenProvider && current is null)
            {
                var saved = snapshot?.App.For(service);
                var reason = refused ? "Sign in under Models > GitHub Copilot to see its models."
                    : !canChoose ? page.Status.Text : saved is null
                    ? "Choose a model for this provider."
                    : ModelSelectionText.Unavailable("Your saved model", service, snapshot!.Explain(service));
                setup.Text = reason + (saved is null ? string.Empty : " Your saved choice is unchanged.")
                    + " You can choose another model in the chat picker.";
            }
            page.Refresh.IsEnabled = enabled && (local || active) && !checking;
            page.Picker.IsVisible = available.Length != 0 && !(page.Service == ProviderService.Copilot && model.HasCopilotAccessIssue);
            var guidance = chosenProvider ? "Choose a model for new chats or pin it for quick access."
                : "Pin models here, or choose this provider under For new chats to set its model.";
            page.Picker.Groups = new ChatModelGroup[]
            {
                new(ProviderService.Unset, "Models", guidance, [], [],
                    chosenProvider ? available : [.. available.Select(row => row.Enabled
                        ? row with { Enabled = false, Unavailable = guidance } : row)], false, page.Sections, settings: true),
            };
            if (local)
            {
                SettingsSearch.SetShowInOverview(this.FindControl<Border>("OllamaAccess")!, visible);
                SettingsSearch.SetShowInGroup(this.FindControl<Border>("OllamaLimit")!, active);
            }
            else if (page.Service == ProviderService.Claude)
            { SettingsSearch.SetShowInGroup(this.FindControl<Border>("ClaudeLimit")!, active); }
        }
    }

    private string ServiceStatus(ProviderService service, ProviderCatalogueServiceState? check,
        string? status, int count, bool enabled, bool connected, bool checking)
    {
        var local = service == ProviderService.Local;
        var name = local ? "Ollama" : SettingsText.Service(service);
        if (!enabled)
        {
            return status ?? (local ? "To check Ollama, turn on Allow on-device models."
                : "To check online services, turn on Allow online models under Models > For new chats.");
        }
        if (service == ProviderService.Copilot && model.HasCopilotAccessIssue)
        { return model.CopilotAccountStatus; }
        if (check?.Phase == ProviderCatalogueRefreshPhase.WaitingForAdmission)
        { return $"Kora can't check {name} while private access is unavailable. Open Settings in the unlocked app."; }
        if (checking || check?.Phase == ProviderCatalogueRefreshPhase.NotLoaded)
        { return $"Checking {name} models..."; }
        var stamp = check?.CheckedAt is { } at ? $" Last checked: {LocalTimeDisplay.Format(at)}." : string.Empty;
        if (check?.Phase == ProviderCatalogueRefreshPhase.Failed)
        {
            var retained = count == 0 ? string.Empty : " The last verified list is still available.";
            return $"Kora couldn't refresh {name} models. The cause is unknown.{retained} "
                + $"Choose Refresh {name} models in the actions menu to check again." + stamp;
        }
        if (!local && !connected && count == 0)
        { return $"Sign in to {name} to see its models."; }
        if (status is not null) { return status + stamp; }
        if (count == 0)
        { return $"Kora couldn't confirm the {name} model list. Choose Refresh {name} models in the actions menu." + stamp; }
        var summary = count == 1 ? "1 model available." : $"{count} models available.";
        return summary + stamp;
    }

    private void OnProviderModelRow(object? sender, ModelPickerRowEventArgs args)
    {
        if (DataContext is not MainViewModel model) { return; }
        if (!model.SelectProviderModel(args.Row)) { return; }
        this.FindControl<Expander>("DefaultModelChooser")!.IsExpanded = false;
        if (!ReferenceEquals(sender, this.FindControl<ModelPickerList>("ProviderModelPicker")))
        { settingsTabs.ShowGroup(providersTab, "For new chats"); }
        if (!model.ApplyProviderProfileCommand.CanExecute(null)) { return; }
        new AsyncCommand(() => ProviderModelOperation = model.ApplyProviderProfileCommand.ExecuteAsync(),
            exception => model.ReportHostInteractionFailure(exception, "The model for new chats couldn't be confirmed.",
                "Check Settings > Models > For new chats, then choose an available model and its options.")).Execute(null);
    }

    private void OnProviderModelPin(object? sender, ModelPickerRowEventArgs args) => (DataContext as MainViewModel)?.ToggleProviderModelPin(args.Row);

    private sealed record ServiceSection(ProviderService Service, StackPanel Section, StackPanel Details, TextBlock Status,
        ModelPickerList Picker, MenuItem Refresh)
    {
        public ModelPickerSections Sections { get; } = new();
        public bool RefreshPending { get; set; }
    }
}
