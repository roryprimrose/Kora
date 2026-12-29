using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Layout;
using Avalonia;

using Kora.Application.ViewModels;
using Kora.Application.Infrastructure;
using Kora.Application.Hosting;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Application.Presentation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Controls;
using Kora.Core.Voice;
using Kora.Application.Configuration;

using Microsoft.Extensions.DependencyInjection;

namespace Kora;

public sealed partial class SettingsView : UserControl, IDisposable, IRetainedWorkbenchView
{
    private readonly SettingsBrowser settingsTabs;
    private readonly SettingsPage readinessTab;
    private readonly SettingsPage speechAudioTab;
    private readonly SettingsPage appearanceTab;
    private readonly SettingsPage responsesTab;
    private readonly SettingsPage sessionsTab;
    private readonly SettingsPage callsTab;
    private readonly SettingsPage providersTab;
    private readonly AsyncCommand prepareProviderChoices;
    private bool providerPagePresented;
    private bool modePreparationPosted;
    internal Task ProviderModeChoicesOperation { get; private set; } = Task.CompletedTask;
    private volatile bool providerChoicesVisible;
    private long providerChoicesRevision;
    internal Task ProviderChoicesOperation { get; private set; } = Task.CompletedTask;
    private readonly MainViewModel model;
    private readonly Window owner;
    private readonly NativeViewLifetime nativeLifetime;
    private volatile bool disposed;
    private bool nativePresented;
    private bool? callActivationAvailable;
    private string? preparedSettingId;
    internal Window Owner => owner;
    internal bool IsNativePresented => nativePresented;
    private bool IsActive => nativeLifetime.IsActive;
    internal event EventHandler? PresentationChanged;
    internal event EventHandler? Closed;
    internal event EventHandler? HotReloaded;
    internal string? SelectedPageName => (settingsTabs.SelectedItem as SettingsPage)?.Name;

    public SettingsView() => throw new InvalidOperationException("Settings requires an explicit host-owned view and window.");

    public SettingsView(MainViewModel viewModel, Window owner, SpeechCaptionWindowController? captionDisplay = null)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(owner);
        model = viewModel;
        this.owner = owner;
        AvaloniaXamlLoader.Load(this);
        SearchClear.Attach(this.FindControl<TextBox>("ProviderModelSearchBox")!, "Clear model search");
        // Remove before indexing: the browser controls visibility itself, including for exact ID searches.
        if (!model.HasSpeechComparisonProfiles)
        {
            var comparison = this.FindControl<Border>("SpeechComparisonCard")!;
            ((StackPanel)comparison.Parent!).Children.Remove(comparison);
        }
        settingsTabs = this.FindControl<SettingsBrowser>("SettingsTabs")
            ?? throw new InvalidOperationException("The settings tab control is unavailable.");
        readinessTab = this.FindControl<SettingsPage>("ReadinessTab")
            ?? throw new InvalidOperationException("The readiness settings tab is unavailable.");
        speechAudioTab = this.FindControl<SettingsPage>("SpeechAudioTab")
            ?? throw new InvalidOperationException("The speech and audio settings tab is unavailable.");
        appearanceTab = this.FindControl<SettingsPage>("AppearanceTab")
            ?? throw new InvalidOperationException("The appearance settings tab is unavailable.");
        responsesTab = this.FindControl<SettingsPage>("ResponsesTab")
            ?? throw new InvalidOperationException("The response settings tab is unavailable.");
        sessionsTab = this.FindControl<SettingsPage>("SessionsTab")
            ?? throw new InvalidOperationException("The session settings tab is unavailable.");
        callsTab = this.FindControl<SettingsPage>("CallsTab")
            ?? throw new InvalidOperationException("The call settings tab is unavailable.");
        providersTab = this.FindControl<SettingsPage>("ProvidersTab")
            ?? throw new InvalidOperationException("The provider settings tab is unavailable.");
        DataContext = viewModel;
        nativeLifetime = new(this, owner, () => model.CanRevealPrivatePresentation);
        InitializeModelPages();
        nativeLifetime.PresentationChanged += OnNativePresentationChanged;
        nativeLifetime.ActivationChanged += OnNativeActivationChanged;
        owner.Closed += OnHostClosed;
        model.PrivacyClosureRequested += OnPrivacyClosed;
        model.PropertyChanged += OnProviderAccountChanged;
        prepareProviderChoices = new(() =>
        {
            var presentation = CapturePresentation();
            var revision = Interlocked.Read(ref providerChoicesRevision);
            return ProviderChoicesOperation = HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
            {
                bool Current() => presentation() && providerChoicesVisible && revision == Interlocked.Read(ref providerChoicesRevision);
                await model.PrepareProviderModeAsync(Current);
                if (Current() && model.CanChangeProviderProfile) { await model.PrepareProviderProfileAsync(Current); }
            });
        }, exception => model.ReportHostInteractionFailure(exception, "AI services couldn't be checked.",
            "The AI service list couldn't be loaded. Open Models, choose a service and refresh its models from the actions menu."));
        settingsTabs.SelectionChanged += (_, _) =>
        {
            BindCallActivationReviewLifetime();
            RecheckReadinessWhenShown();
            PrepareResponseChoicesWhenShown();
            PrepareProvidersWhenShown();
        };
        settingsTabs.ResultsChanged += (_, _) =>
        {
            UpdateProviderDetails();
            var id = settingsTabs.ExactSettingId;
            if (!string.Equals(preparedSettingId, id, StringComparison.Ordinal))
            {
                preparedSettingId = id;
                PrepareIndividualSetting(id);
            }
            BindCallActivationReviewLifetime();
            PrepareProvidersWhenShown();
        };
        if (captionDisplay is not null)
        {
            var captionSelector = this.FindControl<CaptionDisplaySelector>("CaptionDisplaySelector")!;
            captionSelector.Bind(captionDisplay);
            PropertyChanged += (_, args) =>
            {
                if (args.Property == IsVisibleProperty && !IsVisible) { captionSelector.RetireNativeChoices(); }
            };
        }
        settingsTabs.Initialize();
        (this.FindControl<ComboBox>("SpeakerChoice")
            ?? throw new InvalidOperationException("The speaker setting is unavailable.")).DropDownOpened += (_, _) => PrepareSpeakerChoices();
        settingsTabs.BindSettingIdCopy(id => HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
            () => CopySettingIdAsync(id)), exception => model.ReportHostInteractionFailure(
                "The setting ID couldn't be copied. Try again."));
    }

    private Task CopySettingIdAsync(string id)
    {
        nativeLifetime.Refresh();
        if (disposed || !IsNativePresented || !model.CanRevealPrivatePresentation
            || !settingsTabs.IsSettingVisible(id) || !ReferenceEquals(TopLevel.GetTopLevel(this), owner))
        { throw new InvalidOperationException("Copy Setting ID requires the original visible private settings host."); }
        var clipboard = owner.Clipboard ?? throw new InvalidOperationException("The native clipboard is unavailable.");
        return NativeDetailClipboard.WriteDataAsync(clipboard.SetDataAsync, id, null);
    }

    private void BindCallActivationReviewLifetime()
    {
        var presented = IsNativePresented && IsActive;
        var enablementShown = presented && settingsTabs.IsSettingVisible(CallVoiceEnablementId);
        var available = presented && (settingsTabs.IsSettingVisible("settings.calls.input.voice-activation") || enablementShown);
        if (callActivationAvailable != available)
        {
            callActivationAvailable = available;
            model.BindCallVoiceActivationNativeLifetime(available);
        }
        if (enablementShown && !callVoiceEnablementShown) { InspectCallVoiceActivationVoiceEnablement(); }
        callVoiceEnablementShown = enablementShown;
    }

    private void OnNativePresentationChanged(object? sender, EventArgs args) => RefreshPresentation();

    // Readiness has no saved settings, so it re-checks whenever it is shown; its cog can also refresh it.
    private void RecheckReadinessWhenShown()
    {
        if (!nativePresented || !ReferenceEquals(settingsTabs.SelectedItem, readinessTab)) { return; }
        if (settingsTabs.ExactSettingId is "settings.readiness")
        {
            // A probe marks the app busy. Let the feedback link finish its synchronous admission checks first.
            var current = CapturePresentation();
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (current() && ReferenceEquals(settingsTabs.SelectedItem, readinessTab) && model.RefreshCommand.CanExecute(null))
                { model.RefreshCommand.Execute(null); }
            });
        }
        else if (model.RefreshCommand.CanExecute(null)) { model.RefreshCommand.Execute(null); }
    }
    // Response-mode, caption and speaker choices need a user request to load, so they load when Settings is shown.
    private void PrepareResponseChoicesWhenShown()
    {
        if (nativePresented && model.PrepareResponseChoicesCommand.CanExecute(null)) { model.PrepareResponseChoicesCommand.Execute(null); }
        PrepareSpeakerChoices();
    }

    // A speaker change clears the choices, so opening the empty dropdown loads them again on the user's request.
    private void PrepareSpeakerChoices()
    {
        if (nativePresented && model.OutputDeviceChoices.Count == 0 && model.PrepareOutputDeviceChoicesCommand.CanExecute(null))
        { model.PrepareOutputDeviceChoicesCommand.Execute(null); }
    }

    private void PrepareProvidersWhenShown()
    {
        var choicesVisible = nativePresented && providersTab.IsVisible && (settingsTabs.IsSettingVisible(ProviderProfileCommand.ProfileOption)
            || settingsTabs.IsSettingVisible(ProviderModeCommand.OptionId) || serviceSections.Any(page => page.Section.IsVisible));
        if (providerChoicesVisible != choicesVisible)
        {
            providerChoicesVisible = choicesVisible;
            Interlocked.Increment(ref providerChoicesRevision);
        }
        var shown = choicesVisible && (ReferenceEquals(settingsTabs.SelectedItem, providersTab)
            || !string.IsNullOrWhiteSpace(settingsTabs.Filter));
        var newlyShown = shown && !providerPagePresented;
        providerPagePresented = shown;
        var entered = ObserveModelPage(shown);
        if (newlyShown || entered && model.ProviderDisplay is null) { PrepareProviderChoices(); }
        else if (shown) { PrepareProviderModeChoices(); }
        CheckEnteredService();
    }

    private void PrepareProviderChoices()
    {
        if (nativePresented && (model.CanChangeProviderProfile || model.CanChangeProviderMode) && prepareProviderChoices.CanExecute(null))
        { prepareProviderChoices.Execute(null); }
    }

    private void OnProviderAccountChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(MainViewModel.ProviderModelGroups) or nameof(MainViewModel.IsCopilotSignedIn)
            or nameof(MainViewModel.IsClaudeSignedIn) or nameof(MainViewModel.ProviderProfileConfigurationStatus)
            or nameof(MainViewModel.IsCopilotSignInActive) or nameof(MainViewModel.HasCopilotAccessIssue))
        { UpdateModelPages(); }
        if (args.PropertyName is nameof(MainViewModel.CanChangeProviderProfile))
        { CheckEnteredService(); }
        if (providerPagePresented && args.PropertyName is nameof(MainViewModel.NeedsProviderModePreparation)
            or nameof(MainViewModel.CanChangeProviderMode))
        { PrepareProviderModeChoices(); }
        if (model.ProviderCatalogueGeneration == 0 && providerPagePresented
            && args.PropertyName is nameof(MainViewModel.IsCopilotSignedIn) or nameof(MainViewModel.IsClaudeSignedIn))
        { PrepareProviderChoices(); }
    }
    private void PrepareProviderModeChoices()
    {
        if (modePreparationPosted || !nativePresented || !providerPagePresented || !model.CanChangeProviderMode
            || !model.NeedsProviderModePreparation || !prepareProviderChoices.CanExecute(null)) { return; }
        modePreparationPosted = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            modePreparationPosted = false;
            if (disposed || !nativePresented || !providerPagePresented || !model.CanChangeProviderMode || !model.NeedsProviderModePreparation) { return; }
            var presentation = CapturePresentation();
            ProviderModeChoicesOperation = HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
                () => model.PrepareProviderModeAsync(() => presentation() && providerPagePresented));
        });
    }
    private void OnNativeActivationChanged(object? sender, EventArgs args) => BindCallActivationReviewLifetime();
    private void OnHostClosed(object? sender, EventArgs args) => Dispose();
    private void OnPrivacyClosed(object? sender, EventArgs args)
    {
        IsVisible = false;
        RefreshPresentation();
    }

    private void RefreshPresentation()
    {
        var presented = !disposed && nativeLifetime.IsPresented;
        if (nativePresented != presented)
        {
            nativePresented = presented;
            if (!presented)
            {
                model.CancelSpokenApprovalReview();
            }
            else { RecheckReadinessWhenShown(); PrepareResponseChoicesWhenShown(); }
            PresentationChanged?.Invoke(this, EventArgs.Empty);
        }
        BindCallActivationReviewLifetime();
        PrepareProvidersWhenShown();
    }

    internal Func<bool> CapturePresentation() => nativeLifetime.Capture();

    internal void RefreshNativePresentation()
    {
        nativeLifetime.Refresh();
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        skillRuntimeSetup?.Dispose();
        nativeLifetime.PresentationChanged -= OnNativePresentationChanged;
        nativeLifetime.ActivationChanged -= OnNativeActivationChanged;
        nativeLifetime.Dispose();
        settingsTabs.Dispose();
        owner.Closed -= OnHostClosed;
        model.PrivacyClosureRequested -= OnPrivacyClosed;
        model.PropertyChanged -= OnProviderAccountChanged;
        RefreshPresentation();
        Closed?.Invoke(this, EventArgs.Empty);
    }

    public void ShowReadiness() => SelectPage(readinessTab);

    internal void ShowPage(string? name)
    {
        if (name is not null && this.FindControl<SettingsPage>(name) is { } page) { SelectPage(page); }
    }

    // Debug hot reload (HotAvalonia) calls this by name after reloading this view's XAML. The constructor's
    // setup does not rerun, so the host replaces this view with a freshly constructed one.
    internal void InitializeComponentState() => HotReloaded?.Invoke(this, EventArgs.Empty);

    public void ShowMaintenance() => SelectPage(this.FindControl<SettingsPage>("MaintenanceTab")
        ?? throw new InvalidOperationException("The maintenance settings tab is unavailable."));

    // Update checks are a separate composed service; without it the Maintenance page has nothing to show.
    internal void BindMaintenance(Kora.Application.Maintenance.MaintenanceViewModel? maintenance)
    {
        var view = this.FindControl<MaintenanceView>("MaintenanceView")
            ?? throw new InvalidOperationException("The maintenance view is unavailable.");
        view.DataContext = maintenance;
        view.IsVisible = maintenance is not null;
    }

    public void ShowVoiceRecovery() => settingsTabs.RevealSetting("settings.speech-audio.input.device");

    internal bool HasSetting(string id) => settingsTabs.SettingIds.Contains(id, StringComparer.Ordinal);

    public void ShowFilter(string query)
    {
        settingsTabs.ShowFilter(query);
        PrepareIndividualSetting(settingsTabs.ExactSettingId);
    }

    private void PrepareIndividualSetting(string? id)
    {
        if (id is null) { return; }
        if (VoiceCaptureTimingCommand.OptionIds.Contains(id, StringComparer.Ordinal))
        { model.SelectedVoiceTimingOption = id; }
        else if (id is SpeechTextCommand.PlacementId or SpeechTextCommand.DelayId or SpeechTextCommand.WordEmphasisId)
        {
            model.SelectedSpeechCaptionOption = id switch
            {
                SpeechTextCommand.PlacementId => SpeechCaptionOption.Placement,
                SpeechTextCommand.DelayId => SpeechCaptionOption.DismissalDelay,
                _ => SpeechCaptionOption.WordEmphasis,
            };
        }
    }

    private void SelectPage(SettingsPage page)
    {
        settingsTabs.Filter = string.Empty;
        settingsTabs.SelectedItem = page;
    }

    public void ShowSection(SettingsSection section)
    {
        var tab = section switch
        {
            SettingsSection.Appearance => appearanceTab,
            SettingsSection.SpeechAudio => speechAudioTab,
            SettingsSection.Responses => responsesTab,
            SettingsSection.Sessions => sessionsTab,
            SettingsSection.Calls => callsTab,
            _ => throw new ArgumentOutOfRangeException(nameof(section), section, "Unknown Settings section."),
        };
        SelectPage(tab);
        if (!ReferenceEquals(settingsTabs.SelectedItem, tab))
        { throw new InvalidOperationException("The native Settings section was not selected."); }
    }

    internal void ShowPresence(Func<bool> admitted)
    {
        ShowSection(SettingsSection.Appearance);
        settingsTabs.ShowGroup(appearanceTab, "Presence");
        UpdateLayout();
        var heading = this.FindControl<TextBlock>("PresenceHeading")
            ?? throw new InvalidOperationException("The Presence settings heading is unavailable.");
        if (!admitted() || !IsNativePresented)
        { throw new OperationCanceledException("Presence settings navigation was retired before focus."); }
        heading.BringIntoView();
        if (!admitted() || !heading.Focus() || !admitted())
        { throw new InvalidOperationException("The existing Presence settings could not be focused; no setting was changed."); }
    }

    // Installing downloads and runs software, so the exact disclosure is shown in place before it starts.
    private void OnInstallLocalModelClicked(object? sender, RoutedEventArgs eventArgs) => ShowInstallConfirmation("LocalModel",
        $"Install Ollama 0.35.1 for your Windows account if needed, then download the Qwen3 1.7B AI model (about 1.36 GB) from Ollama. The model uses the Apache 2.0 license. {AssistantNameDisplay.Current.Name} will check the download and test the model on this device. This uses internet access, disk space and processing power. Existing models will not be replaced.");

    private void OnInstallPowerShellClicked(object? sender, RoutedEventArgs eventArgs) => ShowInstallConfirmation("PowerShell",
        $"{AssistantNameDisplay.Current.Name} will use an existing working PowerShell 7 installation, or install it from Microsoft's package using Windows Package Manager for your Windows account. Installation may use internet access and disk space. {AssistantNameDisplay.Current.Name} will check that PowerShell starts correctly. This setup does not run skill scripts or give them permission to run.");

    private void OnCancelLocalModelInstall(object? sender, RoutedEventArgs eventArgs) => HideInstallConfirmation("LocalModel");

    private void OnCancelPowerShellInstall(object? sender, RoutedEventArgs eventArgs) => HideInstallConfirmation("PowerShell");

    private void OnInstallCopilotCliClicked(object? sender, RoutedEventArgs eventArgs) =>
        ShowInstallConfirmation("CopilotCli", CopilotCliDisclosure());

    private void OnInstallProvidersCopilotCliClicked(object? sender, RoutedEventArgs eventArgs) =>
        ShowInstallConfirmation("ProvidersCopilotCli", CopilotCliDisclosure());

    private void OnCancelCopilotCliInstall(object? sender, RoutedEventArgs eventArgs) => HideInstallConfirmation("CopilotCli");

    private void OnCancelProvidersCopilotCliInstall(object? sender, RoutedEventArgs eventArgs) => HideInstallConfirmation("ProvidersCopilotCli");

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click requires void; setup failures are explicitly reported to the supplied model.")]
    private async void OnConfirmCopilotCliInstall(object? sender, RoutedEventArgs eventArgs) =>
        await ConfirmCopilotCliInstallAsync("CopilotCli");

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click requires void; setup failures are explicitly reported to the supplied model.")]
    private async void OnConfirmProvidersCopilotCliInstall(object? sender, RoutedEventArgs eventArgs) =>
        await ConfirmCopilotCliInstallAsync("ProvidersCopilotCli");

    private string CopilotCliDisclosure()
    {
        var name = AssistantNameDisplay.Current.Name;
        var source = model.CopilotCliDependency?.Readiness == DependencyReadiness.Incompatible
            ? $"{name} will run the installed GitHub Copilot CLI's own update command, which downloads the latest stable release from GitHub."
            : $"{name} will install the GitHub Copilot CLI from GitHub's package using Windows Package Manager for your Windows account.";
        return source + $" This uses internet access and disk space. {name} then checks that the CLI is signed by GitHub, Inc. and is a supported version. Setup doesn't sign in or send anything.";
    }

    private async Task ConfirmCopilotCliInstallAsync(string name)
    {
        HideInstallConfirmation(name);
        try { await model.InstallCopilotCliAsync(); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            model.ReportHostInteractionFailure(exception, "GitHub Copilot CLI setup could not finish.",
                "Open Readiness and choose Refresh to check what changed before installing or updating again.",
                [new(ResponseActionKind.OpenSettings, "Open readiness settings", "settings.readiness")]);
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click requires void; the guarded navigation is awaited and failures are reported.")]
    private async void OnPowerShellSetupFeedbackClicked(object? sender, RoutedEventArgs eventArgs)
    {
        if (sender is not Button { Tag: ResponseAction action } button) { return; }
        Exception? reported = null;
        try
        {
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
                () => model.RunNativeSettingsFeedbackOperationAsync(async () =>
                {
                    Func<bool>? sourceCurrent = null;
                    try
                    {
                        nativeLifetime.Refresh();
                        if (!nativeLifetime.IsPresented || !nativeLifetime.IsActive) { return; }
                        var current = nativeLifetime.Capture();
                        sourceCurrent = () => current() && !disposed && IsNativePresented && IsActive
                            && button.IsEffectivelyVisible && ReferenceEquals(model.PowerShellSetupAction, action);
                        await model.ExecutePowerShellSetupActionAsync(action, sourceCurrent);
                    }
                    catch (Exception exception) when (exception is InvalidOperationException or IOException
                        or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
                    {
                        model.LogSettingsFeedbackFailure(exception);
                        reported = exception;
                        if (sourceCurrent?.Invoke() == true) { model.ShowSettingsFeedbackFailure(); }
                        throw;
                    }
                }));
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            if (!ReferenceEquals(exception, reported)) { model.LogSettingsFeedbackFailure(exception); }
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click requires void; setup failures are explicitly reported to the supplied model.")]
    private async void OnConfirmLocalModelInstall(object? sender, RoutedEventArgs eventArgs)
    {
        HideInstallConfirmation("LocalModel");
        try { await model.InstallLocalModelAsync(); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            model.ReportHostInteractionFailure(exception, "On-device model setup could not finish.",
                "On-device model setup could not finish. The cause is unknown. Choose Refresh in Readiness to inspect the installed state before another Install review.",
                [new(ResponseActionKind.OpenSettings, "Review Readiness", "settings.readiness")]);
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click requires void; setup failures are explicitly reported to the supplied model.")]
    private async void OnConfirmPowerShellInstall(object? sender, RoutedEventArgs eventArgs)
    {
        HideInstallConfirmation("PowerShell");
        try { await model.InstallPowerShellAsync(); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            model.ReportHostInteractionFailure(exception, "PowerShell setup could not finish.",
                "PowerShell setup could not finish. The cause is unknown. Choose Refresh in Readiness to inspect the installed state before another Install review.",
                [new(ResponseActionKind.OpenSettings, "Review Readiness", "settings.readiness")]);
        }
    }

    private void ShowInstallConfirmation(string name, string disclosure)
    {
        this.FindControl<TextBlock>(name + "InstallDisclosure")!.Text = disclosure;
        this.FindControl<StackPanel>(name + "InstallConfirmation")!.IsVisible = true;
    }

    private void HideInstallConfirmation(string name)
    {
        this.FindControl<StackPanel>(name + "InstallConfirmation")!.IsVisible = false;
    }
}