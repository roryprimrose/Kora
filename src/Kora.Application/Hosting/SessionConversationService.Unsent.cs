using Kora.Core.Authorization;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    /// <summary>Saves, or clears when empty, a session's unsent text when its conversation closes.</summary>
    public Task SaveUnsentAsync(WorkSessionAuthorization session, string body, Func<bool> admitted, CancellationToken token) =>
        workspace.SaveUnsentAsync(session, body, admitted, token);

    /// <summary>Reads the unsent text saved for a session when Kora last closed, if any.</summary>
    public Task<string?> ReadSavedUnsentAsync(SessionWorkspaceEntry target, Func<bool> admitted, CancellationToken token) =>
        workspace.ReadSavedUnsentAsync(target, admitted, token);
}
