using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    internal const string NewChatName = SessionName.Default;

    /// <summary>Starts a chat in place: commits one empty Active session, lists it and opens it like a list selection.</summary>
    public async Task NewChatAsync()
    {
        SessionWorkspaceEntry? created = null;
        await RunAsync(async () =>
        {
            if (!await ProtectComposerAsync()) { return; }
            created = await service.CreateAsync(new(NewChatName), RequestOrigin.LocalUi, lifetime.Token);
            if (closed || !access.CanInspect) { throw new OperationCanceledException("Private presentation closed."); }
            LeaveListSearch();
            var page = await service.ReadListAsync(null, 25, lifetime.Token);
            sessions = page.Records.Contains(created) ? page : new([created, .. page.Records], page.Next);
            status = string.Empty;
        });
        if (created is not null && selected != created && Sessions.Contains(created)) { await OpenAsync(created); }
    }
}
