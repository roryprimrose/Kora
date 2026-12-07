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
    private Action? openCustomizations;
    private Action? openWork;
    internal void BindWorkNavigation(Action? open)
    {
        openWork = open;
        UpdateActivityNavigation();
    }
    internal void BindCustomizationNavigation(Action? open)
    {
        openCustomizations = open;
        UpdateActivityNavigation();
    }
    internal void BindEvidenceNavigation(Action? open)
    {
        openEvidence = open;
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
            RestoreMinimizedState();
            view.IsVisible = true;
            Activate();
            UpdateLayout();
            return;
        }
        // Presenting the view before a hidden window is shown avoids laying out and showing the compact chat first.
        ShowWorkbench(expanded: true, activate: true, preservePresentation: false, present: () => PresentHostedView(activity, view));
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
        HostedViewContent.IsVisible = false;
        ActiveActivity = WorkbenchActivity.Sessions;
        UpdateActivityNavigation();
    }

    private void UpdateActivityNavigation()
    {
        WorkbenchActivities.IsVisible = IsExpanded;
        SessionsActivity.IsEnabled = ActiveActivity != WorkbenchActivity.Sessions;
        SettingsActivity.IsEnabled = ActiveActivity != WorkbenchActivity.Settings;
        HelpActivity.IsEnabled = ActiveActivity != WorkbenchActivity.Help;
        PermissionsActivity.IsEnabled = openPermissionGrants is not null && ActiveActivity != WorkbenchActivity.Permissions;
        AuditActivity.IsEnabled = openEvidence is not null && ActiveActivity != WorkbenchActivity.Audit;
        CustomizationsActivity.IsEnabled = openCustomizations is not null && ActiveActivity != WorkbenchActivity.Customizations;
        WorkActivity.IsEnabled = openWork is not null && ActiveActivity != WorkbenchActivity.Work;
        SessionsActivity.Classes.Set(ActiveActivityClass, ActiveActivity is WorkbenchActivity.Sessions
            or WorkbenchActivity.SessionManagement or WorkbenchActivity.NewRequest or WorkbenchActivity.Attachments);
        WorkActivity.Classes.Set(ActiveActivityClass, ActiveActivity is WorkbenchActivity.Work);
        PermissionsActivity.Classes.Set(ActiveActivityClass, ActiveActivity is WorkbenchActivity.Permissions);
        AuditActivity.Classes.Set(ActiveActivityClass, ActiveActivity is WorkbenchActivity.Audit);
        CustomizationsActivity.Classes.Set(ActiveActivityClass, ActiveActivity is WorkbenchActivity.Customizations
            or WorkbenchActivity.SharedSkills or WorkbenchActivity.AgentEditor
            or WorkbenchActivity.SkillEditor or WorkbenchActivity.ObservationEditor);
        HelpActivity.Classes.Set(ActiveActivityClass, ActiveActivity is WorkbenchActivity.Help);
        SettingsActivity.Classes.Set(ActiveActivityClass, ActiveActivity is WorkbenchActivity.Settings);
    }

    private const string ActiveActivityClass = "active";

    private void OnSessionsActivity(object? sender, RoutedEventArgs args) =>
        HostRequestRunner.Run(RequestOrigin.LocalUi, viewModel.ShowSessions,
            HostActivityLayer.Desktop, HostOperation.Presentation);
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
    private void OnCustomizationsActivity(object? sender, RoutedEventArgs args) =>
        HostRequestRunner.Run(RequestOrigin.LocalUi, () =>
            (openCustomizations ?? throw new InvalidOperationException("Customization navigation is not bound."))(),
            HostActivityLayer.Desktop, HostOperation.Presentation);
    private void OnWorkActivity(object? sender, RoutedEventArgs args) =>
        HostRequestRunner.Run(RequestOrigin.LocalUi, () =>
            (openWork ?? throw new InvalidOperationException("Work overview navigation is not bound."))(),
            HostActivityLayer.Desktop, HostOperation.Presentation);
}
