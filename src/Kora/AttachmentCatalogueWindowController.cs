using System.ComponentModel;

using Avalonia;
using Avalonia.Threading;

using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed class AttachmentCatalogueWindowController : IAttachmentCataloguePreparation, IDisposable
{
    private readonly MainViewModel main;
    private readonly SessionWorkspaceService sessions;
    private readonly SessionFileAttachmentService files;
    private readonly SessionAttachmentCatalogueService service;
    private readonly SessionAttachmentWindowController attachments;
    private readonly ISessionWorkspaceAccess access;
    private readonly ILogger<AttachmentCatalogueViewModel> logger;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private AttachmentCatalogueView? window;
    private Func<Avalonia.Controls.Window>? getWorkbench;
    private Action<AttachmentCatalogueView>? presentWorkbench;
    internal AttachmentCatalogueView? View => window;
    internal void BindWorkbench(Func<Avalonia.Controls.Window> owner, Action<AttachmentCatalogueView> present)
    { getWorkbench = owner; presentWorkbench = present; }
    private bool disposed;
    private long lifetimeRevision;

    internal AttachmentCatalogueWindowController(MainViewModel main, SessionWorkspaceService sessions,
        SessionFileAttachmentService files, SessionAttachmentWindowController attachments,
        ISessionWorkspaceAccess access, ILogger<AttachmentCatalogueViewModel> logger, SessionAttachmentCatalogueService service)
    {
        this.main = main;
        this.sessions = sessions;
        this.files = files;
        this.attachments = attachments;
        this.access = access;
        this.logger = logger;
        this.service = service;
        main.BindAttachmentCataloguePreparation(this);
        main.PrivacyClosureRequested += OnPrivacyClosure;
        main.PropertyChanged += OnMainChanged;
        sessions.WorkOverviewInvalidated += OnSourceChanged;
        sessions.SessionLifecycleChanged += OnSourceChanged;
        sessions.SessionRetired += OnSourceChanged;
        files.Revoked += OnSourceChanged;
        files.InspectionRevoked += OnInspectionRevoked;
        timer.Tick += OnTick;
        timer.Start();
    }

    private bool Admitted()
    {
        if (!Dispatcher.UIThread.CheckAccess()) { return Dispatcher.UIThread.Invoke(Admitted); }
        return !disposed && access.CanInspect && main.CanRevealPrivatePresentation;
    }

    internal void Open()
    {
        if (!Admitted())
        {
            main.ReportHostInteractionFailure("Retained attachment catalogue unavailable under current private ownership/privacy. No file was read.");
            return;
        }
        if (window is null)
        {
            AttachmentCatalogueView? owned = null;
            bool WindowAdmitted()
            {
                if (!Dispatcher.UIThread.CheckAccess()) { return Dispatcher.UIThread.Invoke(WindowAdmitted); }
                return owned is { IsNativePresented: true } && ReferenceEquals(window, owned) && Admitted();
            }
            var model = new AttachmentCatalogueViewModel(service.Read, Navigate, access, WindowAdmitted, logger);
            model.SelectionRevoked += attachments.CloseExact;
            var view = getWorkbench is not null ? new AttachmentCatalogueView(getWorkbench(), model, Admitted)
                : new AttachmentCatalogueWindow(model).View;
            // Admission is bound to this exact owned window; opening itself performs no metadata read.
            owned = view;
            window = view;
            view.Closed += OnClosed;
            view.PresentationLost += OnPresentationLost;
        }
        if (presentWorkbench is not null) { presentWorkbench(window); }
        else { window.Owner.Show(); }
        window.RefreshPresentation();
        window.Activate();
    }

    public Func<bool> CaptureLifetime()
    {
        var revision = Volatile.Read(ref lifetimeRevision);
        var control = access.ControlRevision;
        var initiallyAdmitted = Admitted();
        return () => initiallyAdmitted && !disposed && Volatile.Read(ref lifetimeRevision) == revision
            && access.ControlRevision == control && Admitted();
    }

    public void Prepare(Guid sessionId, Func<bool> admitted)
    {
        if (!Dispatcher.UIThread.CheckAccess() || !Admitted() || !admitted())
        { throw new InvalidOperationException("The original catalogue preparation host is unavailable."); }
        Open();
        var target = window;
        if (target is null || !target.IsNativePresented || !Admitted() || !admitted())
        { throw new InvalidOperationException("Native catalogue opening was not acknowledged."); }
        target.PrepareExactSession(sessionId, () => ReferenceEquals(window, target) && Admitted() && admitted());
    }

    public async Task Search(RequestOrigin origin, Func<bool> admitted)
    {
        var target = window;
        if (!Dispatcher.UIThread.CheckAccess() || target is not { IsNativePresented: true }
            || target.DataContext is not AttachmentCatalogueViewModel model || !Admitted() || !admitted())
        { throw new InvalidOperationException("Open and review the catalogue before searching its visible filters."); }
        bool Current() => ReferenceEquals(window, target) && target.IsNativePresented && Admitted() && admitted();
        await model.Search(origin, Current);
        if (!Current()) { throw new OperationCanceledException("The original catalogue presentation was revoked."); }
    }

    private async Task Navigate(SessionAttachmentSummary exact, Func<bool> admitted, CancellationToken token)
    {
        if (!admitted()) { throw new InvalidOperationException("The original exact catalogue selection was revoked."); }
        var target = await service.ResolveExact(exact, admitted, token);
        if (!admitted()) { throw new OperationCanceledException(token); }
        try
        {
            await attachments.Open(target, attach: false, admitted, token, exact);
            // Native asynchronous presentation is bracketed by the same exact original reference,
            // storage revision and current host-resolved session generation.
            _ = await service.ResolveExact(exact, admitted, token);
            if (!admitted()) { throw new OperationCanceledException(token); }
        }
        catch
        {
            attachments.CloseExact(exact);
            throw;
        }
    }

    private void OnSourceChanged(HostId<SessionIdentity> _) => OnInspectionRevoked();

    private void OnInspectionRevoked()
    {
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Post(OnInspectionRevoked); return; }
        if (window?.DataContext is AttachmentCatalogueViewModel model) { model.Revoke(); }
    }

    private void OnTick(object? sender, EventArgs args) => Synchronize();
    private void OnMainChanged(object? sender, PropertyChangedEventArgs args) => Synchronize();

    private void Synchronize()
    {
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Invoke(Synchronize); return; }
        if (!Admitted()) { Close(); }
        else if (window?.DataContext is AttachmentCatalogueViewModel model) { model.SynchronizeAuthority(); }
    }

    private void OnPrivacyClosure(object? sender, EventArgs args) => Close();
    private void OnPresentationLost(object? sender, EventArgs args)
    {
        if (window is { } current && ReferenceEquals(current, sender))
        {
            Interlocked.Increment(ref lifetimeRevision);
            if (current.DataContext is AttachmentCatalogueViewModel model) { model.Revoke(); }
        }
    }
    private void OnClosed(object? sender, EventArgs args)
    {
        Interlocked.Increment(ref lifetimeRevision);
        if (window?.DataContext is AttachmentCatalogueViewModel model) { model.SelectionRevoked -= attachments.CloseExact; }
        if (window is not null)
        {
            window.Closed -= OnClosed;
            window.PresentationLost -= OnPresentationLost;
        }
        window = null;
    }

    private void Close()
    {
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Invoke(Close); return; }
        if (window?.DataContext is AttachmentCatalogueViewModel model) { model.Dispose(); }
        window?.Close();
        window = null;
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        Interlocked.Increment(ref lifetimeRevision);
        main.BindAttachmentCataloguePreparation(null);
        timer.Stop();
        timer.Tick -= OnTick;
        main.PrivacyClosureRequested -= OnPrivacyClosure;
        main.PropertyChanged -= OnMainChanged;
        sessions.WorkOverviewInvalidated -= OnSourceChanged;
        sessions.SessionLifecycleChanged -= OnSourceChanged;
        sessions.SessionRetired -= OnSourceChanged;
        files.Revoked -= OnSourceChanged;
        files.InspectionRevoked -= OnInspectionRevoked;
        Close();
    }
}
