using Avalonia.Threading;

using Kora.Core.Storage;

namespace Kora;

// The session list stays current without a Refresh button. It reloads after this view's own changes and whenever
// any route adds, renames, finishes, resumes or removes a session. Only session names and states are read, and the
// open conversation stays in the list.
internal sealed partial class SessionsViewModel
{
    private Guid? listPageAfter;
    private bool listReloadPending;
    private bool listReloading;
    private bool listChangesObserved;

    private void ObserveListChanges()
    {
        if (listChangesObserved || closed) { return; }
        listChangesObserved = true;
        service.SessionListChanged += OnSessionListChanged;
    }

    private void StopObservingListChanges()
    {
        if (!listChangesObserved) { return; }
        listChangesObserved = false;
        service.SessionListChanged -= OnSessionListChanged;
    }

    private void OnSessionListChanged(object? sender, EventArgs args) => Dispatcher.UIThread.Post(RequestListReload);

    internal void RequestListReload()
    {
        if (closed) { return; }
        listReloadPending = true;
        Dispatcher.UIThread.Post(() => _ = ReloadListAsync());
    }

    // A reload waits while another operation is running; that operation requests it again when it finishes.
    internal async Task ReloadListAsync()
    {
        if (!listReloadPending || listReloading || busy || closed || !access.CanInspect || listSearchMode) { return; }
        listReloadPending = false;
        listReloading = true;
        var source = sessions;
        try
        {
            var page = await service.ReadListAsync(listPageAfter, 25, lifetime.Token);
            if (closed || !access.CanInspect || listSearchMode) { return; }
            if (busy || !ReferenceEquals(source, sessions)) { listReloadPending = true; return; }
            sessions = KeepOpenSession(page);
            Notify();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or OperationCanceledException)
        {
            Failure(logger, exception.GetType().Name);
        }
        finally { listReloading = false; }
    }

    // The open conversation keeps its row, and the same row object, so the selection and composer stay attached.
    private SessionPage<SessionWorkspaceEntry> KeepOpenSession(SessionPage<SessionWorkspaceEntry> page)
    {
        if (selected is not { } open) { return page; }
        for (var index = 0; index < page.Records.Length; index++)
        {
            if (page.Records[index].Authority.SessionId == open.Authority.SessionId)
            { return new(page.Records.SetItem(index, open), page.Next); }
        }
        return new([open, .. page.Records], page.Next);
    }
}
