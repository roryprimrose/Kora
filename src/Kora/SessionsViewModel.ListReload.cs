using System.Diagnostics;

using Avalonia.Threading;

using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

// The session list stays current without a Refresh button. It reloads after this view's own changes and whenever
// any route adds, renames, finishes, resumes or removes a session. Only session names and states are read, and the
// open conversation stays in the list.
internal sealed partial class SessionsViewModel
{
    private Guid? listPageAfter;
    private bool listReloadPending;
    private ListReloadTrigger? pendingListReloadTrigger;
    private bool listReloading;
    private bool listChangesObserved;

    // The posted reload's store read still runs after Close cancels it; owners join it before releasing the store.
    internal Task ListReloadOperation { get; private set; } = Task.CompletedTask;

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

    internal sealed record ListReloadTrigger(RequestOrigin Origin, ActivityLink[] Links)
    {
        internal static ListReloadTrigger Native { get; } = new(RequestOrigin.LocalUi, []);

        internal static ListReloadTrigger Capture(RequestOrigin? origin = null)
        {
            var current = HostActivity.Current;
            return new(origin ?? current?.Request.Origin ?? RequestOrigin.LocalUi,
                current?.Activity is { } activity ? [new(activity.Context)] : []);
        }
    }

    private void OnSessionListChanged(object? sender, EventArgs args) =>
        Dispatcher.UIThread.Post(() => RequestListReload(ListReloadTrigger.Native, hostChange: true));

    internal void RequestListReload() => RequestListReload(ListReloadTrigger.Capture());

    private void RequestListReload(ListReloadTrigger trigger, bool hostChange = false)
    {
        if (closed) { return; }
        // A store notification cannot replace the operation that requested the pending reload.
        var previous = pendingListReloadTrigger;
        pendingListReloadTrigger = new(hostChange && previous is not null ? previous.Origin : trigger.Origin,
            [.. (previous?.Links ?? []).Concat(trigger.Links).DistinctBy(link => link.Context).TakeLast(32)]);
        listReloadPending = true;
        Dispatcher.UIThread.Post(StartListReload);
    }

    // A deferred or skipped reload completes synchronously and must not replace the running one.
    private void StartListReload()
    {
        var reload = ReloadListAsync();
        if (!reload.IsCompleted) { ListReloadOperation = reload; }
    }

    // A reload waits while another operation is running; that operation requests it again when it finishes.
    internal async Task ReloadListAsync()
    {
        if (!listReloadPending || listReloading || busy || protectingComposer || closed || !access.CanInspect) { return; }
        var trigger = pendingListReloadTrigger ?? ListReloadTrigger.Native;
        pendingListReloadTrigger = null;
        listReloadPending = false;
        listReloading = true;
        var source = sessions;
        // Posted reloads are their own operation, never a child of whichever write reported the change.
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), viewer.SessionId, viewer.TaskId, trigger.Origin),
            HostActivityLayer.Desktop, HostOperation.Request, trigger.Links);
        try
        {
            if (listSearchMode || HasContentSearch)
            {
                await RefreshAttentionAsync();
                if (!closed && access.CanInspect) { NotifyAttention(); }
                activity.Complete(HostOperationOutcome.Completed);
                return;
            }
            var page = await service.ReadListAsync(listPageAfter, 25, lifetime.Token);
            await RefreshAttentionAsync();
            if (closed || !access.CanInspect || listSearchMode || HasContentSearch) { activity.Complete(HostOperationOutcome.Cancelled); return; }
            if (busy || protectingComposer || !ReferenceEquals(source, sessions))
            {
                pendingListReloadTrigger ??= trigger;
                listReloadPending = true;
                activity.Complete(HostOperationOutcome.Cancelled);
                return;
            }
            sessions = KeepOpenSession(page);
            Notify(conversation: false);
            await ReadNewChatDetailsAsync();
            activity.Complete(HostOperationOutcome.Completed);
            // A reload after removal or a cleared search may leave sessions listed with none open.
            _ = SelectChatWhenClearedAsync(trigger);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or OperationCanceledException)
        {
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            Failure(logger, exception.GetType().Name);
        }
        finally
        {
            listReloading = false;
            // A change reported during this read still needs its own reload.
            if (listReloadPending && !closed) { Dispatcher.UIThread.Post(StartListReload); }
        }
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
