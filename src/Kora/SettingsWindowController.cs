using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

using Kora.Application.ViewModels;
using Kora.Application.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Application.Presentation;
using Kora.Application.Voice;
using Kora.Windows.Dependencies;

using Microsoft.Extensions.Logging;

namespace Kora;

public sealed class SettingsWindowController : IDisposable, ISettingsSectionNavigation
{
    private readonly MainViewModel viewModel;
    private readonly ILogger<SettingsWindowController> logger;
    private readonly SpeechCaptionWindowController? captionDisplay;
    private SettingsWindow? window;
    private SettingsView? view;
    private Func<Window>? getWorkbench;
    private Action<SettingsView>? presentWorkbench;
    private bool disposed;
    private int nativeVisible;
    private long nativeVisibilityRevision;
    private long navigationLifetimeRevision;

    private Kora.Windows.Skills.RuntimeSetup.WindowsBundledRuntimeSetup? skillRuntimeSetup;
    private Func<long>? skillRuntimeOwnership;

    internal void BindSkillRuntimeSetup(Kora.Windows.Skills.RuntimeSetup.WindowsBundledRuntimeSetup setup, Func<long> ownershipRevision)
    {
        skillRuntimeSetup = setup;
        skillRuntimeOwnership = ownershipRevision;
        if (view is not null) { view.BindSkillRuntimeSetup(setup, ownershipRevision); }
    }

    internal void BindWorkbench(Func<Window> owner, Action<SettingsView> present)
    {
        getWorkbench = owner;
        presentWorkbench = present;
    }

    internal Kora.Application.Maintenance.MaintenanceViewModel? Maintenance { get; set; }

    /// <summary>The current Settings view, if one exists; callers check its presentation before using it.</summary>
    internal SettingsView? CurrentView => disposed ? null : view;

    public SettingsWindowController(
        MainViewModel viewModel,
        ILogger<SettingsWindowController> logger,
        SpeechCaptionWindowController? captionDisplay = null)
    {
        this.viewModel = viewModel;
        this.logger = logger;
        this.captionDisplay = captionDisplay;
        viewModel.SettingsRequested += OnSettingsRequested;
        viewModel.ReadinessRequested += OnReadinessRequested;
        viewModel.VoiceRecoveryRequested += OnVoiceRecoveryRequested;
        viewModel.BindSettingsSectionNavigation(this);
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        viewModel.BindSettingsSectionNavigation(null);
        BindNativeLifetime(false);
        DesktopLog.Debug(logger, "Disposing the settings window controller");
        viewModel.SettingsRequested -= OnSettingsRequested;
        viewModel.ReadinessRequested -= OnReadinessRequested;
        viewModel.VoiceRecoveryRequested -= OnVoiceRecoveryRequested;
        if (view is not null)
        {
            view.PresentationChanged -= OnViewPresentationChanged;
            view.Closed -= OnViewClosed;
            view.HotReloaded -= OnViewHotReloaded;
            if (view.Owner is ResponseWindow workbench) { workbench.RemoveHostedView(view); }
            view.Dispose();
            view = null;
        }
        if (window is not null)
        {
            window.PropertyChanged -= OnWindowPropertyChanged;
            window.Closed -= OnWindowClosed;
            window.Close();
            window = null;
        }
    }

    private void OnSettingsRequested(object? sender, EventArgs eventArgs)
    {
        if (disposed || !viewModel.CanRevealPrivatePresentation)
        {
            return;
        }

        PresentRequestedSettings();
    }

    private void PresentRequestedSettings(Action<SettingsView>? select = null)
    {
        // Explicit requests retire earlier navigation; admitted navigation can still create its first presentation.
        Interlocked.Increment(ref navigationLifetimeRevision);
        try
        {
            var target = OpenWindow(() => !disposed && viewModel.CanRevealPrivatePresentation);
            select?.Invoke(target);
        }
        catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException
            or IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (view is { } target) { HideSettings(target); }
            DesktopLog.Error(logger, exception, "Opening the native Settings view");
            viewModel.ReportUnavailable("Settings can't open right now.", "Nothing was changed. Try again in a moment.");
        }
    }

    public Func<bool> CaptureLifetime()
    {
        var revision = Volatile.Read(ref navigationLifetimeRevision);
        return () => !disposed && Volatile.Read(ref navigationLifetimeRevision) == revision;
    }

    public void Navigate(SettingsSection section, Func<bool> admitted)
    {
        ArgumentNullException.ThrowIfNull(admitted);
        if (!Enum.IsDefined(section)) { throw new ArgumentOutOfRangeException(nameof(section)); }
        var target = OpenWindow(admitted);
        if (!admitted())
        {
            HideSettings(target);
            throw new InvalidOperationException("Settings navigation was revoked before tab selection.");
        }

        target.ShowSection(section);
        if (!admitted())
        {
            HideSettings(target);
            throw new InvalidOperationException("Settings navigation was revoked during tab selection.");
        }
    }

    /// <summary>Shows the built-in skills' PowerShell setup in Readiness. True only when its card is shown and still admitted.</summary>
    internal bool TryShowSkillRuntimeSetup(Func<bool> admitted)
    {
        ArgumentNullException.ThrowIfNull(admitted);
        if (skillRuntimeSetup is null) { return false; }
        try
        {
            var target = OpenWindow(admitted);
            target.ShowReadiness();
            return admitted() && ReferenceEquals(view, target) && target.SkillRuntimeSetup is { IsEffectivelyVisible: true };
        }
        catch (InvalidOperationException) { return false; }
    }

    public void ShowFilter(string query, Func<bool> admitted)
    {
        ArgumentNullException.ThrowIfNull(admitted);
        if (!Kora.Core.Tools.SettingsNavigationTool.IsValidQuery(query))
        { throw new ArgumentException("Invalid settings search filter.", nameof(query)); }
        var target = OpenWindow(admitted);
        if (!admitted())
        {
            HideSettings(target);
            throw new InvalidOperationException("Settings search was revoked before filtering.");
        }
        target.ShowFilter(query);
        if (!admitted())
        {
            HideSettings(target);
            throw new InvalidOperationException("Settings search was revoked during filtering.");
        }
    }

    internal void ShowPresence(Func<bool> admitted)
    {
        var target = OpenWindow(admitted);
        target.ShowPresence(admitted);
    }

    internal bool HasSetting(string id) => !disposed && viewModel.CanRevealPrivatePresentation
        && GetOrCreateView().HasSetting(id);

    private SettingsView GetOrCreateView()
    {
        if (view is null)
        {
            if (getWorkbench is not null)
            {
                view = new SettingsView(viewModel, getWorkbench(), captionDisplay);
                ConfigureView(view);
            }
            else
            {
                window = CreateWindow();
                view = window.View;
                ConfigureView(view);
            }
        }
        return view;
    }

    private SettingsView OpenWindow(Func<bool> admitted)
    {
        if (disposed || !viewModel.CanRevealPrivatePresentation || !admitted())
        { throw new InvalidOperationException("The native Settings host is unavailable."); }
        DesktopLog.Information(logger, "Settings window was requested");
        var target = GetOrCreateView();
        var boundRevision = Volatile.Read(ref nativeVisibilityRevision);
        if (!admitted()) { throw new InvalidOperationException("Settings navigation was revoked before showing."); }
        if (presentWorkbench is not null)
        {
            presentWorkbench(target);
        }
        else
        {
            var native = window ?? throw new InvalidOperationException("The legacy Settings adapter is unavailable.");
            if (!native.IsVisible) { native.Show(); }
            native.Activate();
            native.UpdateLayout();
        }
        target.RefreshNativePresentation();
        if (disposed || !ReferenceEquals(view, target) || !target.IsNativePresented || !admitted())
        {
            HideSettings(target);
            throw new InvalidOperationException("The native Settings view is not visible or admission was revoked.");
        }
        // Presenting the view during this request already bound its lifetimes; rebinding that same continuous
        // presentation only repeats every view-model notification. An already presented view still rebinds.
        if (Volatile.Read(ref nativeVisibilityRevision) == boundRevision || Volatile.Read(ref nativeVisible) != 1)
        { BindNativeLifetime(target.IsNativePresented); }
        return target;
    }

    private void OnReadinessRequested(object? sender, EventArgs eventArgs)
    {
        if (!disposed && viewModel.CanRevealPrivatePresentation)
        { PresentRequestedSettings(static target => target.ShowReadiness()); }
    }

    internal void ShowMaintenance()
    {
        if (!disposed && viewModel.CanRevealPrivatePresentation)
        { PresentRequestedSettings(static target => target.ShowMaintenance()); }
    }

    private void OnVoiceRecoveryRequested(object? sender, EventArgs eventArgs)
    {
        if (!disposed && viewModel.CanRevealPrivatePresentation)
        { PresentRequestedSettings(static target => target.ShowVoiceRecovery()); }
    }

    private SettingsWindow CreateWindow()
    {
        var settingsWindow = new SettingsWindow(viewModel, captionDisplay);
        settingsWindow.PropertyChanged += OnWindowPropertyChanged;
        settingsWindow.Closed += OnWindowClosed;
        return settingsWindow;
    }

    private static void HideSettings(SettingsView target)
    {
        target.IsVisible = false;
        if (!target.Owner.IsVisible) { return; }
        if (target.Owner is ResponseWindow workbench) { workbench.HideResponse(); }
        else { target.Owner.Hide(); }
    }

    private void ConfigureView(SettingsView settingsView)
    {
        settingsView.BindMaintenance(Maintenance);
        if (skillRuntimeSetup is { } runtime && skillRuntimeOwnership is { } ownership)
        { settingsView.BindSkillRuntimeSetup(runtime, ownership); }
        settingsView.PresentationChanged += OnViewPresentationChanged;
        settingsView.Closed += OnViewClosed;
        settingsView.HotReloaded += OnViewHotReloaded;
    }

    private void OnViewHotReloaded(object? sender, EventArgs args)
    {
        if (disposed || presentWorkbench is null || sender is not SettingsView stale || !ReferenceEquals(view, stale)) { return; }
        Dispatcher.UIThread.Post(() => ReplaceReloadedView(stale));
    }

    // A reloaded view keeps stale constructor-time bindings, so present a fresh view on the same page.
    private void ReplaceReloadedView(SettingsView stale)
    {
        if (disposed || !ReferenceEquals(view, stale)) { return; }
        var page = stale.SelectedPageName;
        var presented = stale.IsNativePresented;
        stale.HotReloaded -= OnViewHotReloaded;
        if (stale.Owner is ResponseWindow workbench) { workbench.RemoveHostedView(stale); }
        stale.Dispose();
        if (presented) { PresentRequestedSettings(target => target.ShowPage(page)); }
    }

    private void OnViewPresentationChanged(object? sender, EventArgs args) =>
        BindNativeLifetime(view?.IsNativePresented == true);
    private void OnViewClosed(object? sender, EventArgs args)
    {
        if (!ReferenceEquals(view, sender)) { return; }
        view!.PresentationChanged -= OnViewPresentationChanged;
        view.Closed -= OnViewClosed;
        view.HotReloaded -= OnViewHotReloaded;
        view = null;
        // An unpresented view was already unbound, and reviews require presentation; closing only has to retire
        // every lifetime captured since, without repeating each view-model notification.
        if (Volatile.Read(ref nativeVisible) == 0)
        {
            Interlocked.Increment(ref nativeVisibilityRevision);
            Interlocked.Increment(ref navigationLifetimeRevision);
        }
        else { BindNativeLifetime(false); }
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs eventArgs)
    {
        if (ReferenceEquals(window, sender) && eventArgs.Property == Visual.IsVisibleProperty)
        {
            BindNativeLifetime(window!.IsVisible);
        }
    }

    private void BindNativeLifetime(bool visible)
    {
        // Storage-thread admission must never read Avalonia properties, and older bindings must not revive on reopen.
        // Navigation may create the first presentation, but cannot survive a presentation being lost.
        if (!visible && Volatile.Read(ref nativeVisible) == 1) { Interlocked.Increment(ref navigationLifetimeRevision); }
        var revision = Interlocked.Increment(ref nativeVisibilityRevision);
        Volatile.Write(ref nativeVisible, visible && !disposed ? 1 : 0);
        viewModel.BindLogonStartupNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindStartupPresentationNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindDiagnosticRetentionNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindAuditRetentionNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindSessionRetentionNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindOrdinaryDeadlineNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindWindowsSpeechRateNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindPlaybackVolumeNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindSpeechInputNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindQuietHoursNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindForegroundPttNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindGlobalPttNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindConversationalReplyNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindSpokenSendReplyNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindSpokenAlwaysApprovalsNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindPromptSubmissionNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindRoutingAdviceNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindVoiceRoutingNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindDetailPresentationNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindMarkdownDisplayNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindSpeechComponentNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindInCallFeedbackNativeLifetime(() =>
            Volatile.Read(ref nativeVisible) == 1 && Volatile.Read(ref nativeVisibilityRevision) == revision);
        viewModel.BindManualCallNativeLifetime(visible && !disposed);
    }

    private void OnWindowClosed(object? sender, EventArgs eventArgs)
    {
        HostRequestRunner.Run(RequestOrigin.LocalUi, () =>
        {
            if (ReferenceEquals(window, sender))
            {
                DesktopLog.Debug(logger, "Settings window closed");
                window!.PropertyChanged -= OnWindowPropertyChanged;
                window.Closed -= OnWindowClosed;
                window = null;
                BindNativeLifetime(false);
            }
        }, HostActivityLayer.Desktop, HostOperation.Presentation);
    }
}
