using Avalonia.Controls;
using Avalonia.Interactivity;

using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

public sealed partial class ResponseWindow
{
    internal WorkbenchActivity ActiveActivity { get; private set; } = WorkbenchActivity.Sessions;
    private Action? openPermissionGrants;
    private Action? openEvidence;
    private Action? openLogs;
    private Action? openCustomizations;
    private Action? openAutomations;
    internal void BindAutomationNavigation(Action? open)
    {
        openAutomations = open;
        UpdateActivityNavigation();
    }
    internal void BindCustomizationNavigation(Action? open)
    {
        openCustomizations = open;
        UpdateActivityNavigation();
    }

    internal void ShowLocationEditor(ContentLocationsView editor, bool show)
    {
        if (show)
        {
            Grid.SetRowSpan(editor, WindowSurface.RowDefinitions.Count);
            WindowSurface.Children.Add(editor);
        }
        else { WindowSurface.Children.Remove(editor); }
        WorkbenchCaption.IsEnabled = ResponseViewport.IsEnabled = !show;
    }
    internal void BindEvidenceNavigation(Action? open, Action? logs = null)
    {
        openEvidence = open;
        openLogs = logs;
        UpdateActivityNavigation();
    }
    internal void BindPermissionNavigation(Action? open)
    {
        openPermissionGrants = open;
        UpdateActivityNavigation();
    }

    internal Control? PresentedHostedView { get; private set; }

    internal void ShowHostedView(WorkbenchActivity activity, Control view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (!Enum.IsDefined(activity)) { throw new ArgumentOutOfRangeException(nameof(activity)); }
        if (sessionWindowClosed || !viewModel.CanRevealPrivatePresentation)
        { throw new InvalidOperationException("The original owning workbench presentation is unavailable."); }
        if (IsExpanded && IsVisible && ReferenceEquals(PresentedHostedView, view))
        {
            ActiveActivity = activity;
            UpdateActivityNavigation();
            RestoreMinimizedState();
            view.IsVisible = true;
            Activate();
            UpdateLayout();
            return;
        }
        // Presenting the view before a hidden window is shown avoids laying out and showing the compact chat first.
        ShowWorkbench(expanded: true, activate: true, preservePresentation: false,
            present: () => PresentHostedView(activity, view), openChat: activity != WorkbenchActivity.Automations);
        if (sessionWindowClosed || !IsExpanded || !IsVisible || !viewModel.CanRevealPrivatePresentation)
        { throw new InvalidOperationException("The requested workbench view could not be presented."); }
        UpdateLayout();
    }

    private void PresentHostedView(WorkbenchActivity activity, Control view)
    {
        SessionWorkspace.HideDetails();
        SessionWorkspace.IsVisible = false;
        if (view is IRetainedWorkbenchView)
        {
            if (!RetainedHostedViews.Children.Contains(view)) { RetainedHostedViews.Children.Add(view); }
        }
        else
        {
            HostedViewContent.Content = view;
            HostedViewContent.IsVisible = true;
        }
        PresentedHostedView = view;
        view.IsVisible = true;
        ActiveActivity = activity;
        sessionPresentationEpoch++;
        TrackHostedDetails(view);
        UpdateActivityNavigation();
    }

    internal void RemoveHostedView(Control view)
    {
        var presented = ReferenceEquals(PresentedHostedView, view);
        if (presented) { ClearHostedView(); }
        if (view is IRetainedWorkbenchView && RetainedHostedViews.Children.Remove(view)) { view.IsVisible = false; }
        if (!presented) { return; }
        if (!sessionWindowClosed && IsExpanded && viewModel.CanRevealPrivatePresentation)
        { SessionWorkspace.IsVisible = true; }
        else if (!sessionWindowClosed && !viewModel.CanRevealPrivatePresentation) { HideResponse(); }
    }

    private void ClearHostedView()
    {
        if (PresentedHostedView is { } previous)
        {
            // Hiding the view retires its presentation; retained views stay attached so returning avoids a full restyle.
            previous.IsVisible = false;
            if (ReferenceEquals(HostedViewContent.Content, previous)) { HostedViewContent.Content = null; }
        }
        PresentedHostedView = null;
        TrackHostedDetails(null);
        HostedViewContent.IsVisible = false;
        ActiveActivity = WorkbenchActivity.Sessions;
        UpdateActivityNavigation();
    }

    private void UpdateActivityNavigation()
    {
        WorkbenchActivities.IsVisible = IsExpanded;
        SessionsActivity.IsEnabled = ActiveActivity != WorkbenchActivity.Sessions;
        AutomationsActivity.IsEnabled = openAutomations is not null && ActiveActivity != WorkbenchActivity.Automations;
        SettingsActivity.IsEnabled = ActiveActivity != WorkbenchActivity.Settings;
        HelpActivity.IsEnabled = ActiveActivity != WorkbenchActivity.Help;
        PermissionsActivity.IsEnabled = openPermissionGrants is not null && ActiveActivity != WorkbenchActivity.Permissions;
        AuditActivity.IsEnabled = openEvidence is not null && ActiveActivity != WorkbenchActivity.Audit;
        LogsActivity.IsEnabled = openLogs is not null && ActiveActivity != WorkbenchActivity.Logs;
        CustomizationsActivity.IsEnabled = openCustomizations is not null && ActiveActivity != WorkbenchActivity.Customizations;
        var (rail, icon, title, subtitle) = ActiveActivity switch
        {
            WorkbenchActivity.Sessions => (SessionsActivity, SessionsIcon, "Sessions", "Start or continue a conversation."),
            WorkbenchActivity.Automations => (AutomationsActivity, AutomationsIcon, "Automations", "Schedule a prompt to run in a new session."),
            WorkbenchActivity.Attachments => (SessionsActivity, SessionsIcon, "Attachments", "Find attachment details across sessions."),
            WorkbenchActivity.Permissions => (PermissionsActivity, PermissionsIcon, "Permissions", "Saved permissions apply across conversations on this device."),
            WorkbenchActivity.Audit => (AuditActivity, AuditIcon, "Audit", "Requests, decisions and recorded outcomes."),
            WorkbenchActivity.Logs => (LogsActivity, LogsIcon, "Logs", "App events, warnings and errors."),
            WorkbenchActivity.Customizations => (CustomizationsActivity, CustomizationsIcon, "Customizations", "Manage tools, skills, agents and instructions."),
            WorkbenchActivity.SharedSkills => (CustomizationsActivity, CustomizationsIcon, "Shared skills", "Review instructions from shared folders."),
            WorkbenchActivity.AgentEditor => (CustomizationsActivity, CustomizationsIcon, "Agent profile", "Edit a local agent's instructions."),
            WorkbenchActivity.SkillEditor => (CustomizationsActivity, CustomizationsIcon, "Skill editor", "Write and review a local skill."),
            WorkbenchActivity.ObservationEditor => (CustomizationsActivity, CustomizationsIcon, "Observation workflow", "Arrange and review the steps to run."),
            WorkbenchActivity.Settings => (SettingsActivity, SettingsIcon, "Settings", "Choose how the app looks and works."),
            WorkbenchActivity.Help => (HelpActivity, HelpIcon, "Documentation", $"{viewModel.AssistantName} user guide"),
            _ => throw new InvalidOperationException("The workbench activity has no navigation destination."),
        };
        SessionsActivity.Classes.Set(ActiveActivityClass, rail == SessionsActivity);
        AutomationsActivity.Classes.Set(ActiveActivityClass, rail == AutomationsActivity);
        PermissionsActivity.Classes.Set(ActiveActivityClass, rail == PermissionsActivity);
        AuditActivity.Classes.Set(ActiveActivityClass, rail == AuditActivity);
        LogsActivity.Classes.Set(ActiveActivityClass, rail == LogsActivity);
        CustomizationsActivity.Classes.Set(ActiveActivityClass, rail == CustomizationsActivity);
        HelpActivity.Classes.Set(ActiveActivityClass, rail == HelpActivity);
        SettingsActivity.Classes.Set(ActiveActivityClass, rail == SettingsActivity);

        // The guide owns its live assistant-name binding and standalone branding.
        PaneHeader.Classes.Set("permissions", ActiveActivity == WorkbenchActivity.Permissions);
        PaneHeader.IsVisible = IsExpanded && PresentedHostedView is not DocumentationView;
        if (PresentedHostedView is DocumentationView guide)
        {
            guide.GuideHeader.SetIcon(icon.Data);
            return;
        }
        PaneHeader.SetIcon(icon.Data);
        PaneHeader.Heading = title;
        PaneHeader.Subtitle = PresentedHostedView is EvidenceView { DataContext: EvidenceViewModel { IsLinked: false } evidence }
            ? evidence.DestinationDescription : subtitle;
    }

    private const string ActiveActivityClass = "active";

    private void OnSessionsActivity(object? sender, RoutedEventArgs args) =>
        HostRequestRunner.Run(RequestOrigin.LocalUi, viewModel.ShowSessions,
            HostActivityLayer.Desktop, HostOperation.Presentation);
    private void OnAutomationsActivity(object? sender, RoutedEventArgs args)
    {
        if (sessionWindowClosed || !viewModel.CanRevealPrivatePresentation || !AutomationsActivity.IsEnabled) { return; }
        HostRequestRunner.Run(RequestOrigin.LocalUi, () =>
            (openAutomations ?? throw new InvalidOperationException("Automations navigation is not bound."))(),
            HostActivityLayer.Desktop, HostOperation.Presentation);
    }
    private void OnSettingsActivity(object? sender, RoutedEventArgs args) =>
        HostRequestRunner.Run(RequestOrigin.LocalUi, viewModel.ShowSettings,
            HostActivityLayer.Desktop, HostOperation.Presentation);
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Native click boundary joins the owned operation and reports all nonfatal failures.")]
    private async void OnMicrophoneWarning(object? sender, RoutedEventArgs args)
    {
        Exception? reported = null;
        try
        {
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => viewModel.RunNativeSettingsFeedbackOperationAsync(async () =>
            {
                NativeViewLifetime? native = null;
                Func<bool> current = () => false;
                try
                {
                    if (sender is not Control control)
                    { throw new InvalidOperationException("The microphone recovery click has no original native control."); }
                    native = new NativeViewLifetime(control, this, () => viewModel.CanRevealPrivatePresentation);
                    var active = native.IsActive && native.IsPresented;
                    var presented = native.Capture();
                    var revision = sessionPresentationEpoch;
                    var topology = viewModel.MicrophoneTopologyRevision;
                    var microphone = viewModel.SelectedMicrophone;
                    var action = new ResponseAction(ResponseActionKind.OpenSettings, "Choose a microphone", "settings.speech-audio.input.device");
                    current = () => active && presented() && !sessionWindowClosed && revision == sessionPresentationEpoch
                        && topology == viewModel.MicrophoneTopologyRevision && microphone == viewModel.SelectedMicrophone
                        && viewModel.IsMicrophoneUnavailable;
                    var feedback = new SettingsFeedbackActions([action], current);
                    await feedback.ExecuteAsync(viewModel, action, current);
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    viewModel.LogSettingsFeedbackFailure(exception);
                    reported = exception;
                    if (current()) { viewModel.ShowSettingsFeedbackFailure(); }
                    throw;
                }
                finally { native?.Dispose(); }
            }));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (!ReferenceEquals(exception, reported))
            {
                viewModel.LogSettingsFeedbackFailure(exception);
            }
        }
    }
    private void OnHelpActivity(object? sender, RoutedEventArgs args) =>
        HostRequestRunner.Run(RequestOrigin.LocalUi, viewModel.ShowDocumentation,
            HostActivityLayer.Desktop, HostOperation.Presentation);
    private void OnPermissionsActivity(object? sender, RoutedEventArgs args) =>
        HostRequestRunner.Run(RequestOrigin.LocalUi, () =>
            (openPermissionGrants ?? throw new InvalidOperationException("Permission grants navigation is not bound."))(),
            HostActivityLayer.Desktop, HostOperation.Presentation);
    private void OnAuditActivity(object? sender, RoutedEventArgs args) =>
        HostRequestRunner.Run(RequestOrigin.LocalUi, () =>
            (openEvidence ?? throw new InvalidOperationException("Audit/evidence navigation is not bound."))(),
            HostActivityLayer.Desktop, HostOperation.Presentation);
    private void OnLogsActivity(object? sender, RoutedEventArgs args) =>
        HostRequestRunner.Run(RequestOrigin.LocalUi, () =>
            (openLogs ?? throw new InvalidOperationException("Logs navigation is not bound."))(),
            HostActivityLayer.Desktop, HostOperation.Presentation);
    private void OnCustomizationsActivity(object? sender, RoutedEventArgs args) =>
        HostRequestRunner.Run(RequestOrigin.LocalUi, () =>
            (openCustomizations ?? throw new InvalidOperationException("Customization navigation is not bound."))(),
            HostActivityLayer.Desktop, HostOperation.Presentation);
}
