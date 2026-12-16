using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using WixToolset.BootstrapperApplicationApi;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Windows.Audio;

namespace Kora.Setup;

[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "Avalonia owns the window lifetime; Closed disposes the cancellation source after optional work terminates.")]
public sealed partial class SetupWindow : Window
{
    private readonly InstallerSession session;
    private readonly InstallerPreflightState preflight;
    private readonly InstallerPresentation presentation;
    private readonly bool preview;
    private readonly CancellationTokenSource optionalCancellation = new();
    private bool preparingOptional;
    private bool checkingPreflight;
    private bool closed;
    private bool closeRequested;
    private InstallScope? startupScope;
    private InstallerStartupStatus? startupSnapshot;
    private readonly SpeechComponentSetupService? speechComponents;
    private IReadOnlyList<SpeechComponentInstallChoice> speechChoices = [];
    private readonly Dictionary<SpeechComponentIdentity, bool> speechSelections = [];
    private const string SpeechOfferLabel = "Prepare speech data for Kora (recommended)";

    internal Task DependencyCheck { get; private set; } = Task.CompletedTask;

    public SetupWindow(InstallerSession session, string version, InstallerPreflightState preflight, bool preview = false,
        LaunchAction requestedAction = LaunchAction.Install, SpeechComponentSetupService? speechComponents = null)
    {
        this.session = session;
        this.preflight = preflight;
        this.preview = preview;
        this.speechComponents = speechComponents;
        presentation = new InstallerPresentation(session,
            requestedAction == LaunchAction.Repair ? SetupAction.Repair : SetupAction.Uninstall,
            requiresInstalledPackage: requestedAction is LaunchAction.Repair or LaunchAction.Uninstall);
        InitializeComponent();
        if (preview) { ShowPreviewSpeechOffer(); }
        VersionLabel.Text = version;
        Title = $"Kora Setup - {version}";
        BrandMark.AnimationEnabled = WindowsMotionPreference.IsAnimationEnabled();
        WireDetails(RuntimeDisclosure, RuntimeDetailsPanel);
        WireDetails(PowerShellDisclosure, PowerShellDetails);
        WireDetails(InferenceDisclosure, InferenceDetails);
        WireDetails(KokoroDisclosure, KokoroDetails);
        WireDetails(CopilotDisclosure, CopilotDetails);
        ExpandSelectedOption(PowerShellOption, PowerShellDisclosure);
        ExpandSelectedOption(InferenceOption, InferenceDisclosure);
        ExpandSelectedOption(KokoroOption, KokoroDisclosure);
        ExpandSelectedOption(CopilotOption, CopilotDisclosure);
        CurrentUserScope.IsCheckedChanged += (_, _) => SelectScope(InstallScope.CurrentUser, CurrentUserScope.IsChecked);
        AllUsersScope.IsCheckedChanged += (_, _) => SelectScope(InstallScope.AllUsers, AllUsersScope.IsChecked);
        ActionButton.Click += (_, _) => Start(PrimaryAction);
        RepairButton.Click += (_, _) =>
        {
            if (!closeRequested)
            {
                presentation.SwitchAction();
                Refresh();
            }
        };
        RetryDetectionButton.Click += OnCheckDependencies;
        Opened += OnCheckDependencies;
        CloseButton.Click += (_, _) =>
        {
            if (session.CanCancelOptional || session.CanCancelShutdown)
            {
                optionalCancellation.Cancel();
                CloseButton.IsEnabled = false;
            }
            else
            {
                Close();
            }
        };
        Closing += (_, args) =>
        {
            if (session.CanClose && checkingPreflight)
            {
                args.Cancel = true;
                closeRequested = true;
                optionalCancellation.Cancel();
                Refresh();
                return;
            }
            args.Cancel = !session.CanClose;
            if (!args.Cancel)
            {
                session.Cancel();
            }
        };
        Closed += (_, _) =>
        {
            closed = true;
            session.PropertyChanged -= OnSessionChanged;
            preflight.PropertyChanged -= OnPreflightChanged;
            optionalCancellation.Cancel();
            if (!checkingPreflight) { optionalCancellation.Dispose(); }
            session.AcceptClose(!preview && session.CanLaunchOnClose && LaunchOption.IsChecked == true);
        };
        session.PropertyChanged += OnSessionChanged;
        preflight.PropertyChanged += OnPreflightChanged;
        Refresh();
    }

    private SetupAction PrimaryAction => presentation.Action;

    [SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click boundary; shutdown cancellation and failures are surfaced before planning.")]
    private async void Start(SetupAction action)
    {
        var selection = action == SetupAction.Uninstall ? new OptionalComponents()
            : new OptionalComponents(PowerShellOption.IsChecked == true,
                InferenceOption.IsChecked == true, KokoroOption.IsChecked == true, CopilotOption.IsChecked == true)
                { Speech = Array.AsReadOnly(speechChoices.Where(choice => choice.Selected).ToArray()) };
        try
        {
            var startAtLogin = action != SetupAction.Uninstall && StartupOption.IsChecked == true;
            if (action != SetupAction.Uninstall) { preflight.ValidateSelection(selection, session.Scope, startAtLogin); }
            foreach (var choice in selection.Speech) { choice.Approve(); }
            await session.StartAsync(action, consent: true, optionalComponents: selection, startAtLogin: startAtLogin,
                cancellationToken: optionalCancellation.Token);
        }
        catch (InvalidOperationException exception)
        {
            session.Fail(exception.HResult);
        }
    }

    [SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Opened/Click require void; cancellation is observed and failures route to the logged setup failure state.")]
    private async void OnCheckDependencies(object? sender, EventArgs args)
    {
        if (checkingPreflight || closed || closeRequested || !session.CanStart) { return; }
        DependencyCheck = CheckDependenciesAsync();
        await DependencyCheck;
    }

    private async Task CheckDependenciesAsync()
    {
        checkingPreflight = true;
        Refresh();
        try
        {
            await preflight.CheckAsync(optionalCancellation.Token);
            if (speechComponents is not null && !preview && PrimaryAction != SetupAction.Uninstall)
            {
                await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
                {
                    speechChoices = await SpeechComponentInstallChoice.InspectAsync(speechComponents,
                        () => !closed && !closeRequested && !optionalCancellation.IsCancellationRequested,
                        optionalCancellation.Token);
                });
                SpeechComponentOptions.Children.Clear();
                if (speechChoices.Count == 0)
                {
                    SpeechComponentOptions.Children.Add(new TextBlock
                    {
                        Text = "Speech preparation is not available in this setup. You can continue without it.",
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    });
                }
                foreach (var choice in speechChoices)
                {
                    choice.Selected = choice.CanPrepare && speechSelections.GetValueOrDefault(choice.Identity, true);
                    Control title;
                    if (choice.CanPrepare)
                    {
                        var option = new CheckBox { Content = SpeechOfferLabel, IsChecked = choice.Selected };
                        option.IsCheckedChanged += (_, _) =>
                        {
                            choice.Selected = option.IsChecked == true;
                            speechSelections[choice.Identity] = choice.Selected;
                        };
                        title = option;
                    }
                    else { title = new TextBlock { Text = "Speech data for Kora", FontWeight = Avalonia.Media.FontWeight.SemiBold }; }
                    AddSpeechOffer(title, choice.CanPrepare
                            ? SpeechSummary(choice.Component, choice.Readiness.Storage?.Verified == true)
                            : "Existing speech data needs recovery and will not be changed by setup. "
                                + "Continue without it, then review Listen for \"Kora\" in Settings > Speech & audio.",
                        choice.Disclosure + " " + choice.Readiness.Description, choice.Selected);
                }
            }
        }
        catch (OperationCanceledException) when (optionalCancellation.IsCancellationRequested)
        {
            // Closing setup cancels read-only work; it never approves preparation.
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            speechChoices = [];
            SpeechComponentOptions.Children.Clear();
            SpeechComponentOptions.Children.Add(new TextBlock
            {
                Text = "Kora couldn't check its speech data. Choose Check dependencies again, or continue without it "
                    + "and review Listen for \"Kora\" in Settings > Speech & audio later.",
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            });
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            session.Fail(exception.HResult);
        }
        finally
        {
            checkingPreflight = false;
            if (closed) { optionalCancellation.Dispose(); }
            else if (closeRequested) { Close(); }
            else { Refresh(); }
        }
    }

    private void ShowPreviewSpeechOffer()
    {
        var component = HandsFreeSetupCatalogue.Component;
        SpeechComponentOptions.Children.Clear();
        AddSpeechOffer(new CheckBox { Content = SpeechOfferLabel, IsChecked = true },
            "Sample only; no files are checked or downloaded. " + SpeechSummary(component, verified: false),
            $"Sample disclosure. Licence: {component.Licence} ({component.LicenceSource}). "
                + $"Sources: {string.Join(", ", component.Assets.Select(asset => asset.Source.AbsoluteUri))}. "
                + $"Download: {component.DownloadBytes:N0} bytes; staging: {component.StagingBytes:N0} bytes; "
                + $"installed: {component.InstalledBytes:N0} bytes.", expanded: true);
    }

    private static string SpeechSummary(SpeechComponentDefinition component, bool verified)
    {
        var acquisition = verified
            ? "Setup checks the existing speech data again without downloading it."
            : $"Downloads {(component.DownloadBytes < 1_000_000 ? $"{component.DownloadBytes:N0} bytes"
                : $"about {component.DownloadBytes / 1_000_000d:0.##} MB")} from "
                + string.Join(", ", component.Assets.Select(asset => asset.Source.Host).Distinct(StringComparer.Ordinal))
                + " after Kora is installed.";
        return acquisition + " Stored privately for this Windows user. "
            + "This does not turn on the microphone or automatic listening. "
            + "Clear this option to skip; you can prepare the data later with Listen for \"Kora\" in Settings > Speech & audio.";
    }

    private void AddSpeechOffer(Control title, string summary, string disclosure, bool expanded)
    {
        var details = new Border
        {
            Child = new TextBlock { Text = disclosure, TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 12 },
            Margin = new Avalonia.Thickness(12, 8),
        };
        var toggle = new ToggleButton
        {
            Content = "Details", IsChecked = expanded, FontSize = 12,
            Padding = new Avalonia.Thickness(8, 3), MinHeight = 24,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
        };
        Avalonia.Automation.AutomationProperties.SetName(toggle, "Kora speech data details");
        WireDetails(toggle, details);
        details.IsVisible = expanded;
        toggle.Content = expanded ? "Hide details" : "Details";
        if (title is CheckBox option) { ExpandSelectedOption(option, toggle); }
        var heading = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        heading.Children.Add(title);
        Grid.SetColumn(toggle, 1);
        heading.Children.Add(toggle);
        SpeechComponentOptions.Children.Add(heading);
        SpeechComponentOptions.Children.Add(new TextBlock
        {
            Text = summary, TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 12,
        });
        SpeechComponentOptions.Children.Add(details);
    }

    private void OnPreflightChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (!closed) { Refresh(); }
    }

    private void SelectScope(InstallScope scope, bool? isChecked)
    {
        if (isChecked == true && session.CanChooseScope && session.Scope != scope)
        {
            session.SelectScope(scope);
        }
    }

    [SuppressMessage("Usage", "VSTHRD100",
        Justification = "INotifyPropertyChanged requires void; optional preparation failures route to the logged setup failure state.")]
    private async void OnSessionChanged(object? sender, PropertyChangedEventArgs args)
    {
        Refresh();
        if (session.CanStart && !preflight.IsComplete && !checkingPreflight)
        {
            OnCheckDependencies(sender, args);
        }
        if (session.CanCancelOptional && !preparingOptional)
        {
            preparingOptional = true;
            try
            {
                await session.PrepareOptionalAsync(optionalCancellation.Token);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                session.Fail(exception.HResult);
            }
        }
    }

    private void Refresh()
    {
        ActionHeading.Text = presentation.Heading;
        ScopeOptions.IsVisible = presentation.ShowScopeChoice;
        ScopeDescription.IsVisible = presentation.ShowScopeDescription;
        ScopeDescription.Text = presentation.ScopeDescription;
        StartupPanel.IsVisible = presentation.ShowConfiguration;
        RuntimePanel.IsVisible = presentation.ShowConfiguration;
        OptionalPanel.IsVisible = presentation.ShowConfiguration;
        SpeechComponentOptions.IsEnabled = !closeRequested && session.CanStart && !checkingPreflight;
        ConsentLabel.Text = presentation.ConsentText;
        ConsentLabel.IsVisible = presentation.ShowAction;
        ActionButton.IsVisible = presentation.ShowAction;
        RetryDetectionButton.IsVisible = presentation.ShowDependencyRetry;
        LaunchOption.IsVisible = session.CanOfferLaunch;
        LaunchOption.IsEnabled = !closeRequested && session.CanLaunchOnClose;
        if (session.CanOfferLaunch && !session.CanLaunchOnClose) { LaunchOption.IsChecked = false; }
        StatusLabel.Text = closeRequested ? "Cancelling dependency checks before closing setup..."
            : preview ? "Visual preview only. Package operations are disabled."
            : session.CanStart && presentation.ShowConfiguration && !preflight.IsComplete
                ? "Checking optional dependencies without installing, starting services, downloading or running inference..."
            : session.CanStart ? presentation.ReadyStatus : session.Status;
        SetupProgress.Value = session.Progress;
        SetupProgress.IsIndeterminate = session.Phase is SetupPhase.Detecting or SetupPhase.StoppingHost or SetupPhase.Planning or SetupPhase.PreparingOptional
            || (session.CanStart && presentation.ShowConfiguration && preflight.IsChecking);
        ActionButton.Content = PrimaryAction.ToString();
        var startup = preflight.Result.StartupFor(session.Scope);
        if (startupScope != session.Scope || !ReferenceEquals(startupSnapshot, startup))
        {
            startupScope = session.Scope;
            startupSnapshot = startup;
            StartupOption.IsChecked = startup.DefaultEnabled;
        }
        StartupOption.Content = session.Scope == InstallScope.CurrentUser
            ? "Start Kora when I sign in" : "Start Kora when any user signs in";
        StartupOption.IsEnabled = !closeRequested && session.CanStart && preflight.IsComplete && startup.CanConfigure;
        StartupStatus.IsVisible = !startup.CanConfigure;
        StartupStatus.Text = startup.Detail;
        ActionButton.IsEnabled = !preview && !closeRequested && !checkingPreflight && presentation.ShowAction && session.CanStart &&
            (PrimaryAction == SetupAction.Uninstall || (preflight.IsComplete && startup.CanProceed));
        RepairButton.IsVisible = presentation.CanSwitchAction;
        RepairButton.Content = presentation.AlternateAction == SetupAction.Repair ? "Switch to repair" : "Switch to uninstall";
        RepairButton.IsEnabled = !closeRequested && presentation.CanSwitchAction;
        RetryDetectionButton.IsEnabled = !closeRequested && !checkingPreflight && session.CanStart && !preflight.IsChecking;
        DotNetStatus.Text = $".NET: {session.DotNetRuntime.Summary}";
        VCStatus.Text = $"Visual C++: {session.VCRuntime.Summary}";
        RuntimeDetails.Text = $"{session.DotNetRuntime.Display}\n{session.VCRuntime.Display}";
        WingetStatus.Text = $"Windows Package Manager: {preflight.Result.Winget.Display}";
        CurrentUserScope.IsChecked = session.Scope == InstallScope.CurrentUser;
        AllUsersScope.IsChecked = session.Scope == InstallScope.AllUsers;
        CurrentUserScope.IsEnabled = !closeRequested && session.CanChooseScope;
        AllUsersScope.IsEnabled = !closeRequested && session.CanChooseScope;
        UpdateOption(PowerShellOption, PowerShellAvailable, PowerShellStatus, PowerShellDetail, "PowerShell 7",
            preflight.Result.PowerShellPreparation, preflight.Result.PowerShell.State == InstallerDependencyState.UpdateRequired
                ? "Update PowerShell 7 (7.4+)" : "Install PowerShell 7 (7.4+)");
        UpdateOption(InferenceOption, InferenceAvailable, InferenceStatus, InferenceDetail, "Local inference",
            preflight.Result.OllamaPreparation, preflight.Result.Ollama.State switch
            {
                InstallerDependencyState.Detected => "Verify existing Ollama and pinned qwen3:1.7b",
                InstallerDependencyState.NotRunning => "Start existing Ollama; prepare/verify qwen3:1.7b",
                InstallerDependencyState.NeedsPreparation => "Download/verify qwen3:1.7b (reuse Ollama)",
                _ => "Install Ollama and pinned qwen3:1.7b",
            });
        UpdateOption(KokoroOption, KokoroAvailable, KokoroStatus, KokoroDetail, "Kokoro neural speech",
            preflight.Result.Kokoro, preflight.Result.Kokoro.State switch
            {
                InstallerDependencyState.Detected => "Verify existing Kokoro model and voices",
                InstallerDependencyState.NeedsPreparation => "Repair/prepare Kokoro model and all voices",
                _ => "Install Kokoro model and all voice assets",
            });
        UpdateOption(CopilotOption, CopilotAvailable, CopilotStatus, CopilotDetail, "GitHub Copilot CLI",
            preflight.Result.CopilotPreparation, preflight.Result.Copilot.State == InstallerDependencyState.UpdateRequired
                ? "Update GitHub Copilot CLI" : "Install GitHub Copilot CLI");
        CloseButton.IsEnabled = !closeRequested && (session.CanClose ||
            ((session.CanCancelOptional || session.CanCancelShutdown) && !optionalCancellation.IsCancellationRequested));
        CloseButton.Content = session.CanCancelShutdown ? "Cancel shutdown wait"
            : session.CanCancelOptional ? "Cancel optional setup"
            : session.Phase is SetupPhase.Succeeded or SetupPhase.Failed or SetupPhase.Cancelled ? "Close" : "Cancel";
    }

    private static void WireDetails(ToggleButton disclosure, Control details)
    {
        disclosure.IsCheckedChanged += (_, _) =>
        {
            details.IsVisible = disclosure.IsChecked == true;
            disclosure.Content = details.IsVisible ? "Hide details" : "Details";
        };
    }

    private static void ExpandSelectedOption(CheckBox option, ToggleButton disclosure)
    {
        option.IsCheckedChanged += (_, _) => disclosure.IsChecked = option.IsChecked == true;
    }

    private void UpdateOption(CheckBox option, TextBlock available, TextBlock statusLabel, TextBlock detail,
        string name, InstallerDependencyStatus status, string action)
    {
        option.Content = status.State == InstallerDependencyState.Checking ? $"{name} (checking...)" : action;
        option.IsVisible = status.CanPrepare || status.State == InstallerDependencyState.Checking;
        option.IsEnabled = !closeRequested && session.CanStart && preflight.IsComplete && status.CanPrepare;
        if (!preflight.IsComplete || !status.CanPrepare) { option.IsChecked = false; }
        available.IsVisible = !option.IsVisible;
        available.Text = name;
        statusLabel.Text = status.State is InstallerDependencyState.Incompatible or InstallerDependencyState.Failed
            ? status.Display : status.Summary;
        detail.Text = status.Detail;
    }
}
