using System.ComponentModel;

using Avalonia.Threading;
using Avalonia.Controls;

using Kora.Application.Interaction;
using Kora.Application.ViewModels;
using Kora.Core.Storage;
using Kora.Core.Hosting;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed class ExactGrantsWindowController : IDisposable
{
    private readonly MainViewModel main;
    private readonly IExactGrantStore store;
    private readonly ExactGrantControlAdmission control;
    private readonly ISessionWorkspaceAccess access;
    private readonly Func<bool> ownsDesktop;
    private readonly ILogger<ExactGrantsViewModel> logger;
    private readonly PermissionGrantManagementService permissions;
    private readonly FileAccessManagement? fileAccess;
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
        PermissionGrantManagementService permissions, FileAccessManagement? fileAccess = null)
    {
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

    internal void Open(HostId<SessionIdentity>? target = null, Func<bool>? admitted = null, string? name = null)
    {
        var eligible = admitted ?? (() => true);
        if (!eligible())
        {
            main.ReportUnavailable("Permissions can't open right now.",
                "The session you chose changed before they opened. Choose the session again.");
            return;
        }
        if ((window is not null || view is not null)
            && (session != target || !string.Equals(sessionName, name, StringComparison.Ordinal))) { Close(); }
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
                fileAccess: fileAccess, managementSessionName: name);
            state = created;
            if (getWorkbench is not null && presentWorkbench is not null)
            {
                viewOwner = getWorkbench();
                view = new ExactGrantsView(viewOwner, Admitted, created);
                viewOwner.Closed += OnClosed;
                presentWorkbench(view);
            }
            else
            {
                window = new(created);
                window.Closed += OnClosed;
                window.Show();
            }
            if (!ReferenceEquals(state, created) || !eligible() || !WindowAdmitted())
            {
                if (ReferenceEquals(state, created)) { Close(); }
                main.ReportPrivateWindowUnavailable("Permissions", ownsDesktop());
                return;
            }
            InventoryOperation = ReadInventoryAsync(created);
        }
        else if (view is not null && presentWorkbench is not null) { presentWorkbench(view); }
        window?.Activate();
    }

    private static async Task ReadInventoryAsync(ExactGrantsViewModel created)
    {
        try { await created.RefreshCommand.ExecuteAsync(); }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException or ArgumentException or OperationCanceledException)
        { created.ReportFailure(exception); }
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
        state = null;
        window = null;
        view = null;
        viewOwner = null;
        if (oldWindow is not null) { oldWindow.Closed -= OnClosed; }
        if (oldOwner is not null) { oldOwner.Closed -= OnClosed; }
        oldView?.Dispose();
        if (oldOwner is ResponseWindow workbench && oldView is not null) { workbench.RemoveHostedView(oldView); }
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
        Close();
    }
}