using System.ComponentModel;

using Avalonia.Threading;
using Avalonia.Controls;

using Kora.Application.Configuration;
using Kora.Application.Interaction;
using Kora.Application.ViewModels;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Storage;
using Kora.Core.Hosting;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class ExactGrantsWindowController : IDisposable
{
    private readonly MainViewModel main;
    private readonly IExactGrantStore store;
    private readonly ExactGrantControlAdmission control;
    private readonly ISessionWorkspaceAccess access;
    private readonly Func<bool> ownsDesktop;
    private readonly ILogger<ExactGrantsViewModel> logger;
    private readonly PermissionGrantManagementService permissions;
    private readonly FileAccessManagement? fileAccess;
    private readonly McpServerConfigurationService? configuration;
    private ExactGrantsWindow? window;
    private ExactGrantsView? view;
    private Window? viewOwner;
    private Func<Window>? getWorkbench;
    private Action<ExactGrantsView>? presentWorkbench;
    private ExactGrantsViewModel? state;
    private bool disposed;
    private HostId<SessionIdentity>? session;
    private string? sessionName;
    private Func<bool> sessionAdmission = () => true;
    private CancellationTokenSource? observation;
    internal Task ObservationOperation { get; private set; } = Task.CompletedTask;
    internal Task InventoryOperation { get; private set; } = Task.CompletedTask;

    internal void BindWorkbench(Func<Window> owner, Action<ExactGrantsView> present)
    {
        getWorkbench = owner;
        presentWorkbench = target =>
        {
            present(target);
            // The shared host can attach the view while hidden, then reveal only its parent.
            target.RefreshPresentation();
        };
    }

    internal ExactGrantsWindowController(MainViewModel main, IExactGrantStore store, ExactGrantControlAdmission control,
        ISessionWorkspaceAccess access, Func<bool> ownsDesktop, ILogger<ExactGrantsViewModel> logger,
        PermissionGrantManagementService permissions, FileAccessManagement? fileAccess = null,
        McpServerConfigurationService? configuration = null, ArtifactUsePreferences? use = null,
        McpCapabilityPreferences? capabilities = null)
    {
        this.use = use;
        this.capabilities = capabilities;
        this.configuration = configuration;
        this.fileAccess = fileAccess;
        this.main = main;
        this.store = store;
        this.control = control;
        this.access = access;
        this.ownsDesktop = ownsDesktop;
        this.logger = logger;
        this.permissions = permissions;
        main.PrivacyClosureRequested += OnPrivacyClosure;
        main.PropertyChanged += OnMainChanged;
        main.BindGrantVoiceTarget(() => WindowAdmitted() ? state : null);
    }

    private bool Admitted()
    {
        if (!Dispatcher.UIThread.CheckAccess()) { return Dispatcher.UIThread.Invoke(Admitted); }
        return !disposed && ownsDesktop() && main.CanRevealPrivatePresentation && sessionAdmission();
    }

    private bool WindowAdmitted()
    {
        if (!Dispatcher.UIThread.CheckAccess()) { return Dispatcher.UIThread.Invoke(WindowAdmitted); }
        return (view?.IsNativePresented == true || window is { IsVisible: true, WindowState: not WindowState.Minimized })
            && Admitted();
    }

    internal void Open(HostId<SessionIdentity>? target = null, Func<bool>? admitted = null, string? name = null,
        PermissionComponent.Link? link = null)
    {
        var eligible = admitted ?? (() => true);
        if (!eligible())
        {
            main.ReportUnavailable("Permissions can't open right now.",
                "The session you chose changed before they opened. Choose the session again.");
            return;
        }
        if ((window is not null || view is not null)
            && (session != target || !string.Equals(sessionName, name, StringComparison.Ordinal)
                || link is not null || view?.ComponentLink is not null)) { Close(); }
        session = target;
        sessionName = name;
        sessionAdmission = eligible;
        if (!Admitted() || !access.CanInspect)
        {
            main.ReportPrivateWindowUnavailable("Permissions", ownsDesktop());
            return;
        }
        if (state is null)
        {
            var created = new ExactGrantsViewModel(store, control, access, WindowAdmitted, logger, permissions, () => main.CanChangePreapprovedUris,
                managementView: true, managementSession: target, permissionWorkspace: main.SessionControlWorkspace,
                fileAccess: fileAccess, managementSessionName: name, uriBlocker: () => main.PreapprovedUriBlocker);
            state = created;
            if (getWorkbench is not null && presentWorkbench is not null)
            {
                viewOwner = getWorkbench();
                view = new ExactGrantsView(viewOwner, Admitted, created)
                {
                    Configuration = configuration,
                    ManageSaved = () => Open(),
                    UsePreferences = use,
                    Capabilities = capabilities,
                    ComponentLink = link,
                };
                viewOwner.Closed += OnClosed;
                Present(view);
            }
            else
            {
                window = new(created);
                window.View.Configuration = configuration;
                window.Closed += OnClosed;
                window.Show();
            }
            if (!ReferenceEquals(state, created) || !eligible() || !WindowAdmitted())
            {
                if (ReferenceEquals(state, created)) { Close(); }
                main.ReportPrivateWindowUnavailable("Permissions", ownsDesktop());
                return;
            }
            if (view is not null && target is not null)
            {
                view.PresentationChanged += OnConversationPresentationChanged;
                StartObservation(created);
            }
            InventoryOperation = ReadInventoryAsync(created);
        }
        else if (view is not null && presentWorkbench is not null)
        {
            var current = state;
            var returning = target is null && !view.IsNativePresented;
            Present(view);
            if (returning && ReferenceEquals(current, state) && WindowAdmitted() && access.CanInspect)
            { InventoryOperation = ReadInventoryAsync(current); }
        }
        window?.Activate();
    }

    private void Present(ExactGrantsView target)
    {
        if (session is not { } conversation)
        {
            presentWorkbench!(target);
            return;
        }
        if (viewOwner is not ResponseWindow response ||
            !response.ShowConversationPermissions(conversation, target, sessionAdmission, () =>
            {
                if (ReferenceEquals(view, target)) { Close(); }
            }))
        {
            if (ReferenceEquals(view, target)) { Close(); }
            return;
        }
        target.RefreshPresentation();
    }

    private void OnConversationPresentationChanged(object? sender, EventArgs args)
    {
        if (!ReferenceEquals(view, sender) || state is not { } current) { return; }
        StopObservation();
        if (!WindowAdmitted()) { return; }
        StartObservation(current);
        InventoryOperation = ReadInventoryAsync(current);
    }

    private void StartObservation(ExactGrantsViewModel current)
    {
        if (store is not WindowsSqliteHostInteractionStore source || session is not { } subject) { return; }
        observation = new();
        using (ExecutionContext.SuppressFlow())
        {
            ObservationOperation = ObserveChangesAsync(source, subject, current, observation.Token);
        }
    }

    private void StopObservation()
    {
        observation?.Cancel();
        observation?.Dispose();
        observation = null;
    }

    private async Task ObserveChangesAsync(WindowsSqliteHostInteractionStore source, HostId<SessionIdentity> subject,
        ExactGrantsViewModel current, CancellationToken token)
    {
        bool Active() => !token.IsCancellationRequested && ReferenceEquals(state, current) && WindowAdmitted();
        try
        {
            var change = WaitForChangeAsync(source, subject, token);
            while (Active())
            {
                await change;
                if (!Active()) { return; }
                // Arm first: changes during the read cause a fresh pass, not a lost notification.
                change = WaitForChangeAsync(source, subject, token);
                view!.CloseDocuments();
                if (current.Busy)
                {
                    var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    void Changed(object? sender, PropertyChangedEventArgs args)
                    {
                        if (args.PropertyName is nameof(ExactGrantsViewModel.Busy) && !current.Busy) { idle.TrySetResult(); }
                    }
                    current.PropertyChanged += Changed;
                    try { await idle.Task.WaitAsync(token); }
                    finally { current.PropertyChanged -= Changed; }
                }
                if (!Active()) { return; }
                InventoryOperation = ReadInventoryAsync(current, token);
                await InventoryOperation;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IOException or InvalidDataException)
        {
            if (Active()) { current.ReportInventoryFailure(exception); }
        }
    }

    // A committed grant change or a new approval level both change what this conversation's list means.
    private async Task WaitForChangeAsync(WindowsSqliteHostInteractionStore source, HostId<SessionIdentity> subject,
        CancellationToken token)
    {
        using var pass = CancellationTokenSource.CreateLinkedTokenSource(token);
        var grants = source.WaitForPermissionChangeAsync(subject, pass.Token);
        if (main.SessionControlWorkspace is not { } workspace)
        {
            await grants;
            return;
        }
        var level = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(SessionPermissionPolicy policy)
        {
            if (policy.SessionId == subject) { level.TrySetResult(); }
        }
        workspace.SessionPermissionChanged += Changed;
        var policyChange = level.Task.WaitAsync(pass.Token);
        try
        {
            await await Task.WhenAny(grants, policyChange);
        }
        finally
        {
            workspace.SessionPermissionChanged -= Changed;
            await pass.CancelAsync();
        }
        try { await Task.WhenAll(grants, policyChange); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
    }

    private static async Task ReadInventoryAsync(ExactGrantsViewModel created, CancellationToken change = default)
    {
        try
        {
            if (change.CanBeCanceled) { await created.RefreshConversationAsync(change); }
            else { await created.RefreshCommand.ExecuteAsync(); }
        }
        catch (OperationCanceledException) when (change.IsCancellationRequested) { }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException or ArgumentException or OperationCanceledException)
        { created.ReportInventoryFailure(exception); }
    }

    private void OnMainChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (!Admitted()) { Close(); }
        else { state?.SynchronizeAuthority(); }
    }
    internal void SynchronizeSessionAdmission()
    {
        if (session is not null && !Admitted()) { Close(); }
    }
    private void OnPrivacyClosure(object? sender, EventArgs args) => Close();
    private void OnClosed(object? sender, EventArgs args)
        => Close();
    private void Close()
    {
        var oldState = state;
        var oldWindow = window;
        var oldView = view;
        var oldOwner = viewOwner;
        var wasConversation = session is not null;
        StopObservation();
        session = null;
        sessionName = null;
        sessionAdmission = static () => true;
        state = null;
        window = null;
        view = null;
        viewOwner = null;
        if (oldWindow is not null) { oldWindow.Closed -= OnClosed; }
        if (oldOwner is not null) { oldOwner.Closed -= OnClosed; }
        if (oldView is not null) { oldView.PresentationChanged -= OnConversationPresentationChanged; }
        if (oldOwner is ResponseWindow workbench && oldView is not null)
        {
            if (wasConversation) { workbench.RemoveConversationPermissions(oldView); }
            else { workbench.RemoveHostedView(oldView); }
        }
        oldView?.Dispose();
        oldState?.Dispose();
        if (oldWindow is { IsVisible: true }) { oldWindow.Close(); }
    }
    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        main.PrivacyClosureRequested -= OnPrivacyClosure;
        main.PropertyChanged -= OnMainChanged;
        main.BindGrantVoiceTarget(null);
        UnbindComponents();
        Close();
    }
}