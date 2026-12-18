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
        refresh.Command = new AsyncCommand(() =>
        {
            if (!nativePresented || !section.IsEffectivelyVisible || !refresh.IsEnabled || !model.CanChangeProviderProfile)
            { throw new InvalidOperationException("Refresh requires the visible provider and current model access."); }
            var presentation = CapturePresentation();
            // The resulting choices belong to the visible Models editor, including its other subsections.
            var revision = Interlocked.Read(ref providerChoicesRevision);
            return HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => model.ExecuteProviderProfileCommandAsync(
                new(AppearanceCommandOperation.Get, service, Refresh: true), SecurityAuditInitiator.LocalUser,
                settingsPage: true, presentationCurrent: () => presentation() && providerChoicesVisible
                    && revision == Interlocked.Read(ref providerChoicesRevision),
                preserveSelection: true));
        }, exception => model.ReportHostInteractionFailure(exception, "Model list couldn't be refreshed.",
            $"Open Models and check {SettingsText.Service(service)} before refreshing its models."));
    }

    private void UpdateProviderDetails()
    {
        foreach (var page in serviceSections)
        {
            page.Details.IsVisible = !settingsTabs.ShowingOverview;
        }
    }

    private void UpdateModelPages()
    {
        var snapshot = model.ProviderDisplay;
        var groups = model.GetProviderModelGroups(snapshot, string.Empty);
        var service = model.SavedModelService;
        var rows = groups.SelectMany(group => group.Other).ToArray();
        var canChoose = rows.Any(row => row.Enabled);
        var current = rows.FirstOrDefault(row => row.IsCurrent && row.Enabled);
        var chooser = this.FindControl<Expander>("DefaultModelChooser")!;
        chooser.IsVisible = rows.Length > 0;
        chooser.Header = current is not null ? $"{current.Label} · {SettingsText.Service(current.Service)}"
            : canChoose ? "Choose a model" : "Pinned models";
        this.FindControl<TextBlock>("ModelRecovery")!.IsVisible = snapshot is null
            || current is null && service != ProviderService.Unset;
        var setup = this.FindControl<TextBlock>("ModelSetup")!;
        setup.IsVisible = snapshot is not null && service == ProviderService.Unset && !canChoose;
        setup.Text = "No models are ready. Choose a service under Models to sign in or set up Ollama on this PC.";
        this.FindControl<Grid>("ModelThinking")!.IsVisible = model.ProviderReasoningChoices.Count > 1;
        this.FindControl<Grid>("ModelSize")!.IsVisible = model.ProviderContextChoices.Count > 1;
        SettingsSearch.SetShowInOverview(this.FindControl<StackPanel>("CodexSection")!, service == ProviderService.Codex);

        foreach (var page in serviceSections)
        {
            var local = page.Service == ProviderService.Local;
            var enabled = model.CanObserveChatModelExecution && (local ? model.LocalModelsEnabled : model.HostedModelsEnabled);
            var connected = page.Service switch
            {
                ProviderService.Local => snapshot is not null && snapshot.Observation.Installation == LocalProviderInstallation.Installed
                    && snapshot.Observation.For(ProviderService.Local).IsCurrent(snapshot.ObservedAt),
                ProviderService.Copilot => model.IsCopilotSignedIn,
                ProviderService.Claude => model.IsClaudeSignedIn,
                _ => false,
            };
            var available = rows.Where(row => row.Service == page.Service).ToArray();
            var count = available.Count(row => row.Enabled);
            var active = enabled && (connected || count > 0);
            var visible = active || page.Service == service;
            SettingsSearch.SetShowInOverview(page.Section, visible);
            var status = groups.FirstOrDefault(group => group.Service == page.Service)?.Status;
            var summary = count == 1 ? "1 model available" : $"{count} models available";
            page.Status.Text = snapshot is null ? model.ProviderSelectedServiceStatus
                : status ?? (!local && connected ? "Signed in · " + summary : summary);
            page.Refresh.IsEnabled = enabled && (local || active);
            page.Picker.IsVisible = available.Length != 0;
            page.Picker.Groups = new ChatModelGroup[]
            {
                new(ProviderService.Unset, "Choose a default model", null, [], [], available, false, page.Sections, settings: true),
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

    private void OnProviderModelRow(object? sender, ModelPickerRowEventArgs args)
    {
        if (DataContext is not MainViewModel model) { return; }
        if (!model.SelectProviderModel(args.Row)) { return; }
        this.FindControl<Expander>("DefaultModelChooser")!.IsExpanded = false;
        if (!ReferenceEquals(sender, this.FindControl<ModelPickerList>("ProviderModelPicker")))
        { settingsTabs.ShowGroup(providersTab, "Default model"); }
        if (!model.ApplyProviderProfileCommand.CanExecute(null)) { return; }
        new AsyncCommand(() => ProviderModelOperation = model.ApplyProviderProfileCommand.ExecuteAsync(),
            exception => model.ReportHostInteractionFailure(exception, "Default model couldn't be confirmed.",
                "Check the saved default in Settings > Models, then choose a current model and its options.")).Execute(null);
    }

    private void OnProviderModelPin(object? sender, ModelPickerRowEventArgs args) => (DataContext as MainViewModel)?.ToggleProviderModelPin(args.Row);

    private sealed record ServiceSection(ProviderService Service, StackPanel Section, StackPanel Details, TextBlock Status,
        ModelPickerList Picker, MenuItem Refresh)
    {
        public ModelPickerSections Sections { get; } = new();
    }
}
