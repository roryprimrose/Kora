using System.ComponentModel;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.Platform;

using Kora.Application.Infrastructure;
using Kora.Application.ViewModels;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

using Microsoft.Extensions.Logging;

namespace Kora;

public sealed class SystemTrayController : IDisposable
{
    private static readonly TimeSpan NativeMenuDismissalDelay =
        TimeSpan.FromMilliseconds(50);

    private static readonly Uri IconUri = new("avares://Kora/Assets/Kora.ico");

    private readonly MainViewModel viewModel;
    private readonly NativeMenuItem showItem;
    private readonly NativeMenuItem settingsItem;
    private readonly NativeMenuItem exitItem;
    private readonly NativeMenuItem inputStatusItem;
    private readonly NativeMenu menu;
    private readonly Style defaultActionStyle;
    private readonly TrayIcon trayIcon;
    private readonly TrayIcons trayIcons;
    private readonly ILogger<SystemTrayController> logger;
    private readonly TimeProvider timeProvider;
    private bool disposed;
    private readonly NativeMenuItem? customizationsItem;
    private SettingsFeedbackActions? inputStatusFeedback;
    private long inputStatusRevision;
    private readonly List<(CancellationTokenSource Cancellation, TaskCompletionSource Completion)> inputFeedbackPending = [];
#pragma warning disable VSTHRD003 // Observe only the exact native operations retained by this owner.
    public Task WhenIdleAsync() => Task.WhenAll(inputFeedbackPending.Select(attempt => attempt.Completion.Task));
#pragma warning restore VSTHRD003

    public SystemTrayController(
        MainViewModel viewModel,
        ILogger<SystemTrayController> logger,
        Action? inspectEvidence = null,
        Action? inspectSessions = null,
        Action? newRequest = null,
        Action? manageCustomizations = null,
        TimeProvider? timeProvider = null)
    {
        this.viewModel = viewModel;
        this.logger = logger;
        this.timeProvider = timeProvider ?? TimeProvider.System;

        showItem = new NativeMenuItem();
        showItem.Click += (_, _) => ShowWindow();

        settingsItem = new NativeMenuItem();
        settingsItem.Click += (_, _) => RunAfterNativeMenuCloses(viewModel.ShowSettings);

        exitItem = new NativeMenuItem();
        exitItem.Click += (_, _) => RunRecoveryAction(() => viewModel.ExitAsync());

        menu = new NativeMenu();
        inputStatusItem = new NativeMenuItem { IsEnabled = false };
        inputStatusItem.Click += OnInputStatusClicked;
        menu.Add(inputStatusItem);
        menu.Add(showItem);
        var activityItem = new NativeMenuItem("Submitted activity");
        activityItem.Click += (_, _) => RunAfterNativeMenuCloses(viewModel.ShowSubmittedWorkActivity);
        menu.Add(activityItem);
        if (newRequest is not null)
        {
            var newRequestItem = new NativeMenuItem("New request");
            newRequestItem.Click += (_, _) => RunAfterNativeMenuCloses(newRequest);
            menu.Add(newRequestItem);
        }
        if (inspectSessions is not null)
        {
            var sessionsItem = new NativeMenuItem("Sessions");
            sessionsItem.Click += (_, _) => RunAfterNativeMenuCloses(inspectSessions);
            menu.Add(sessionsItem);
        }
        if (manageCustomizations is not null)
        {
            customizationsItem = new NativeMenuItem($"{viewModel.AssistantName} Customizations");
            customizationsItem.Click += (_, _) => RunAfterNativeMenuCloses(manageCustomizations);
            menu.Add(customizationsItem);
        }
        menu.Add(new NativeMenuItemSeparator());
        var disableListening = new NativeMenuItem("Disable listening");
        disableListening.Click += (_, _) => RunRecoveryAction(viewModel.DisableListeningFromTrayAsync);
        menu.Add(disableListening);
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(settingsItem);
        var help = new NativeMenu();
        var documentationItem = new NativeMenuItem("Documentation");
        documentationItem.Click += (_, _) => RunAfterNativeMenuCloses(viewModel.ShowDocumentation);
        help.Add(documentationItem);
        if (inspectEvidence is not null)
        {
            var evidenceItem = new NativeMenuItem("Evidence & diagnostics");
            evidenceItem.Click += (_, _) => RunAfterNativeMenuCloses(inspectEvidence);
            help.Add(evidenceItem);
        }
        menu.Add(new NativeMenuItem("Help") { Menu = help });
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(exitItem);

        using var iconStream = AssetLoader.Open(IconUri);
        trayIcon = new TrayIcon
        {
            Icon = new WindowIcon(iconStream),
            IsVisible = true,
            Menu = menu,
        };
        trayIcons = [trayIcon];
        var application = Avalonia.Application.Current
            ?? throw new InvalidOperationException("The Avalonia application is unavailable.");
        defaultActionStyle = new Style(selector => selector.Is<MenuItem>()
            .PropertyEquals(StyledElement.DataContextProperty, showItem))
        {
            Setters = { new Setter(MenuItem.FontWeightProperty, FontWeight.Bold) },
        };
        application.Styles.Add(defaultActionStyle);
        TrayIcon.SetIcons(application, trayIcons);
        trayIcon.Clicked += OnTrayIconClicked;
        trayIcon.PropertyChanged += OnTrayPropertyChanged;

        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        UpdateIdentityText();
        UpdateToolTip();
        UpdateInputStatus();
        DesktopLog.Information(logger, "System tray controls initialized");
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        DesktopLog.Debug(logger, "Disposing system tray controls");
        viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        inputStatusItem.Click -= OnInputStatusClicked;
        inputStatusFeedback = null;
        inputStatusRevision++;
        foreach (var attempt in inputFeedbackPending.ToArray())
        {
            try { attempt.Cancellation.Cancel(); }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            { viewModel.LogSettingsFeedbackFailure(exception); }
        }
        trayIcon.Clicked -= OnTrayIconClicked;
        trayIcon.PropertyChanged -= OnTrayPropertyChanged;
        if (Avalonia.Application.Current is { } application)
        {
            TrayIcon.SetIcons(application, null);
            application.Styles.Remove(defaultActionStyle);
        }

        trayIcon.Dispose();
    }

    private void OnTrayIconClicked(object? sender, EventArgs eventArgs)
        => HandlePrimaryClick();

    internal void HandlePrimaryClick()
    {
        if (disposed) { return; }
        ShowWindow();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (disposed) { return; }
        if (string.Equals(
            eventArgs.PropertyName,
            nameof(MainViewModel.AssistantName),
            StringComparison.Ordinal))
        {
            UpdateIdentityText();
            UpdateToolTip();
        }
        else if (eventArgs.PropertyName is nameof(MainViewModel.ListeningStatus) or nameof(MainViewModel.IsListening)
            or nameof(MainViewModel.IsVoiceEnabled) or nameof(MainViewModel.HasVoiceConsent)
            or nameof(MainViewModel.MicrophoneTopologyRevision) or nameof(MainViewModel.SelectedMicrophone)
            or nameof(MainViewModel.IsBusy) or nameof(MainViewModel.IsRefreshingMicrophones)
            or nameof(MainViewModel.TrayInputStatus) or nameof(MainViewModel.TrayInputStatusFeedback))
        {
            UpdateToolTip();
            UpdateInputStatus();
        }
    }

    private void UpdateIdentityText()
    {
        showItem.Header = $"Show {viewModel.AssistantName}";
        settingsItem.Header = "Settings";
        exitItem.Header = $"Exit {viewModel.AssistantName}";
        if (customizationsItem is not null) { customizationsItem.Header = $"{viewModel.AssistantName} Customizations"; }
    }

    private void UpdateToolTip() =>
        trayIcon.ToolTipText = $"{viewModel.AssistantName} - {viewModel.TrayInputStatus}";

    private void UpdateInputStatus()
    {
        inputStatusRevision++;
        inputStatusFeedback = viewModel.TrayInputStatusFeedback;
        var action = inputStatusFeedback is { Actions.Count: > 0 } feedback ? feedback.Actions[0] : null;
        inputStatusItem.Header = action is null ? viewModel.TrayInputStatus
            : viewModel.TrayInputStatus + " - " + action.Label;
        inputStatusItem.IsEnabled = !disposed && trayIcon.IsVisible && action is not null && inputStatusFeedback?.IsCurrent == true;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Native click boundary joins the owned operation and reports all nonfatal failures.")]
    private async void OnInputStatusClicked(object? sender, EventArgs args)
    {
        var feedback = inputStatusFeedback;
        var action = feedback is { Actions.Count: > 0 } ? feedback.Actions[0] : null;
        var revision = inputStatusRevision;
        var admitted = !disposed && ReferenceEquals(sender, inputStatusItem) && inputStatusItem.IsEnabled
            && inputFeedbackPending.Count == 0 && trayIcon.IsVisible;
        var attempt = (Cancellation: new CancellationTokenSource(), Completion: new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        inputFeedbackPending.Add(attempt);
        inputStatusItem.IsEnabled = false;
        var ownedStarted = false;
        Exception? reportedException = null;
        bool Current() => admitted && !disposed && !attempt.Cancellation.IsCancellationRequested && trayIcon.IsVisible && revision == inputStatusRevision
            && ReferenceEquals(inputStatusFeedback, feedback) && feedback?.IsCurrent == true;
        void Report(Exception exception)
        {
            reportedException = exception;
            viewModel.LogSettingsFeedbackFailure(exception);
            if (Current()) { viewModel.ShowSettingsFeedbackFailure(); }
        }
        void Complete()
        {
            inputFeedbackPending.Remove(attempt);
            attempt.Cancellation.Dispose();
            attempt.Completion.TrySetResult();
            if (!disposed) { UpdateInputStatus(); }
        }
        async Task ExecuteOwnedAsync()
        {
            ownedStarted = true;
            try
            {
                await Task.Delay(NativeMenuDismissalDelay, timeProvider, attempt.Cancellation.Token);
                if (feedback is null || action is null || !Current())
                { throw new InvalidOperationException("The original tray input recovery is no longer current."); }
                await feedback.ExecuteAsync(viewModel, action, Current, attempt.Cancellation.Token);
            }
            catch (OperationCanceledException) when (attempt.Cancellation.IsCancellationRequested) { throw; }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            { Report(exception); throw; }
            finally { Complete(); }
        }
        try
        {
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
                () => viewModel.RunNativeSettingsFeedbackOperationAsync(ExecuteOwnedAsync));
        }
        catch (OperationCanceledException) when (ownedStarted) { }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { if (!ReferenceEquals(reportedException, exception)) { Report(exception); } }
        finally
        { if (!ownedStarted) { Complete(); } }
    }

    private void OnTrayPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == TrayIcon.IsVisibleProperty) { UpdateInputStatus(); }
    }

    private void RunRecoveryAction(Func<Task> action)
    {
        var command = new AsyncCommand(
            () => HostRequestRunner.RunAsync(RequestOrigin.LocalUi, action),
            exception => HostRequestRunner.Run(RequestOrigin.LocalUi, () => viewModel.ReportHostInteractionFailure(
                "That tray menu action didn't work. Check Settings and try again.")));
        RunAfterNativeMenuCloses(() => command.Execute(null));
    }

    private void ShowWindow()
    {
        HostRequestRunner.Run(RequestOrigin.LocalUi, () =>
        {
            DesktopLog.Debug(logger, "Main window was requested from the system tray");
            viewModel.ShowApplication();
        }, HostActivityLayer.Desktop, HostOperation.Presentation);
    }

    private void RunAfterNativeMenuCloses(Action action) =>
        RunAfterNativeMenuCloses(action, continuation => DispatcherTimer.RunOnce(
            () => { if (!disposed) { continuation(); } },
            NativeMenuDismissalDelay, DispatcherPriority.Input));

    internal static void RunAfterNativeMenuCloses(Action action, Action<Action> schedule)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(schedule);
        var begin = HostActivity.CaptureContinuation(HostActivityLayer.Desktop, HostOperation.Presentation,
            RequestOrigin.LocalUi);
        schedule(
            () =>
            {
                using var activity = begin();
                try
                {
                    action();
                    activity.Complete(HostOperationOutcome.Completed);
                }
                catch
                {
                    activity.Complete(HostOperationOutcome.Failed);
                    throw;
                }
            });
    }

}